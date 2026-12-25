using CairoDesktop.Weather;
using System;
using Xunit;

public class OpenMeteoTests
{
    // Shape of a real /v1/forecast response (trimmed: 3 hours, 2 days).
    private const string ForecastJson = @"{
  ""latitude"": 42.36, ""longitude"": -71.06, ""timezone"": ""America/New_York"",
  ""current_units"": { ""time"": ""iso8601"", ""temperature_2m"": ""°F"", ""relative_humidity_2m"": ""%"", ""apparent_temperature"": ""°F"",
                     ""is_day"": """", ""precipitation"": ""inch"", ""weather_code"": ""wmo code"", ""wind_speed_10m"": ""mp/h"", ""wind_direction_10m"": ""°"" },
  ""current"": { ""time"": ""2026-12-12T19:45"", ""interval"": 900, ""temperature_2m"": 34.6, ""relative_humidity_2m"": 71, ""apparent_temperature"": 27.9,
               ""is_day"": 0, ""precipitation"": 0.00, ""weather_code"": 3, ""wind_speed_10m"": 9.4, ""wind_direction_10m"": 312 },
  ""hourly"": { ""time"": [""2026-12-12T19:00"", ""2026-12-12T20:00"", ""2026-12-12T21:00""],
              ""temperature_2m"": [35.1, 34.2, null], ""weather_code"": [3, 71, 73],
              ""precipitation_probability"": [5, 40, 65], ""is_day"": [0, 0, 0] },
  ""daily"": { ""time"": [""2026-12-12"", ""2026-12-13""], ""weather_code"": [3, 73],
             ""temperature_2m_max"": [41.0, 33.4], ""temperature_2m_min"": [30.2, 25.9],
             ""precipitation_probability_max"": [40, 85],
             ""sunrise"": [""2026-12-12T07:04"", ""2026-12-13T07:05""], ""sunset"": [""2026-12-12T16:12"", ""2026-12-13T16:12""] }
}";

    [Fact]
    public void ParsesCurrentHourlyAndDaily()
    {
        Forecast f = OpenMeteoClient.ParseForecast(ForecastJson);
        Assert.Equal(new DateTime(2026, 12, 12, 19, 45, 0), f.Time);
        Assert.Equal(34.6, f.Temperature);
        Assert.Equal(27.9, f.FeelsLike);
        Assert.Equal(71, f.Humidity);
        Assert.Equal(3, f.Code);
        Assert.False(f.IsDay);
        Assert.Equal("°F", f.TempUnit);
        Assert.Equal("mp/h", f.WindUnit);

        Assert.Equal(2, f.Hours.Count); // the null temperature is skipped
        Assert.Equal(40, f.Hours[1].PrecipChance);
        Assert.Equal(71, f.Hours[1].Code);

        Assert.Equal(2, f.Days.Count);
        Assert.Equal(new DateTime(2026, 12, 13), f.Days[1].Date);
        Assert.Equal(33.4, f.Days[1].High);
        Assert.Equal(25.9, f.Days[1].Low);
        Assert.Equal(85, f.Days[1].PrecipChance);
        Assert.Equal(new DateTime(2026, 12, 12, 16, 12, 0), f.Days[0].Sunset);
    }

    [Fact]
    public void ParsesPlaces()
    {
        const string json = @"{ ""results"": [
          { ""id"": 4930956, ""name"": ""Boston"", ""latitude"": 42.35843, ""longitude"": -71.05977, ""country"": ""United States"", ""admin1"": ""Massachusetts"" },
          { ""id"": 2655138, ""name"": ""Boston"", ""latitude"": 52.97633, ""longitude"": -0.02664, ""country"": ""United Kingdom"", ""admin1"": ""England"" },
          { ""id"": 1, ""name"": ""Monaco"", ""latitude"": 43.73, ""longitude"": 7.42, ""country"": ""Monaco"", ""admin1"": ""Monaco"" } ],
          ""generationtime_ms"": 0.5 }";
        var places = OpenMeteoClient.ParsePlaces(json);
        Assert.Equal(3, places.Count);
        Assert.Equal("Massachusetts, United States", places[0].Detail);
        Assert.Equal(-71.05977, places[0].Longitude);
        Assert.Equal("Monaco", places[2].Detail); // no "Monaco, Monaco"
    }

    [Fact]
    public void NoResultsIsEmpty() => Assert.Empty(OpenMeteoClient.ParsePlaces(@"{ ""generationtime_ms"": 0.2 }"));

    [Theory]
    [InlineData(0, true, IconKind.Sun)]
    [InlineData(0, false, IconKind.Moon)]
    [InlineData(2, true, IconKind.PartlyDay)]
    [InlineData(45, true, IconKind.Fog)]
    [InlineData(53, true, IconKind.Drizzle)]
    [InlineData(81, true, IconKind.Rain)]
    [InlineData(86, true, IconKind.Snow)]
    [InlineData(99, true, IconKind.Storm)]
    public void MapsWmoCodes(int code, bool day, IconKind expected) => Assert.Equal(expected, WeatherCodes.Icon(code, day));

    [Theory]
    [InlineData(0, "N")]
    [InlineData(312, "NW")]
    [InlineData(359, "N")]
    [InlineData(180, "S")]
    public void Compass(double deg, string expected) => Assert.Equal(expected, WeatherCodes.Compass(deg));
}
