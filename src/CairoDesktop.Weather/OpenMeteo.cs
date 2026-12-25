using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CairoDesktop.Weather
{
    public sealed class Place
    {
        public string Name { get; set; }
        public string Detail { get; set; }      // "Massachusetts, United States"
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string Title => Name;
    }

    public sealed class HourPoint
    {
        public DateTime Time { get; set; }
        public double Temperature { get; set; }
        public int Code { get; set; }
        public bool IsDay { get; set; }
        public int? PrecipChance { get; set; }
    }

    public sealed class DayPoint
    {
        public DateTime Date { get; set; }
        public int Code { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        public int? PrecipChance { get; set; }
        public double? UvMax { get; set; }
        public DateTime? Sunrise { get; set; }
        public DateTime? Sunset { get; set; }
    }

    public sealed class Forecast
    {
        public DateTime Time { get; set; }          // location's local time of the reading
        public double Temperature { get; set; }
        public double FeelsLike { get; set; }
        public double Humidity { get; set; }
        public double WindSpeed { get; set; }
        public double WindDirection { get; set; }
        public double Precipitation { get; set; }
        public int Code { get; set; }
        public bool IsDay { get; set; }
        public double? UvIndex { get; set; }
        public double? Pressure { get; set; }       // hPa (sea level)
        public double? Visibility { get; set; }     // meters (converted if Open-Meteo sent feet)
        public int? AirQuality { get; set; }        // US AQI, from the separate air-quality API
        public string TempUnit { get; set; }        // "°F" / "°C"
        public string WindUnit { get; set; }        // "mph" / "km/h"
        public string PrecipUnit { get; set; }      // "inch" / "mm"
        public List<HourPoint> Hours { get; } = new List<HourPoint>();
        public List<DayPoint> Days { get; } = new List<DayPoint>();
        public DateTime FetchedAt { get; set; } = DateTime.Now;
    }

    /// <summary>Open-Meteo (https://open-meteo.com): free, no API key, CC BY 4.0 data.</summary>
    public sealed class OpenMeteoClient : IDisposable
    {
        private readonly HttpClient _http;

        public OpenMeteoClient(HttpMessageHandler handler = null)
        {
#if NETFRAMEWORK
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            _http = handler != null ? new HttpClient(handler) : new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(20);
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("CairoWeather/1.0");
        }

        public async Task<List<Place>> SearchAsync(string query, CancellationToken ct = default)
        {
            string lang = SafeLanguage();
            string url = "https://geocoding-api.open-meteo.com/v1/search?count=10&format=json&language=" + lang +
                         "&name=" + Uri.EscapeDataString(query.Trim());
            return ParsePlaces(await GetAsync(url, ct));
        }

        public async Task<Forecast> GetForecastAsync(double lat, double lon, bool fahrenheit, CancellationToken ct = default)
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:0.####}&longitude={1:0.####}" +
                "&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,precipitation,weather_code,wind_speed_10m,wind_direction_10m,uv_index,pressure_msl,visibility" +
                "&hourly=temperature_2m,weather_code,precipitation_probability,is_day" +
                "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,uv_index_max,sunrise,sunset" +
                "&timezone=auto&forecast_days=7{2}",
                lat, lon, fahrenheit ? "&temperature_unit=fahrenheit&wind_speed_unit=mph&precipitation_unit=inch" : "");
            return ParseForecast(await GetAsync(url, ct));
        }

        /// <summary>Current US AQI, or null. Separate service, so callers treat failure as "no data".</summary>
        public async Task<int?> GetAirQualityAsync(double lat, double lon, CancellationToken ct = default)
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://air-quality-api.open-meteo.com/v1/air-quality?latitude={0:0.####}&longitude={1:0.####}&current=us_aqi&timezone=auto", lat, lon);
            return ParseAirQuality(await GetAsync(url, ct));
        }

        private async Task<string> GetAsync(string url, CancellationToken ct)
        {
            using (HttpResponseMessage r = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                string body = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!r.IsSuccessStatusCode)
                {
                    string reason = null;
                    try { using (var d = JsonDocument.Parse(body)) reason = d.RootElement.GetProperty("reason").GetString(); } catch { }
                    throw new HttpRequestException("Open-Meteo: " + (reason ?? ((int)r.StatusCode + " " + r.ReasonPhrase)));
                }
                return body;
            }
        }

        private static string SafeLanguage()
        {
            try
            {
                string l = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return string.IsNullOrEmpty(l) || l == "iv" ? "en" : l;
            }
            catch { return "en"; }
        }

        // ---------- parsing (public for tests) ----------

        public static List<Place> ParsePlaces(string json)
        {
            var list = new List<Place>();
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                if (!doc.RootElement.TryGetProperty("results", out JsonElement results) || results.ValueKind != JsonValueKind.Array)
                    return list;
                foreach (JsonElement r in results.EnumerateArray())
                {
                    string[] parts = { Str(r, "admin1"), Str(r, "country") };
                    list.Add(new Place
                    {
                        Name = Str(r, "name"),
                        Detail = string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)).Distinct()),
                        Latitude = r.GetProperty("latitude").GetDouble(),
                        Longitude = r.GetProperty("longitude").GetDouble(),
                    });
                }
            }
            return list;
        }

        public static int? ParseAirQuality(string json)
        {
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                if (!doc.RootElement.TryGetProperty("current", out JsonElement cur)) return null;
                double? v = Num(cur, "us_aqi");
                return v.HasValue ? (int?)Math.Round(v.Value) : null;
            }
        }

        public static Forecast ParseForecast(string json)
        {
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                JsonElement root = doc.RootElement;
                JsonElement cur = root.GetProperty("current");
                JsonElement units = root.TryGetProperty("current_units", out JsonElement u) ? u : default;
                var f = new Forecast
                {
                    Time = Date(Str(cur, "time")) ?? DateTime.Now,
                    Temperature = Num(cur, "temperature_2m") ?? 0,
                    FeelsLike = Num(cur, "apparent_temperature") ?? 0,
                    Humidity = Num(cur, "relative_humidity_2m") ?? 0,
                    WindSpeed = Num(cur, "wind_speed_10m") ?? 0,
                    WindDirection = Num(cur, "wind_direction_10m") ?? 0,
                    Precipitation = Num(cur, "precipitation") ?? 0,
                    Code = (int)(Num(cur, "weather_code") ?? 0),
                    IsDay = (Num(cur, "is_day") ?? 1) != 0,
                    TempUnit = units.ValueKind == JsonValueKind.Object ? Str(units, "temperature_2m") ?? "°" : "°",
                    WindUnit = units.ValueKind == JsonValueKind.Object ? Str(units, "wind_speed_10m") ?? "" : "",
                    PrecipUnit = units.ValueKind == JsonValueKind.Object ? Str(units, "precipitation") ?? "" : "",
                    UvIndex = Num(cur, "uv_index"),
                    Pressure = Num(cur, "pressure_msl"),
                    Visibility = Num(cur, "visibility"),
                };
                // Visibility comes in feet when imperial units are requested.
                if (f.Visibility.HasValue && units.ValueKind == JsonValueKind.Object && Str(units, "visibility") == "ft")
                    f.Visibility = f.Visibility.Value * 0.3048;

                if (root.TryGetProperty("hourly", out JsonElement h))
                {
                    List<string> times = Strings(h, "time");
                    List<double?> temp = Nums(h, "temperature_2m"), code = Nums(h, "weather_code"),
                                  pop = Nums(h, "precipitation_probability"), day = Nums(h, "is_day");
                    for (int i = 0; i < times.Count; i++)
                    {
                        DateTime? t = Date(times[i]);
                        if (t == null || At(temp, i) == null) continue;
                        f.Hours.Add(new HourPoint
                        {
                            Time = t.Value,
                            Temperature = At(temp, i).Value,
                            Code = (int)(At(code, i) ?? 0),
                            IsDay = (At(day, i) ?? 1) != 0,
                            PrecipChance = At(pop, i) is double p ? (int?)Math.Round(p) : null,
                        });
                    }
                }

                if (root.TryGetProperty("daily", out JsonElement d))
                {
                    List<string> times = Strings(d, "time"), rise = Strings(d, "sunrise"), set = Strings(d, "sunset");
                    List<double?> code = Nums(d, "weather_code"), hi = Nums(d, "temperature_2m_max"),
                                  lo = Nums(d, "temperature_2m_min"), pop = Nums(d, "precipitation_probability_max"),
                                  uv = Nums(d, "uv_index_max");
                    for (int i = 0; i < times.Count; i++)
                    {
                        DateTime? t = Date(times[i]);
                        if (t == null || At(hi, i) == null || At(lo, i) == null) continue;
                        f.Days.Add(new DayPoint
                        {
                            Date = t.Value.Date,
                            Code = (int)(At(code, i) ?? 0),
                            High = At(hi, i).Value,
                            Low = At(lo, i).Value,
                            PrecipChance = At(pop, i) is double p ? (int?)Math.Round(p) : null,
                            UvMax = At(uv, i),
                            Sunrise = i < rise.Count ? Date(rise[i]) : null,
                            Sunset = i < set.Count ? Date(set[i]) : null,
                        });
                    }
                }
                return f;
            }
        }

        private static string Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static double? Num(JsonElement e, string name) =>
            e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;

        private static List<string> Strings(JsonElement e, string name)
        {
            var list = new List<string>();
            if (e.TryGetProperty(name, out JsonElement a) && a.ValueKind == JsonValueKind.Array)
                foreach (JsonElement v in a.EnumerateArray()) list.Add(v.ValueKind == JsonValueKind.String ? v.GetString() : null);
            return list;
        }

        private static List<double?> Nums(JsonElement e, string name)
        {
            var list = new List<double?>();
            if (e.TryGetProperty(name, out JsonElement a) && a.ValueKind == JsonValueKind.Array)
                foreach (JsonElement v in a.EnumerateArray()) list.Add(v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null);
            return list;
        }

        private static double? At(List<double?> list, int i) => i < list.Count ? list[i] : null;

        private static DateTime? Date(string s) =>
            !string.IsNullOrEmpty(s) && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) ? t : (DateTime?)null;

        public void Dispose() => _http.Dispose();
    }
}
