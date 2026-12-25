namespace CairoExtensions.E2E;

public class ClipboardHistoryTests(CairoFixture fixture) : CairoTest(fixture)
{
    private static readonly string? ShotsDir = Environment.GetEnvironmentVariable("THEMEMANAGER_SCREENSHOTS");

    [Fact]
    public async Task Lists_searches_and_copies_back()
    {
        var cairo = await LaunchCairoAsync();
        await CopyAsync("Set-Clipboard 'first note'");
        await CopyAsync("Set-Clipboard 'second note'");
        await CopyAsync(@"Set-Clipboard -Path C:\Windows\win.ini");
        await CopyAsync("$b = New-Object Drawing.Bitmap 300,120; $g = [Drawing.Graphics]::FromImage($b); $g.Clear('SteelBlue'); [Windows.Forms.Clipboard]::SetImage($b)");

        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(4);
        await ScreenshotAsync("clipboard-dropdown");

        await cairo.ClipboardSearch.FillAsync("FIRST");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(1);
        await cairo.ClipboardSearch.PressAsync("Enter");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(0); // closed
        await Task.Delay(500);
        await CopyAsync(@"if ((Get-Clipboard -Raw) -ne 'first note') { exit 1 }");

        // Copying from the list doesn't add an entry, and the dropdown opens again.
        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(4);
    }

    [Fact]
    public async Task Skips_copies_marked_private()
    {
        var cairo = await LaunchCairoAsync();
        await CopyAsync("$d = New-Object Windows.Forms.DataObject; $d.SetText('hunter2'); "
            + "$d.SetData('ExcludeClipboardContentFromMonitorProcessing', (New-Object IO.MemoryStream (,[byte[]](1)))); [Windows.Forms.Clipboard]::SetDataObject($d, $true)");
        await CopyAsync("Set-Clipboard 'public'");

        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(1);
        await Expect(cairo.Clipboard.GetByRole(ControlType.ListItem, "public")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Pins_survive_a_restart_and_nothing_else_does()
    {
        var cairo = await LaunchCairoAsync();
        await CopyAsync("Set-Clipboard 'keep me'");
        await CopyAsync("Set-Clipboard 'forget me'");
        await cairo.Clipboard.ClickAsync();
        await cairo.ClipboardSearch.FillAsync("keep");
        var row = cairo.Clipboard.GetByRole(ControlType.ListItem, "keep me");
        await row.GetByAutomationId("ClipboardPin").ClickAsync();
        await Task.Delay(1000);

        cairo = await RestartCairoAsync();

        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(1);
        await Expect(cairo.Clipboard.GetByRole(ControlType.ListItem, "keep me")).ToBeVisibleAsync();
    }

    /// <summary>Runs PowerShell in the sandbox, then gives Cairo a moment to notice the clipboard.</summary>
    private async Task CopyAsync(string script)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Windows.Forms, System.Drawing; " + script));
        var result = await Sandbox.RunAsync("powershell.exe", $"-NoProfile -STA -EncodedCommand {encoded}");
        Assert.Equal(0, result.ExitCode);
        await Task.Delay(600);
    }

    private async Task ScreenshotAsync(string name)
    {
        if (string.IsNullOrEmpty(ShotsDir)) return;
        await Task.Delay(800);
        Directory.CreateDirectory(ShotsDir);
        await File.WriteAllBytesAsync(Path.Combine(ShotsDir, name + ".png"), await Sandbox.ScreenshotAsync());
    }
}
