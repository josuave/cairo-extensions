using System.Text.RegularExpressions;

namespace ThemeManager.E2E;

public class ThemeManagerTests(CairoThemeFixture fixture) : ThemeManagerTest(fixture)
{
    private static readonly AssertOptions Download = new() { Timeout = TimeSpan.FromSeconds(90) };

    [Fact]
    public async Task Cairo_menu_has_Themes_item_that_opens_the_manager()
    {
        var cairo = await LaunchCairoAsync();

        await cairo.OpenManagerAsync();

        await Expect(cairo.Status).ToHaveTextAsync(new Regex("Themes install to"));
        await Expect(cairo.RepoList.GetByRole(ControlType.ListItem)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Installs_a_repo_folder_and_lists_its_themes()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();

        await cairo.InstallAsync(StockThemesUrl);

        await Expect(cairo.Repo(StockThemesRepo)).ToBeVisibleAsync(Download);
        await Expect(cairo.Status).ToHaveTextAsync(new Regex("5 themes"));
        foreach (var theme in new[] { "Fade", "Flat", "Flat Accent", "MiniMeow", "White" })
            await Expect(cairo.Theme(theme)).ToBeVisibleAsync();
        Assert.True(await GuestFileExistsAsync($@"{CairoThemeFixture.ThemesDir}\Flat.xaml"));
        Assert.False(await GuestFileExistsAsync($@"{CairoThemeFixture.ThemesDir}\Cairo.xaml"), "Cairo.xaml is reserved and must be skipped.");
    }

    [Fact]
    public async Task Installs_an_Omarchy_theme_repo_by_converting_its_palette()
    {
        const string repo = "vyrx-dev/omarchy-aamis-theme";
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();

        await cairo.InstallAsync(repo);

        await Expect(cairo.Repo(repo)).ToBeVisibleAsync(Download);
        await Expect(cairo.Status).ToHaveTextAsync(new Regex(@"\b1 theme\b"));
        await Expect(cairo.Theme("Omarchy Aamis")).ToBeVisibleAsync();
        Assert.True(await GuestFileExistsAsync($@"{CairoThemeFixture.ThemesDir}\Omarchy Aamis.xaml"));

        await cairo.Theme("Omarchy Aamis").SelectAsync();
        await cairo.ApplyButton.ClickAsync();
        await ExpectThemeSettingAsync("Omarchy Aamis");
        await Expect(cairo.Status).ToHaveTextAsync(new Regex("Applied Omarchy Aamis"));
    }

    [Fact]
    public async Task Apply_sets_the_theme_and_Remove_falls_back_to_Default()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();
        await cairo.InstallAsync(StockThemesUrl);
        await Expect(cairo.Repo(StockThemesRepo)).ToBeVisibleAsync(Download);

        await cairo.Theme("MiniMeow").SelectAsync();
        await cairo.ApplyButton.ClickAsync();
        await ExpectThemeSettingAsync("MiniMeow");
        await Expect(cairo.Status).ToHaveTextAsync(new Regex("Applied MiniMeow"));

        await cairo.Repo(StockThemesRepo).SelectAsync();
        await cairo.RemoveButton.ClickAsync();
        await cairo.Dialog("Remove theme repo?").GetByRole(ControlType.Button, "OK").ClickAsync();

        await ExpectThemeSettingAsync("Default");
        await Expect(cairo.RepoList.GetByRole(ControlType.ListItem)).ToHaveCountAsync(0);
        Assert.False(await GuestFileExistsAsync($@"{CairoThemeFixture.ThemesDir}\MiniMeow.xaml"));
    }

    [Fact]
    public async Task Selecting_a_theme_previews_it_on_the_window_without_applying()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();
        await cairo.InstallAsync(StockThemesUrl);
        await Expect(cairo.Repo(StockThemesRepo)).ToBeVisibleAsync(Download);

        await cairo.Theme("White").SelectAsync();
        await Expect(cairo.PreviewText).ToHaveTextAsync(new Regex("Previewing White"));
        var white = await cairo.Header.ScreenshotAsync();

        await cairo.Theme("MiniMeow").SelectAsync();
        await Expect(cairo.PreviewText).ToHaveTextAsync(new Regex("Previewing MiniMeow"));
        var miniMeow = await cairo.Header.ScreenshotAsync();

        Assert.False(white.AsSpan().SequenceEqual(miniMeow), "Header should be redrawn in the previewed theme's colors.");
        await ExpectThemeSettingAsync("Default"); // preview only, nothing applied

        await cairo.ApplyButton.ClickAsync();
        await ExpectThemeSettingAsync("MiniMeow");
        await Expect(cairo.PreviewText).ToHaveTextAsync(new Regex("Current theme: MiniMeow"));
    }

    [Fact]
    public async Task Update_reports_up_to_date_for_a_pinned_tag()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();
        await cairo.InstallAsync(StockThemesUrl);
        await Expect(cairo.Repo(StockThemesRepo)).ToBeVisibleAsync(Download);

        await cairo.UpdateButton.ClickAsync();

        await Expect(cairo.Status).ToHaveTextAsync(new Regex("is up to date"), Download);
    }

    [Fact]
    public async Task Rejects_text_that_is_not_a_GitHub_repo()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();

        await cairo.InstallAsync("not a repo");

        await Expect(cairo.Status).ToHaveTextAsync(new Regex("Failed: Enter a GitHub repo"));
        Assert.False(await GuestFileExistsAsync(CairoThemeFixture.ManagerDataDir + @"\repos.json"));
    }
}
