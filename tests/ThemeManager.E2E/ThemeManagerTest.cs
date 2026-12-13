namespace ThemeManager.E2E;

/// <summary>Base class: each test starts Cairo with a clean theme state; SandboxTest kills it afterwards.</summary>
public abstract class ThemeManagerTest(CairoThemeFixture fixture) : SandboxTest(fixture)
{
    /// <summary>A public repo with Cairo themes: Cairo's own stock themes (Fade, Flat, Flat Accent, MiniMeow, White).</summary>
    protected const string StockThemesUrl = "https://github.com/cairoshell/cairoshell/tree/v0.4.434/Cairo Desktop/Cairo Desktop/Themes";
    protected const string StockThemesRepo = "cairoshell/cairoshell";

    /// <summary>Clears installed themes, test extensions and both managers' data, resets settings, then starts Cairo.</summary>
    /// <param name="withWallpaper">Install Wallpaper of the Day for this run (off by default because it changes the desktop).</param>
    protected async Task<CairoUi> LaunchCairoAsync(bool withWallpaper = false)
    {
        await Sandbox.RunAsync("cmd.exe",
            $@"/c rmdir /s /q ""{CairoThemeFixture.ThemesDir}"" & rmdir /s /q ""{CairoThemeFixture.ManagerDataDir}"" & rmdir /s /q ""{CairoThemeFixture.ExtensionManagerDataDir}"" & rmdir /s /q ""{CairoThemeFixture.WeatherDataDir}"" & rmdir /s /q ""{CairoThemeFixture.WallpaperDataDir}"" & del /q ""{CairoThemeFixture.ExtensionsDir}\CairoDesktop.SampleExtension.dll*"" & del /q ""{CairoThemeFixture.ExtensionsDir}\{CairoThemeFixture.WallpaperDll}*"" & exit /b 0");
        if (withWallpaper)
        {
            // Start from the stock Windows wallpaper so "turn off" has something to restore.
            await Sandbox.RunAsync("reg.exe", @"add ""HKCU\Control Panel\Desktop"" /v Wallpaper /t REG_SZ /d ""C:\Windows\Web\Wallpaper\Windows\img0.jpg"" /f");
            await Sandbox.RunAsync("cmd.exe", $@"/c copy /y ""{CairoThemeFixture.WallpaperGuestDir}\{CairoThemeFixture.WallpaperDll}"" ""{CairoThemeFixture.ExtensionsDir}\""");
        }
        await Sandbox.Files.WriteAllTextAsync(CairoThemeFixture.SettingsPath, """{ "IsFirstRun": false, "Theme": "Default" }""");
        return await StartCairoAsync();
    }

    /// <summary>Starts Cairo without resetting anything.</summary>
    protected async Task<CairoUi> StartCairoAsync()
    {
        var cairo = new CairoUi(await Sandbox.LaunchAsync($@"{CairoThemeFixture.CairoGuestDir}\CairoDesktop.exe"), Sandbox);
        var startup = new AssertOptions { Timeout = TimeSpan.FromSeconds(60) };
        await Expect(cairo.MenuBar).ToBeVisibleAsync(startup);
        return cairo;
    }

    /// <summary>What "Restart Cairo" does, in a way the test can follow: stop it and start a new process.</summary>
    protected async Task<CairoUi> RestartCairoAsync()
    {
        await Sandbox.RunAsync("taskkill.exe", "/im CairoDesktop.exe /f");
        await Task.Delay(1500);
        return await StartCairoAsync();
    }

    /// <summary>Waits until Cairo's settings.json has the given theme.</summary>
    protected async Task ExpectThemeSettingAsync(string theme, int timeoutSeconds = 15)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        string? last = null;
        while (true)
        {
            try
            {
                var json = await Sandbox.Files.ReadAllTextAsync(CairoThemeFixture.SettingsPath);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                last = doc.RootElement.TryGetProperty("Theme", out var t) ? t.GetString() : null;
                if (last == theme) return;
            }
            catch (System.Text.Json.JsonException) { /* Cairo mid-write */ }

            if (DateTime.UtcNow > deadline)
                throw new Xunit.Sdk.XunitException($"Expected settings.json Theme '{theme}', last saw '{last}'.");
            await Task.Delay(250);
        }
    }

    protected async Task<bool> GuestFileExistsAsync(string path) =>
        (await Sandbox.RunAsync("cmd.exe", $@"/c if exist ""{path}"" (exit /b 0) else (exit /b 1)")).ExitCode == 0;
}

/// <summary>Locators for Cairo's menu bar and the Theme Manager window.</summary>
public sealed class CairoUi(App app, WindowsSandbox sandbox)
{
    public App App => app;

    public Locator MenuBar => app.Window(automationId: "MenuBarWindow");
    public Locator CairoMenu => MenuBar.GetByAutomationId("CairoMenu");
    public Locator ThemesMenuItem => CairoMenu.GetByRole(ControlType.MenuItem, "Themes...");

