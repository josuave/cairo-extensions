using System.Text.Json;

namespace ThemeManager.E2E;

/// <summary>Wallpaper of the Day: needs internet in the sandbox (Bing, Wikimedia).</summary>
public class WallpaperTests(CairoThemeFixture fixture) : ThemeManagerTest(fixture)
{
    private const string WallpaperSettingsPath = CairoThemeFixture.WallpaperDataDir + @"\settings.json";
    private static readonly TimeSpan Download = TimeSpan.FromSeconds(90);
    private static readonly string? ShotsDir = Environment.GetEnvironmentVariable("THEMEMANAGER_SCREENSHOTS");

    [Fact]
    public async Task Sets_todays_Bing_picture_on_Cairo_and_Windows()
    {
        var cairo = await LaunchCairoAsync(withWallpaper: true);
        await Expect(cairo.Wallpaper).ToBeVisibleAsync();

        var current = await WaitForJsonAsync(WallpaperSettingsPath, j => Current(j)?.TryGetProperty("LocalPath", out _) == true, Download);
        var c = Current(current)!.Value;
        Assert.Equal("Bing", c.GetProperty("Source").GetString());
        string path = c.GetProperty("LocalPath").GetString()!;
        Assert.StartsWith(CairoThemeFixture.WallpaperDataDir + @"\Images\bing-", path);
        Assert.True(await GuestFileExistsAsync(path));
        Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("Title").GetString()));

        // Cairo's own desktop background...
        await WaitForJsonAsync(CairoThemeFixture.SettingsPath,
            j => Str(j, "DesktopBackgroundType") == "cairoImageWallpaper" && string.Equals(Str(j, "CairoBackgroundImagePath"), path, StringComparison.OrdinalIgnoreCase),
            TimeSpan.FromSeconds(15));
        // ...and the Windows wallpaper (what shows while Explorer is the shell, as in the sandbox).
        var reg = await Sandbox.RunAsync("cmd.exe", $@"/c reg query ""HKCU\Control Panel\Desktop"" /v Wallpaper | findstr /i /c:""WallpaperOfTheDay""");
        Assert.Equal(0, reg.ExitCode);

        // The menu bar item is named after the picture.
        await Expect(cairo.Wallpaper).ToHaveTextAsync(c.GetProperty("Title").GetString()!);

        if (!string.IsNullOrEmpty(ShotsDir))
        {
            Directory.CreateDirectory(ShotsDir);
            await cairo.Wallpaper.ClickAsync();
            await Expect(cairo.WallpaperCard).ToBeVisibleAsync();
            await Task.Delay(800);
            await File.WriteAllBytesAsync(Path.Combine(ShotsDir, "wallpaper-dropdown.png"), await Sandbox.ScreenshotAsync());
            await cairo.Wallpaper.PressAsync("Escape");
        }
    }

    [Fact]
    public async Task Previous_day_switches_to_yesterdays_picture()
    {
        var cairo = await LaunchCairoAsync(withWallpaper: true);
        var first = Current(await WaitForJsonAsync(WallpaperSettingsPath, j => Current(j)?.TryGetProperty("LocalPath", out _) == true, Download))!.Value;
        string firstId = first.GetProperty("Id").GetString()!;

        await cairo.Wallpaper.ClickAsync();
        await Expect(cairo.WallpaperCard).ToBeVisibleAsync();
        await cairo.WallpaperPrevious.ClickAsync();

        var json = await WaitForJsonAsync(WallpaperSettingsPath,
            j => Current(j) is { } c && c.GetProperty("Id").GetString() != firstId && c.TryGetProperty("LocalPath", out var p) && p.ValueKind == JsonValueKind.String,
            Download);
        var prev = Current(json)!.Value;
        Assert.True(prev.GetProperty("Date").GetDateTime() < first.GetProperty("Date").GetDateTime());
        await WaitForJsonAsync(CairoThemeFixture.SettingsPath,
            j => string.Equals(Str(j, "CairoBackgroundImagePath"), prev.GetProperty("LocalPath").GetString(), StringComparison.OrdinalIgnoreCase),
            TimeSpan.FromSeconds(15));
        await cairo.Wallpaper.PressAsync("Escape");
    }

    [Fact]
    public async Task Switch_to_Wikimedia_then_turn_off_restores_the_old_background()
    {
        var cairo = await LaunchCairoAsync(withWallpaper: true);
        await WaitForJsonAsync(WallpaperSettingsPath, j => Current(j)?.TryGetProperty("LocalPath", out _) == true, Download);
        await cairo.OpenWallpaperSettingsAsync();

        await cairo.WallpaperSource("Wikimedia").ClickAsync();
        await WaitForJsonAsync(WallpaperSettingsPath,
            j => Current(j) is { } c && c.GetProperty("Source").GetString() == "Wikimedia" && c.TryGetProperty("LocalPath", out var p) && p.ValueKind == JsonValueKind.String,
            Download);
        await Expect(cairo.WallpaperStatus).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("picture of the day from Wikimedia Commons"));

        if (!string.IsNullOrEmpty(ShotsDir))
        {
            Directory.CreateDirectory(ShotsDir);
            await File.WriteAllBytesAsync(Path.Combine(ShotsDir, "wallpaper-settings.png"), await cairo.WallpaperSettings.ScreenshotAsync());
        }

        // Off: Cairo goes back to the background it had (the reset settings.json has none, so Cairo's default).
        await cairo.WallpaperEnabled.ClickAsync();
        await WaitForJsonAsync(WallpaperSettingsPath, j => j.GetProperty("Enabled").GetBoolean() == false, TimeSpan.FromSeconds(15));
        await WaitForJsonAsync(CairoThemeFixture.SettingsPath, j => Str(j, "DesktopBackgroundType") == "windowsDefaultBackground", TimeSpan.FromSeconds(15));
        var reg = await Sandbox.RunAsync("cmd.exe", $@"/c reg query ""HKCU\Control Panel\Desktop"" /v Wallpaper | findstr /i /c:""WallpaperOfTheDay""");
        Assert.NotEqual(0, reg.ExitCode);
    }

    private static JsonElement? Current(JsonElement root) =>
        root.TryGetProperty("Current", out var c) && c.ValueKind == JsonValueKind.Object ? c : null;

    private static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Polls a guest JSON file until <paramref name="match"/> holds; returns a detached copy of the root.</summary>
    private async Task<JsonElement> WaitForJsonAsync(string path, Func<JsonElement, bool> match, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        string? last = null;
        while (true)
        {
            try
            {
                last = await Sandbox.Files.ReadAllTextAsync(path);
                using var doc = JsonDocument.Parse(last);
                if (match(doc.RootElement)) return doc.RootElement.Clone();
            }
            catch (Exception) { /* not written yet, or mid-write */ }

            if (DateTime.UtcNow > deadline)
                throw new Xunit.Sdk.XunitException($"Timed out waiting on {path}. Last content:\n{last}");
            await Task.Delay(500);
        }
    }
}
