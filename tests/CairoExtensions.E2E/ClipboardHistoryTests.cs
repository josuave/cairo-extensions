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

    [Fact]
    public async Task Typing_goes_to_the_search_box_and_the_buttons_work()
    {
        var cairo = await LaunchCairoAsync();
        foreach (var text in new[] { "alpha", "beta", "gamma" }) await CopyAsync($"Set-Clipboard '{text}'");

        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(3);
        await Task.Delay(500);
        Assert.True((await cairo.ClipboardSearch.InfoAsync()).HasKeyboardFocus, "The search box should have the focus as soon as the dropdown opens.");

        var beta = cairo.Clipboard.GetByRole(ControlType.ListItem, "beta");
        await cairo.ClipboardSearch.FillAsync("beta"); // selects the row, which shows its buttons
        await beta.GetByAutomationId("ClipboardRemove").ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(0);
        await cairo.ClipboardSearch.FillAsync("");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(2);

        // Paused: copies are not recorded until it is resumed.
        await cairo.Clipboard.GetByAutomationId("ClipboardPause").ClickAsync();
        await CopyAsync("Set-Clipboard 'while paused'");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(2);
        await cairo.Clipboard.GetByAutomationId("ClipboardPause").ClickAsync();
        await CopyAsync("Set-Clipboard 'resumed'");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(3);

        await cairo.ClipboardSearch.FillAsync("resumed");
        await cairo.Clipboard.GetByRole(ControlType.ListItem, "resumed").GetByAutomationId("ClipboardPin").ClickAsync();
        await cairo.ClipboardSearch.FillAsync("");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(3);
        await cairo.Clipboard.GetByAutomationId("ClipboardClear").ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(1);
        await Expect(cairo.Clipboard.GetByRole(ControlType.ListItem, "resumed")).ToBeVisibleAsync();
    }

    /// <summary>One of each kind of content, in a dark, a white-bar and a fully light theme. Look at the screenshots.</summary>
    [Theory]
    [InlineData("Default")]
    [InlineData("White")]
    [InlineData("Paper")]
    public async Task Shows_each_kind_of_content(string theme)
    {
        var cairo = await LaunchCairoAsync(async () =>
        {
            await WriteGuestFileAsync(CairoFixture.ThemesDir + @"\Paper.xaml", LightTheme);
            await Sandbox.Files.WriteAllTextAsync(CairoFixture.SettingsPath, $$"""{ "IsFirstRun": false, "Theme": "{{theme}}" }""");
            // Animations are off in a remote session.
            await CopyAsync("Add-Type -Namespace W -Name A -MemberDefinition '[DllImport(\"user32.dll\")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);'; [void][W.A]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3)");
        });
        await CopyAsync("Set-Clipboard 'Flight BA 283, seat 14A'");
        await cairo.Clipboard.ClickAsync();
        await cairo.Clipboard.GetByAutomationId("ClipboardPin").ClickAsync();
        await cairo.ClipboardSearch.PressAsync("Escape");
        await CopyAsync(@"Set-Clipboard -Path C:\Windows\win.ini, C:\Windows\regedit.exe");
        await CopyAsync("Set-Clipboard 'jane.doe@example.com'");
        await CopyAsync("Set-Clipboard '#1E90FF'");
        await CopyAsync("Set-Clipboard 'https://github.com/cairoshell/cairoshell/releases'");
        await CopyAsync("Set-Clipboard \"public int Add(int a, int b)`n{`n    return a + b;`n}\"");
        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(6);
        await ScreenshotAsync($"clipboard-{theme}-code");
        await cairo.ClipboardSearch.PressAsync("Escape");

        await CopyAsync("$b = New-Object Drawing.Bitmap 640,360; $g = [Drawing.Graphics]::FromImage($b); $r = New-Object Drawing.Rectangle 0,0,640,360; "
            + "$g.FillRectangle((New-Object Drawing.Drawing2D.LinearGradientBrush $r, ([Drawing.Color]::OrangeRed), ([Drawing.Color]::MidnightBlue), 60), $r); $g.FillEllipse([Drawing.Brushes]::Gold, 420, 60, 110, 110); [Windows.Forms.Clipboard]::SetImage($b)");
        await ScreenshotAsync($"clipboard-{theme}-check", 0);
        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(7);
        await ScreenshotAsync($"clipboard-{theme}-image");
        await cairo.ClipboardSearch.PressAsync("Down");
        await cairo.ClipboardSearch.PressAsync("Down");
        await ScreenshotAsync($"clipboard-{theme}-selected");
        await cairo.ClipboardSearch.PressAsync("Enter");
        await ScreenshotAsync($"clipboard-{theme}-copied", 0);
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(0); // closed by itself
    }

    private const string LightTheme = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <SolidColorBrush x:Key="MenuBarBackground" Color="#F2EFF1F5" />
          <SolidColorBrush x:Key="MenuBackgroundGradient" Color="#F5E6E9EF" />
          <SolidColorBrush x:Key="MenuItemHoverGradient" Color="#591E66F5" />
          <SolidColorBrush x:Key="MenuTopBorderBrush" Color="#FF1E66F5" />
          <SolidColorBrush x:Key="MenuBorderBrush" Color="#FFBCC0CC" />
          <SolidColorBrush x:Key="MenuSeparator" Color="#FFBCC0CC" />
          <SolidColorBrush x:Key="MenuHeaderForeground" Color="#FF4C4F69" />
          <SolidColorBrush x:Key="MenuItemForeground" Color="#FF4C4F69" />
        </ResourceDictionary>
        """;

    /// <summary>Runs PowerShell in the sandbox, then gives Cairo a moment to notice the clipboard.</summary>
    private async Task CopyAsync(string script)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Windows.Forms, System.Drawing; " + script));
        var result = await Sandbox.RunAsync("powershell.exe", $"-NoProfile -STA -EncodedCommand {encoded}");
        Assert.True(result.ExitCode == 0, $"Exit code {result.ExitCode} from: {script}");
        await Task.Delay(600);
    }

    private async Task ScreenshotAsync(string name, int delay = 800)
    {
        if (string.IsNullOrEmpty(ShotsDir)) return;
        await Task.Delay(delay);
        Directory.CreateDirectory(ShotsDir);
        await File.WriteAllBytesAsync(Path.Combine(ShotsDir, name + ".png"), await Sandbox.ScreenshotAsync());
    }
}
