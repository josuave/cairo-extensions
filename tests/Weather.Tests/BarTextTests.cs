using CairoDesktop.Weather;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;

public class BarTextTests
{
    public BarTextTests() => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("en-US");

    private static Forecast Sample(bool day = true, int? aqi = 42)
    {
        var f = new Forecast
        {
            Time = new DateTime(2026, 12, 12, 13, 0, 0),
            Temperature = 34.6, FeelsLike = 27.9, Humidity = 71, WindSpeed = 9.4, WindDirection = 312,
            Code = 3, IsDay = day, UvIndex = 2.6, Pressure = 1016.2, Visibility = 24140, AirQuality = aqi,
            TempUnit = "°F", WindUnit = "mp/h",
        };
        f.Days.Add(new DayPoint { Date = new DateTime(2026, 12, 12), High = 41, Low = 30.2, PrecipChance = 40, UvMax = 3.1 });
        return f;
    }

    [Fact]
    public void FormatsEachStat()
    {
        Forecast f = Sample();
        Assert.Equal("35°", BarText.For(BarStat.Temperature, f));
        Assert.Equal("Cloudy  35°", BarText.For(BarStat.Conditions, f));
        Assert.Equal("Feels 28°", BarText.For(BarStat.FeelsLike, f));
        Assert.Equal("41° / 30°", BarText.For(BarStat.HighLow, f));
        Assert.Equal("Hum 71%", BarText.For(BarStat.Humidity, f));
        Assert.Equal("9 mph NW", BarText.For(BarStat.Wind, f));
        Assert.Equal("Rain 40%", BarText.For(BarStat.Rain, f));
        Assert.Equal("UV 3", BarText.For(BarStat.UV, f));
        Assert.Equal("AQI 42", BarText.For(BarStat.AirQuality, f));
    }

    [Fact]
    public void CycleSkipsStatsWithoutData()
    {
        Forecast f = Sample(day: false, aqi: null);
        var texts = BarText.Cycle(new[] { BarStat.Temperature, BarStat.UV, BarStat.AirQuality, BarStat.Rain }, f);
        Assert.Equal(new[] { "35°", "Rain 40%" }, texts);
    }

    [Fact]
    public void CycleFallsBackToTemperature()
    {
        Assert.Equal(new[] { "35°" }, BarText.Cycle(new[] { BarStat.AirQuality }, Sample(aqi: null)));
    }

    [Fact]
    public void ImperialAndMetricExtras()
    {
        Forecast f = Sample();
        Assert.Equal("30.01 inHg", BarText.Pressure(f));
        Assert.Equal("15 mi", BarText.Visibility(f));
        f.TempUnit = "°C";
        Assert.Equal("1016 hPa", BarText.Pressure(f));
        Assert.Equal("24 km", BarText.Visibility(f));
        f.Visibility = 800;
        Assert.Equal("0.8 km", BarText.Visibility(f));
    }

    [Theory]
    [InlineData(1.0, "Low"), InlineData(4, "Moderate"), InlineData(7, "High"), InlineData(9, "Very high"), InlineData(12, "Extreme")]
    public void UvLevels(double uv, string level) => Assert.Equal(level, BarText.UvLevel(uv));

    [Theory]
    [InlineData(30, "Good"), InlineData(80, "Moderate"), InlineData(120, "Unhealthy for some"), InlineData(180, "Unhealthy"), InlineData(250, "Very unhealthy"), InlineData(400, "Hazardous")]
    public void AqiLevels(int aqi, string level) => Assert.Equal(level, BarText.AqiLevel(aqi));

    [Fact]
    public void ParsesExtrasAndConvertsFeetVisibility()
    {
        Forecast f = OpenMeteoClient.ParseForecast(@"{
  ""current_units"": { ""temperature_2m"": ""°F"", ""visibility"": ""ft"" },
  ""current"": { ""time"": ""2026-12-12T13:00"", ""temperature_2m"": 34, ""uv_index"": 2.5, ""pressure_msl"": 1016.2, ""visibility"": 10000 },
  ""daily"": { ""time"": [""2026-12-12""], ""temperature_2m_max"": [41], ""temperature_2m_min"": [30], ""uv_index_max"": [3.1] } }");
        Assert.Equal(2.5, f.UvIndex);
        Assert.Equal(1016.2, f.Pressure);
        Assert.Equal(3048, f.Visibility.Value, 3);
        Assert.Equal(3.1, f.Days[0].UvMax);
    }

