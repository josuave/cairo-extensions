namespace ThemeManager.E2E;

/// <summary>
/// Not a check: saves screenshots of the manager for docs/review when THEMEMANAGER_SCREENSHOTS names a folder.
/// </summary>
public class Screenshots(CairoThemeFixture fixture) : ThemeManagerTest(fixture)
{
    private static readonly string? OutDir = Environment.GetEnvironmentVariable("THEMEMANAGER_SCREENSHOTS");

    [Fact]
    public async Task Save_manager_screenshots()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(OutDir), "Set THEMEMANAGER_SCREENSHOTS to a folder to save screenshots.");
        Directory.CreateDirectory(OutDir!);

        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();
        await cairo.InstallAsync(StockThemesUrl);
        await Expect(cairo.Repo(StockThemesRepo)).ToBeVisibleAsync(new AssertOptions { Timeout = TimeSpan.FromSeconds(90) });
        await Task.Delay(1500); // swatches load at background priority

        await Save(cairo, "1-current-default");
        foreach (var theme in new[] { "MiniMeow", "White", "Flat" })
        {
            await cairo.Theme(theme).SelectAsync();
            await Expect(cairo.PreviewText).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("Previewing " + theme));
            await Task.Delay(500);
            await Save(cairo, "2-preview-" + theme.Replace(' ', '-'));
        }
    }

    private static async Task Save(CairoUi cairo, string name) =>
        await File.WriteAllBytesAsync(Path.Combine(OutDir!, name + ".png"), await cairo.Manager.ScreenshotAsync());
}