    public Locator Manager => app.Window(automationId: "ThemeManagerWindow");
    public Locator RepoUrl => Manager.GetByAutomationId("RepoUrl");
    public Locator InstallButton => Manager.GetByAutomationId("InstallButton");
    public Locator RepoList => Manager.GetByAutomationId("RepoList");
    public Locator ThemeList => Manager.GetByAutomationId("ThemeList");
    public Locator UpdateButton => Manager.GetByAutomationId("UpdateButton");
    public Locator RemoveButton => Manager.GetByAutomationId("RemoveButton");
    public Locator ApplyButton => Manager.GetByAutomationId("ApplyButton");
    public Locator Status => Manager.GetByAutomationId("StatusText");
    public Locator Header => Manager.GetByAutomationId("Header");
    public Locator PreviewText => Manager.GetByAutomationId("PreviewText");

    public Locator Repo(string ownerSlashName) => RepoList.GetByRole(ControlType.ListItem, ownerSlashName);
    public Locator Theme(string name) => ThemeList.GetByRole(ControlType.ListItem, name);

    /// <summary>A MessageBox by title. Owned dialogs can sit under their owner in the UIA tree, so search the whole desktop.</summary>
    public Locator Dialog(string title) => sandbox.Desktop.GetByRole(ControlType.Window, title);

    // Extension Manager
    public Locator ExtensionsMenuItem => CairoMenu.GetByRole(ControlType.MenuItem, "Extensions...");
    public Locator ExtManager => app.Window(automationId: "ExtensionManagerWindow");
    public Locator ExtInput => ExtManager.GetByAutomationId("ExtensionInput");
    public Locator ExtInstallButton => ExtManager.GetByAutomationId("InstallButton");
    public Locator ExtList => ExtManager.GetByAutomationId("ExtensionList");
    public Locator ExtRemoveButton => ExtManager.GetByAutomationId("RemoveButton");
    public Locator ExtStatus => ExtManager.GetByAutomationId("StatusText");
    public Locator Extension(string name) => ExtList.GetByRole(ControlType.ListItem, name);

    // Weather
    public Locator Weather => MenuBar.GetByAutomationId("WeatherMenuItem");
    public Locator WeatherSettingsMenuItem => Weather.GetByRole(ControlType.MenuItem, "Weather settings...");
    public Locator WeatherSettings => app.Window(automationId: "WeatherSettingsWindow");
    public Locator WeatherSearch => WeatherSettings.GetByAutomationId("LocationSearch");
    public Locator WeatherSearchButton => WeatherSettings.GetByAutomationId("SearchButton");
    public Locator WeatherResults => WeatherSettings.GetByAutomationId("LocationResults");
    public Locator WeatherStatus => WeatherSettings.GetByAutomationId("StatusText");

    // Wallpaper of the Day
    public Locator Wallpaper => MenuBar.GetByAutomationId("WallpaperMenuItem");
    public Locator WallpaperCard => Wallpaper.GetByAutomationId("WallpaperCard");
    public Locator WallpaperPrevious => Wallpaper.GetByAutomationId("WallpaperPrevious");
    public Locator WallpaperSettingsMenuItem => Wallpaper.GetByRole(ControlType.MenuItem, "Wallpaper settings...");
    public Locator WallpaperSettings => app.Window(automationId: "WallpaperSettingsWindow");
    public Locator WallpaperSource(string source) => WallpaperSettings.GetByAutomationId("Source" + source);
    public Locator WallpaperEnabled => WallpaperSettings.GetByAutomationId("EnabledCheckBox");
    public Locator WallpaperStatus => WallpaperSettings.GetByAutomationId("StatusText");

    public async Task OpenWallpaperSettingsAsync()
    {
        await Wallpaper.ClickAsync();
        await WallpaperSettingsMenuItem.ClickAsync();
        await Assertions.Expect(WallpaperSettings).ToBeVisibleAsync();
    }

    public async Task OpenWeatherSettingsAsync()
    {
        await Weather.ClickAsync();
        await WeatherSettingsMenuItem.ClickAsync();
        await Assertions.Expect(WeatherSettings).ToBeVisibleAsync();
    }

    public async Task OpenExtensionManagerAsync()
    {
        await CairoMenu.ClickAsync();
        await ExtensionsMenuItem.ClickAsync();
        await Assertions.Expect(ExtManager).ToBeVisibleAsync();
    }

    public async Task OpenManagerAsync()
    {
        await CairoMenu.ClickAsync();
        await ThemesMenuItem.ClickAsync();
        await Assertions.Expect(Manager).ToBeVisibleAsync();
    }

    public async Task InstallAsync(string url)
    {
        await RepoUrl.FillAsync(url);
        await InstallButton.ClickAsync();
        await Dialog("Install theme repo?").GetByRole(ControlType.Button, "OK").ClickAsync();
    }
}
