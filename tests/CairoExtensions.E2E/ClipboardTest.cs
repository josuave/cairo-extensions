namespace CairoExtensions.E2E;

/// <summary>What the Clipboard History tests share.</summary>
public abstract class ClipboardTest(CairoFixture fixture) : CairoTest(fixture)
{
    protected static readonly string? ShotsDir = Environment.GetEnvironmentVariable("THEMEMANAGER_SCREENSHOTS");

    /// <summary>Runs PowerShell in the sandbox, then gives Cairo a moment to notice the clipboard.</summary>
    protected async Task CopyAsync(string script)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Windows.Forms, System.Drawing; " + script));
        var result = await Sandbox.RunAsync("powershell.exe", $"-NoProfile -STA -EncodedCommand {encoded}");
        Assert.True(result.ExitCode == 0, $"Exit code {result.ExitCode} from: {script}");
        await Task.Delay(600);
    }

    protected async Task ScreenshotAsync(string name, int delay = 800)
    {
        if (string.IsNullOrEmpty(ShotsDir)) return;
        await Task.Delay(delay);
        Directory.CreateDirectory(ShotsDir);
        await File.WriteAllBytesAsync(Path.Combine(ShotsDir, name + ".png"), await Sandbox.ScreenshotAsync());
    }
}
