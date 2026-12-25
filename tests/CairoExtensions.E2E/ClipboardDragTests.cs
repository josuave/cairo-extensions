namespace CairoExtensions.E2E;

/// <summary>Dragging entries out of the Clipboard History dropdown, with real mouse input.</summary>
public class ClipboardDragTests(CairoFixture fixture) : ClipboardTest(fixture)
{
    private const string Folder = @"C:\Drop";
    private const string Dropped = @"C:\Users\WDAGUtilityAccount\dropped.txt";
    private const string Original = @"C:\DragSource\report.txt";
    // Left of the dropdown, which hangs from the right end of the menu bar.
    private const int TargetX = 60, TargetY = 220, TargetWidth = 460, TargetHeight = 380;
    private const int DropX = TargetX + TargetWidth - 60, DropY = TargetY + TargetHeight - 60;

    private const string Drop = "[M]::mouse_event(4,0,0,0,0); Start-Sleep -m 300";

    [Fact]
    public async Task Drags_an_image_and_a_file_into_a_folder()
    {
        var cairo = await LaunchCairoAsync(PrepareFilesAsync);
        await CopyAsync($"Set-Clipboard -Path {Original}");
        await CopyAsync("$b = New-Object Drawing.Bitmap 300,120; $g = [Drawing.Graphics]::FromImage($b); $g.Clear('SteelBlue'); [Windows.Forms.Clipboard]::SetImage($b)");
        await OpenFolderAsync();

        await cairo.Clipboard.ClickAsync();
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "Image"), Drop, screenshot: "clipboard-drag-image");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(0); // closed
        await ExpectAsync($"$f = @(Get-ChildItem '{Folder}\\Clipboard *.png'); $f.Count -eq 1 -and [Drawing.Image]::FromFile($f[0].FullName).Size.ToString() -eq '{{Width=300, Height=120}}'");
        await Expect(Ghost).ToHaveCountAsync(0);

        await cairo.Clipboard.ClickAsync();
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "report.txt"), Drop, screenshot: "clipboard-drag-file");
        await ExpectAsync($"(Get-Content '{Folder}\\report.txt') -eq 'made up'");
        await ExpectAsync($"Test-Path '{Original}'");

        // Dragging is not copying: same entries in the same order, and the clipboard still has the image.
        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(2);
        Assert.Equal("Image", (await cairo.ClipboardItems.First.InfoAsync()).Name);
        await ExpectAsync("[Windows.Forms.Clipboard]::ContainsImage()");
    }

    [Fact]
    public async Task Drags_text_and_Escape_cancels()
    {
        var cairo = await LaunchCairoAsync();
        await CopyAsync("Set-Clipboard 'older note'");
        await CopyAsync("Set-Clipboard 'newer note'");
        await OpenTextBoxAsync();

        await cairo.Clipboard.ClickAsync();
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "older note"),
            "[M]::keybd_event(0x1B,0,0,0); Start-Sleep -m 60; [M]::keybd_event(0x1B,0,2,0); Start-Sleep -m 200; " + Drop);
        await Expect(Ghost).ToHaveCountAsync(0);
        Assert.False(await GuestFileExistsAsync(Dropped));

        // The dropdown opens again after a canceled drag, with the search box focused.
        await cairo.Clipboard.ClickAsync();
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(2);
        await Task.Delay(500);
        Assert.True((await cairo.ClipboardSearch.InfoAsync()).HasKeyboardFocus, "The search box should have the focus after a canceled drag.");
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "older note"), Drop, screenshot: "clipboard-drag-text");
        await ExpectAsync($"(Get-Content '{Dropped}' -Raw) -eq 'older note'");
        await ExpectAsync("(Get-Clipboard -Raw) -eq 'newer note'");

        // Pressing on a row's button and moving is not a drag.
        await cairo.Clipboard.ClickAsync();
        await cairo.ClipboardSearch.FillAsync("newer"); // selects the row, which shows its buttons
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "newer note").GetByAutomationId("ClipboardPin"), Drop, starts: false);
        await ExpectAsync($"(Get-Content '{Dropped}' -Raw) -eq 'older note'");
        await cairo.ClipboardSearch.PressAsync("Escape");
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(0);

        // A plain click still copies.
        await cairo.Clipboard.ClickAsync();
        var (x, y) = await MiddleAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "older note"));
        await GuestInputAsync($"[M]::Go({x},{y}); Start-Sleep -m 150; [M]::mouse_event(2,0,0,0,0); Start-Sleep -m 60; " + Drop);
        await Expect(cairo.ClipboardItems).ToHaveCountAsync(0);
        await ExpectAsync("(Get-Clipboard -Raw) -eq 'older note'");
    }

    /// <summary>Cairo's desktop moves whatever is dropped on it unless Ctrl is held. Only a copy is offered, so it can't.</summary>
    [Fact]
    public async Task Cairos_desktop_cannot_move_the_original()
    {
        var cairo = await LaunchCairoAsync(PrepareFilesAsync);
        await CopyAsync($"Set-Clipboard -Path {Original}");
        const string onDesktop = @"C:\Users\WDAGUtilityAccount\Desktop\report.txt";

        await cairo.Clipboard.ClickAsync();
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "report.txt"), Drop);
        await Task.Delay(1500);
        Assert.True(await GuestFileExistsAsync(Original), "The original must not move.");
        Assert.False(await GuestFileExistsAsync(onDesktop));

        await cairo.Clipboard.ClickAsync();
        await DragAsync(cairo.Clipboard.GetByRole(ControlType.ListItem, "report.txt"),
            "[M]::keybd_event(0x11,0,0,0); Start-Sleep -m 150; [M]::mouse_event(1,3,3,0,0); Start-Sleep -m 200; " + Drop + "; [M]::keybd_event(0x11,0,2,0)");
        await ExpectAsync($"(Test-Path '{onDesktop}') -and (Test-Path '{Original}')");
    }

    private Locator Ghost => Sandbox.Desktop.GetByRole(ControlType.Window, "Clipboard drag");

    private Task PrepareFilesAsync() => CopyAsync($@"Remove-Item -Recurse -Force {Folder}, C:\DragSource, C:\Users\WDAGUtilityAccount\Desktop\report.txt -ErrorAction SilentlyContinue; "
        + $@"[void](mkdir {Folder}, C:\DragSource); Set-Content {Original} 'made up'");

    private async Task OpenFolderAsync()
    {
        await CopyAsync($"Start-Process explorer.exe '{Folder}'; $s = New-Object -ComObject Shell.Application; "
            + "for ($i = 0; $i -lt 40 -and !($w = @($s.Windows())[0]); $i++) { Start-Sleep -m 500 }; Start-Sleep 1; "
            + $"$w.Left = {TargetX}; $w.Top = {TargetY}; $w.Width = {TargetWidth}; $w.Height = {TargetHeight}; Start-Sleep 1");
    }

    /// <summary>A text box that writes its text to a file: UI Automation keeps seeing the old value after a drop.</summary>
    private async Task OpenTextBoxAsync()
    {
        var script = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "Add-Type -AssemblyName PresentationFramework; $t = New-Object Windows.Controls.TextBox; $t.Add_TextChanged({ [IO.File]::WriteAllText('" + Dropped + "', $t.Text) }); "
            + $"$w = New-Object Windows.Window -Property @{{ Title = 'Drop here'; Left = {TargetX}; Top = {TargetY}; Width = {TargetWidth}; Height = {TargetHeight}; Content = $t }}; [void]$w.ShowDialog()"));
        await CopyAsync($"Remove-Item '{Dropped}' -ErrorAction SilentlyContinue; Start-Process powershell.exe '-NoProfile -STA -WindowStyle Hidden -EncodedCommand {script}'");
        await Expect(Sandbox.Desktop.GetByRole(ControlType.Window, "Drop here")).ToBeVisibleAsync(new AssertOptions { Timeout = TimeSpan.FromSeconds(60) }); // a cold PowerShell with WPF
    }

    private static async Task<(int X, int Y)> MiddleAsync(Locator locator)
    {
        await Expect(locator).ToBeVisibleAsync();
        await Task.Delay(700); // the rows drift into place
        var b = (await locator.InfoAsync()).Bounds;
        return ((int)(b.X + b.Width / 2), (int)(b.Y + b.Height / 2));
    }

    /// <summary>
    /// Presses on the element, moves to the target, checks that the ghost is (or isn't) there and runs <paramref name="end"/>, all in
    /// one process: starting another one takes seconds. For a screenshot the button is held for a while.
    /// </summary>
    private async Task DragAsync(Locator from, string end, bool starts = true, string? screenshot = null)
    {
        bool hold = screenshot != null && !string.IsNullOrEmpty(ShotsDir);
        var (fromX, fromY) = await MiddleAsync(from);
        var input = GuestInputAsync($"[M]::Go({fromX},{fromY}); Start-Sleep -m 200; [M]::mouse_event(2,0,0,0,0); Start-Sleep -m 100; "
            + $"1..20 | % {{ [M]::Go({fromX} + ({DropX} - {fromX}) * $_ / 20, {fromY} + ({DropY} - {fromY}) * $_ / 20); Start-Sleep -m 25 }}; "
            + $"Start-Sleep -m {(hold ? 9000 : 500)}; $ghost = [M]::Ghost(); {end}; if ($ghost -ne ${starts}) {{ exit 3 }}");
        if (hold) await ScreenshotAsync(screenshot!, 8000);
        await input;
    }

    private Task GuestInputAsync(string script) => CopyAsync(
        "Add-Type 'using System.Runtime.InteropServices; public static class M { [DllImport(\"user32.dll\")] public static extern bool SetProcessDPIAware(); "
        + "[DllImport(\"user32.dll\")] static extern bool SetCursorPos(int x, int y); [DllImport(\"user32.dll\")] public static extern void mouse_event(uint f, int x, int y, uint d, int e); "
        + "[DllImport(\"user32.dll\")] public static extern void keybd_event(byte k, byte s, uint f, int e); "
        + "public static bool Ghost() { return FindWindow(null, \"Clipboard drag\") != System.IntPtr.Zero; } [DllImport(\"user32.dll\", CharSet = CharSet.Unicode)] static extern System.IntPtr FindWindow(string c, string t); public static void Go(int x, int y) { SetCursorPos(x - 1, y); mouse_event(1, 1, 0, 0, 0); } }'; [void][M]::SetProcessDPIAware(); " + script);

    /// <summary>Waits until a PowerShell expression is true in the sandbox.</summary>
    private Task ExpectAsync(string expression) =>
        CopyAsync($"for ($i = 0; $i -lt 20; $i++) {{ if ($({expression})) {{ exit 0 }}; Start-Sleep -m 500 }}; exit 1");
}
