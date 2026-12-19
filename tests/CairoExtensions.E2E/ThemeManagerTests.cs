using System.Text.RegularExpressions;

namespace CairoExtensions.E2E;

public class ThemeManagerTests(CairoFixture fixture) : CairoTest(fixture)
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
        Assert.True(await GuestFileExistsAsync($@"{CairoFixture.ThemesDir}\Flat.xaml"));
        Assert.False(await GuestFileExistsAsync($@"{CairoFixture.ThemesDir}\Cairo.xaml"), "Cairo.xaml is reserved and must be skipped.");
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
        Assert.True(await GuestFileExistsAsync($@"{CairoFixture.ThemesDir}\Omarchy Aamis.xaml"));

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
        Assert.False(await GuestFileExistsAsync($@"{CairoFixture.ThemesDir}\MiniMeow.xaml"));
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
    public async Task Background_check_flags_an_outdated_repo_in_the_menu_until_updated()
    {
        // Cairo's stock themes as if installed from an older commit, and the first check right at startup.
        var cairo = await LaunchCairoAsync(async () =>
        {
            await WriteGuestFileAsync(CairoFixture.ManagerDataDir + @"\repos.json", $$"""
                { "Repos": [ {
                    "Url": "{{StockThemesRepo}}", "Owner": "cairoshell", "Name": "cairoshell",
                    "Branch": "v0.4.434", "TrackDefault": false, "SubPath": "Cairo Desktop/Cairo Desktop/Themes",
                    "Commit": "0000000000000000000000000000000000000000", "Files": []
                } ] }
                """);
            await WriteGuestFileAsync(CairoFixture.UpdateChecksPath, """{ "FirstCheckDelaySeconds": 0 }""");
        });

        await cairo.CairoMenu.ClickAsync();
        var flagged = cairo.CairoMenu.GetByRole(ControlType.MenuItem, "Themes... (1 update)");
        await Expect(flagged).ToBeVisibleAsync(Download);

        await flagged.ClickAsync();
        await Expect(cairo.Manager).ToBeVisibleAsync();
        await Expect(cairo.Status).ToHaveTextAsync(new Regex($"Updates available for {StockThemesRepo}"));

        await cairo.UpdateAllButton.ClickAsync();
        await Expect(cairo.Status).ToHaveTextAsync(new Regex("5 themes"), Download);

        await cairo.CairoMenu.ClickAsync();
        await Expect(cairo.ThemesMenuItem).ToBeVisibleAsync();
        await Expect(cairo.CairoMenu.GetByRole(ControlType.MenuItem, "Themes... (1 update)")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Rejects_text_that_is_not_a_GitHub_repo()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenManagerAsync();

        await cairo.InstallAsync("not a repo");

        await Expect(cairo.Status).ToHaveTextAsync(new Regex("Failed: Enter a GitHub repo"));
        Assert.False(await GuestFileExistsAsync(CairoFixture.ManagerDataDir + @"\repos.json"));
    }
}
