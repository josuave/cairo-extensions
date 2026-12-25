using System.Reflection;

[assembly: AssemblyFixture(typeof(CairoExtensions.E2E.CairoFixture))]
// One sandbox and one Cairo at a time.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace CairoExtensions.E2E;

/// <summary>
/// One sandbox for the run: Cairo mapped at C:\Cairo, the Theme Manager build at C:\ThemeManager,
/// and the extension copied into the sandbox user's Cairo Extensions folder.
/// </summary>
public sealed class CairoFixture : SandboxFixture
{
    public const string CairoGuestDir = @"C:\Cairo";
    public const string ExtensionGuestDir = @"C:\ThemeManager";
    public const string WeatherGuestDir = @"C:\Weather";
    public const string SystemStatsGuestDir = @"C:\SystemStats";
    public const string WidgetsGuestDir = @"C:\Widgets";
    public const string ClipboardGuestDir = @"C:\ClipboardHistory";

    public const string DataDir = @"C:\Users\WDAGUtilityAccount\AppData\Local\Cairo Desktop";
    public const string SettingsPath = DataDir + @"\settings.json";
    public const string ThemesDir = DataDir + @"\Themes";
    public const string ManagerDataDir = DataDir + @"\ThemeManager";
    public const string ExtensionsDir = DataDir + @"\Extensions";
    public const string WeatherDataDir = DataDir + @"\Weather";
    public const string SystemStatsDataDir = DataDir + @"\SystemStats";
    public const string WidgetsDataDir = DataDir + @"\Widgets";
    public const string ClipboardDataDir = DataDir + @"\ClipboardHistory";
    public const string UpdateChecksPath = DataDir + @"\GitHub\update-checks.json";

    /// <summary>Opt in with XLTL_E2E=1.</summary>
    public override string? SkipReason => SkipUnlessOptedIn;

    protected override SandboxOptions CreateOptions()
    {
        var options = new SandboxOptions
        {
            // Cairo takes a few seconds to build its windows; installs download a repo zip.
            DefaultTimeout = TimeSpan.FromSeconds(15),
            // Agent in the sandbox's notification area (status, console toggle) instead of a visible console.
            AgentTray = true,
            Setup = async sandbox =>
            {
                // WinSparkle asks about automatic updates on the second launch. Answer it up front.
                await sandbox.RunAsync("reg.exe",
                    @"add ""HKCU\Software\Cairo Development Team\Cairo Desktop Environment\WinSparkle"" /v CheckForUpdates /t REG_SZ /d 0 /f");
                await sandbox.RunAsync("cmd.exe",
                    $@"/c mkdir ""{ExtensionsDir}"" & copy /y ""{ExtensionGuestDir}\CairoDesktop.ThemeManager.dll"" ""{ExtensionsDir}\"" & copy /y ""{WeatherGuestDir}\CairoDesktop.Weather.dll"" ""{ExtensionsDir}\""");
                await sandbox.RunAsync("cmd.exe",
                    $@"/c copy /y ""{SystemStatsGuestDir}\CairoDesktop.SystemStats.dll"" ""{ExtensionsDir}\""");
                await sandbox.RunAsync("cmd.exe",
                    $@"/c copy /y ""{WidgetsGuestDir}\CairoDesktop.Widgets.dll"" ""{ExtensionsDir}\""");
                await sandbox.RunAsync("cmd.exe",
                    $@"/c copy /y ""{ClipboardGuestDir}\CairoDesktop.ClipboardHistory.dll"" ""{ExtensionsDir}\""");
            },
        };
        options.MappedFolders.Add(new MappedFolder(HostDir("CAIRO_DIR", "CairoDefaultDir", "CairoDesktop.exe",
            "Run tests/CairoExtensions.E2E/build-cairo.ps1, or set CAIRO_DIR to a folder with CairoDesktop.exe."), CairoGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("THEMEMANAGER_DIR", "ExtensionDefaultDir", "CairoDesktop.ThemeManager.dll",
            "Build the tests (which builds the extension), or set THEMEMANAGER_DIR."), ExtensionGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("WEATHER_DIR", "WeatherDefaultDir", "CairoDesktop.Weather.dll",
            "Build the tests (which builds the extension), or set WEATHER_DIR."), WeatherGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("SYSTEMSTATS_DIR", "SystemStatsDefaultDir", "CairoDesktop.SystemStats.dll",
            "Build the tests (which builds the extension), or set SYSTEMSTATS_DIR."), SystemStatsGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("WIDGETS_DIR", "WidgetsDefaultDir", "CairoDesktop.Widgets.dll",
            "Build the tests (which builds the extension), or set WIDGETS_DIR."), WidgetsGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("CLIPBOARDHISTORY_DIR", "ClipboardDefaultDir", "CairoDesktop.ClipboardHistory.dll",
            "Build the tests (which builds the extension), or set CLIPBOARDHISTORY_DIR."), ClipboardGuestDir));
        return options;
    }

    private static string HostDir(string envVar, string metadataKey, string requiredFile, string hint)
    {
        var dir = Environment.GetEnvironmentVariable(envVar)
                  ?? typeof(CairoFixture).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                      .Single(a => a.Key == metadataKey).Value!;
        if (!File.Exists(Path.Combine(dir, requiredFile)))
            throw new InvalidOperationException($"No {requiredFile} in '{dir}'. {hint}");
        return dir;
    }
}
