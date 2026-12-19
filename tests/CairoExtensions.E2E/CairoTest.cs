namespace CairoExtensions.E2E;

/// <summary>Base class: each test starts Cairo with a clean theme state; SandboxTest kills it afterwards.</summary>
public abstract class CairoTest(CairoFixture fixture) : SandboxTest(fixture)
{
    /// <summary>A public repo with Cairo themes: Cairo's own stock themes (Fade, Flat, Flat Accent, MiniMeow, White).</summary>
    protected const string StockThemesUrl = "https://github.com/cairoshell/cairoshell/tree/v0.4.434/Cairo Desktop/Cairo Desktop/Themes";
    protected const string StockThemesRepo = "cairoshell/cairoshell";

    /// <summary>
    /// Clears installed themes, test extensions, both managers' data and update-check settings, resets settings,
    /// runs <paramref name="prepare"/> (to seed state Cairo reads at startup), then starts Cairo.
    /// </summary>
    protected async Task<CairoUi> LaunchCairoAsync(Func<Task>? prepare = null)
    {
        await Sandbox.RunAsync("cmd.exe",
            $@"/c rmdir /s /q ""{CairoFixture.ThemesDir}"" & rmdir /s /q ""{CairoFixture.ManagerDataDir}"" & rmdir /s /q ""{CairoFixture.ExtensionManagerDataDir}"" & del /q ""{CairoFixture.ExtensionsDir}\CairoDesktop.SampleExtension.dll*"" & rmdir /s /q ""{CairoFixture.WeatherDataDir}"" & del /q ""{CairoFixture.UpdateChecksPath}"" & exit /b 0");
        await Sandbox.Files.WriteAllTextAsync(CairoFixture.SettingsPath, """{ "IsFirstRun": false, "Theme": "Default" }""");
        if (prepare != null) await prepare();
        return await StartCairoAsync();
    }

    /// <summary>Writes a guest file, creating its folder.</summary>
    protected async Task WriteGuestFileAsync(string path, string text)
    {
        await Sandbox.RunAsync("cmd.exe", $@"/c mkdir ""{Path.GetDirectoryName(path)}"" & exit /b 0");
        await Sandbox.Files.WriteAllTextAsync(path, text);
    }

    /// <summary>Starts Cairo without resetting anything.</summary>
    protected async Task<CairoUi> StartCairoAsync()
    {
        var cairo = new CairoUi(await Sandbox.LaunchAsync($@"{CairoFixture.CairoGuestDir}\CairoDesktop.exe"), Sandbox);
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
                var json = await Sandbox.Files.ReadAllTextAsync(CairoFixture.SettingsPath);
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
    public Locator UpdateAllButton => Manager.GetByAutomationId("UpdateAllButton");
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
