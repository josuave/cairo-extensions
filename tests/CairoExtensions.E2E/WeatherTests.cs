using System.Text.RegularExpressions;

namespace CairoExtensions.E2E;

/// <summary>Weather extension: needs internet in the sandbox (Open-Meteo).</summary>
public class WeatherTests(CairoFixture fixture) : CairoTest(fixture)
{
    private const string SettingsPath = CairoFixture.WeatherDataDir + @"\settings.json";
    private static readonly string? ShotsDir = Environment.GetEnvironmentVariable("THEMEMANAGER_SCREENSHOTS");

    [Fact]
    public async Task Menu_bar_shows_weather_and_asks_for_a_location_first()
    {
        var cairo = await LaunchCairoAsync();

        await Expect(cairo.Weather).ToBeVisibleAsync();
        await Expect(cairo.Weather).ToHaveTextAsync("Weather");
    }

    [Fact]
    public async Task Choosing_a_city_shows_its_temperature_and_saves_it()
    {
        var cairo = await LaunchCairoAsync();
        await cairo.OpenWeatherSettingsAsync();

        await cairo.WeatherSearch.FillAsync("Boston");
        await cairo.WeatherSearchButton.ClickAsync();
        await Expect(cairo.WeatherStatus).ToHaveTextAsync(new Regex("Click a place"), new AssertOptions { Timeout = TimeSpan.FromSeconds(30) });
        // Click only selects in UIA (and the first result is preselected); Enter chooses it.
        await cairo.WeatherResults.GetByRole(ControlType.ListItem).First.ClickAsync();
        await cairo.WeatherResults.PressAsync("Enter");
        await Expect(cairo.WeatherStatus).ToHaveTextAsync(new Regex("Using Boston"));

        // Header switches from "Weather" to a temperature like "34°" once the forecast arrives.
        await Expect(cairo.Weather).ToHaveTextAsync(new Regex(@"^-?\d+°$"), new AssertOptions { Timeout = TimeSpan.FromSeconds(30) });
        var json = await Sandbox.Files.ReadAllTextAsync(SettingsPath);
        Assert.Contains("\"LocationName\": \"Boston\"", json);

        if (!string.IsNullOrEmpty(ShotsDir))
        {
            Directory.CreateDirectory(ShotsDir);
            await File.WriteAllBytesAsync(Path.Combine(ShotsDir, "weather-settings.png"), await cairo.WeatherSettings.ScreenshotAsync());
        }

        // Survives a restart, and the dropdown opens with the forecast card.
        cairo = await RestartCairoAsync();
        await Expect(cairo.Weather).ToHaveTextAsync(new Regex(@"^-?\d+°$"), new AssertOptions { Timeout = TimeSpan.FromSeconds(30) });
        await cairo.Weather.ClickAsync();
        await Expect(cairo.WeatherSettingsMenuItem).ToBeVisibleAsync();
        if (!string.IsNullOrEmpty(ShotsDir))
        {
            await Task.Delay(800);
            await File.WriteAllBytesAsync(Path.Combine(ShotsDir, "weather-dropdown.png"), await Sandbox.ScreenshotAsync());
        }
        await cairo.Weather.PressAsync("Escape");
    }

    [Fact]
    public async Task Weather_widget_shows_on_the_desktop()
    {
        var cairo = await LaunchCairoAsync();
        await Expect(cairo.Widget("Weather")).ToBeVisibleAsync();
    }
}
