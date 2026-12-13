using System.Reflection;

[assembly: AssemblyFixture(typeof(ThemeManager.E2E.CairoThemeFixture))]
// One sandbox and one Cairo at a time.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace ThemeManager.E2E;

/// <summary>
/// One sandbox for the run: Cairo mapped at C:\Cairo, the Theme Manager build at C:\ThemeManager,
/// and the extension copied into the sandbox user's Cairo Extensions folder.
/// </summary>
public sealed class CairoThemeFixture : SandboxFixture
{
    public const string CairoGuestDir = @"C:\Cairo";
    public const string ExtensionGuestDir = @"C:\ThemeManager";
    public const string ExtensionManagerGuestDir = @"C:\ExtensionManager";
    public const string PackagesGuestDir = @"C:\Packages";
    public const string WeatherGuestDir = @"C:\Weather";
    public const string WallpaperGuestDir = @"C:\Wallpaper";

    public const string DataDir = @"C:\Users\WDAGUtilityAccount\AppData\Local\Cairo Desktop";
    public const string SettingsPath = DataDir + @"\settings.json";
    public const string ThemesDir = DataDir + @"\Themes";
    public const string ManagerDataDir = DataDir + @"\ThemeManager";
    public const string ExtensionsDir = DataDir + @"\Extensions";
    public const string ExtensionManagerDataDir = DataDir + @"\ExtensionManager";
    public const string WeatherDataDir = DataDir + @"\Weather";
    public const string WallpaperDataDir = DataDir + @"\WallpaperOfTheDay";
    public const string WallpaperDll = "CairoDesktop.WallpaperOfTheDay.dll";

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
                    $@"/c mkdir ""{ExtensionsDir}"" & copy /y ""{ExtensionGuestDir}\CairoDesktop.ThemeManager.dll"" ""{ExtensionsDir}\"" & copy /y ""{ExtensionManagerGuestDir}\CairoDesktop.ExtensionManager.dll"" ""{ExtensionsDir}\"" & copy /y ""{WeatherGuestDir}\CairoDesktop.Weather.dll"" ""{ExtensionsDir}\""");
            },
        };
        options.MappedFolders.Add(new MappedFolder(HostDir("CAIRO_DIR", "CairoDefaultDir", "CairoDesktop.exe",
            "Run tests/ThemeManager.E2E/build-cairo.ps1, or set CAIRO_DIR to a folder with CairoDesktop.exe."), CairoGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("THEMEMANAGER_DIR", "ExtensionDefaultDir", "CairoDesktop.ThemeManager.dll",
            "Build the tests (which builds the extension), or set THEMEMANAGER_DIR."), ExtensionGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("EXTENSIONMANAGER_DIR", "ExtensionManagerDefaultDir", "CairoDesktop.ExtensionManager.dll",
            "Build the tests (which builds the extension), or set EXTENSIONMANAGER_DIR."), ExtensionManagerGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("WEATHER_DIR", "WeatherDefaultDir", "CairoDesktop.Weather.dll",
            "Build the tests (which builds the extension), or set WEATHER_DIR."), WeatherGuestDir));
        // Not installed by default (it changes the desktop): WallpaperTests copies it in.
        options.MappedFolders.Add(new MappedFolder(HostDir("WALLPAPER_DIR", "WallpaperDefaultDir", WallpaperDll,
            "Build the tests (which builds the extension), or set WALLPAPER_DIR."), WallpaperGuestDir));
        options.MappedFolders.Add(new MappedFolder(HostDir("SAMPLE_PACKAGES_DIR", "SamplePackagesDefaultDir", "CairoDesktop.SampleExtension-net6.0-windows.zip",
            "Build the tests (which builds the sample extension)."), PackagesGuestDir));
        return options;
    }

    private static string HostDir(string envVar, string metadataKey, string requiredFile, string hint)
    {
        var dir = Environment.GetEnvironmentVariable(envVar)
                  ?? typeof(CairoThemeFixture).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                      .Single(a => a.Key == metadataKey).Value!;
        if (!File.Exists(Path.Combine(dir, requiredFile)))
            throw new InvalidOperationException($"No {requiredFile} in '{dir}'. {hint}");
        return dir;
    }
}