    [Fact]
    public void ParsesAirQuality()
    {
        Assert.Equal(37, OpenMeteoClient.ParseAirQuality(@"{""current"":{""time"":""2026-12-12T19:00"",""us_aqi"":36.6}}"));
        Assert.Null(OpenMeteoClient.ParseAirQuality(@"{""current"":{""us_aqi"":null}}"));
    }
}

public class WeatherSettingsTests
{
    [Fact]
    public void MigratesShowConditionsAndFillsDefaults()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, @"{""LocationName"":""Boston"",""Latitude"":42.36,""Longitude"":-71.06,""ShowConditions"":true,""RefreshMinutes"":1}");
        try
        {
            WeatherSettings s = WeatherSettings.Load(path);
            Assert.Equal(BarMode.Conditions, s.Bar);
            Assert.False(s.ShowConditions);
            Assert.Equal(5, s.RefreshMinutes);
            Assert.Equal(CycleTransition.Drift, s.Transition);
            Assert.False(s.AnimateIcon);
            Assert.Equal(IconPosition.Right, s.Icon);
            Assert.Equal(WeatherSettings.DefaultCycle, s.CycleStats);
            Assert.Single(s.Places);
            Assert.Equal("Boston", s.Places[0].Name);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RememberDedupesAndCaps()
    {
        var s = new WeatherSettings();
        for (int i = 0; i < 10; i++)
        {
            s.Use(new SavedPlace { Name = "P" + i, Latitude = i, Longitude = i });
        }
        Assert.Equal(WeatherSettings.MaxPlaces, s.Places.Count);
        Assert.Equal("P9", s.Places[0].Name);

        s.Use(new SavedPlace { Name = "P5 again", Latitude = 5.001, Longitude = 5.001 });
        Assert.Equal(WeatherSettings.MaxPlaces, s.Places.Count);
        Assert.Equal("P5 again", s.Places[0].Name);
        Assert.Single(s.Places, p => p.SameAs(5, 5));
        Assert.True(s.IsCurrent(s.Places[0]));
    }

    [Fact]
    public void SaveRoundTrips()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            WeatherSettings s = WeatherSettings.Load(path);
            s.Bar = BarMode.Cycle;
            s.Transition = CycleTransition.Blur;
            s.CycleStats = new() { BarStat.Temperature, BarStat.AirQuality };
            s.Use(new SavedPlace { Name = "Oslo", Latitude = 59.9, Longitude = 10.7 });
            s.Save();
            WeatherSettings t = WeatherSettings.Load(path);
            Assert.Equal(BarMode.Cycle, t.Bar);
            Assert.Equal(CycleTransition.Blur, t.Transition);
            Assert.Equal(new[] { BarStat.Temperature, BarStat.AirQuality }, t.CycleStats);
            Assert.Equal("Oslo", t.Places.Single().Name);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RandomNeverRepeatsOrPicksNone()
    {
        var rng = new Random(1);
        CycleTransition last = CycleTransition.None;
        for (int i = 0; i < 200; i++)
        {
            CycleTransition next = WeatherSettings.PickRandom(rng, last);
            Assert.NotEqual(last, next);
            Assert.Contains(next, WeatherSettings.RandomPool);
            last = next;
        }
    }

    [Fact]
    public void TransitionsShowDriftFirstNoneLastAndKeepSavedNumbers()
    {
        var order = WeatherSettings.TransitionOrder;
        Assert.Equal(CycleTransition.Drift, order.First());
        Assert.Equal(CycleTransition.None, order.Last());
        Assert.Equal(Enum.GetValues(typeof(CycleTransition)).Length, order.Distinct().Count());
        // Settings files store the number: styles that shipped first must keep theirs.
        Assert.Equal(0, (int)CycleTransition.Drift);
        Assert.Equal(1, (int)CycleTransition.Fade);
        Assert.Equal(2, (int)CycleTransition.Roll);
        Assert.Equal(3, (int)CycleTransition.Blur);
        Assert.Equal(4, (int)CycleTransition.None);
    }

    [Fact]
    public void UnknownTransitionFallsBackToDrift()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, "{ \"Transition\": 42 }");
            Assert.Equal(CycleTransition.Drift, WeatherSettings.Load(path).Transition);
        }
        finally { File.Delete(path); }
    }
}
