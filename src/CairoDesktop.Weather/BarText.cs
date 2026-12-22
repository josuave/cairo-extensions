using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CairoDesktop.Weather
{
    /// <summary>Text for the menu bar and the card's detail chips. No WPF, so it is unit tested.</summary>
    internal static class BarText
    {
        public static DayPoint Today(Forecast f) =>
            f.Days.FirstOrDefault(d => d.Date == f.Time.Date) ?? f.Days.FirstOrDefault();

        /// <summary>The menu bar text for one stat (kept short so cycling barely changes the width), or null when the forecast has no value for it.</summary>
        public static string For(BarStat stat, Forecast f)
        {
            DayPoint today = Today(f);
            switch (stat)
            {
                case BarStat.Temperature: return Format.Temp(f.Temperature);
                case BarStat.Conditions: return WeatherCodes.Describe(f.Code) + "  " + Format.Temp(f.Temperature);
                case BarStat.FeelsLike: return "Feels " + Format.Temp(f.FeelsLike);
                case BarStat.HighLow: return today == null ? null : Format.Temp(today.High) + " / " + Format.Temp(today.Low);
                case BarStat.Humidity: return "Hum " + Math.Round(f.Humidity).ToString("0", CultureInfo.CurrentCulture) + "%";
                case BarStat.Wind: return Format.Wind(f);
                case BarStat.Rain: return today?.PrecipChance == null ? null : "Rain " + today.PrecipChance + "%";
                case BarStat.UV: return f.UvIndex == null || !f.IsDay ? null : "UV " + Uv(f.UvIndex.Value);
                case BarStat.AirQuality: return f.AirQuality == null ? null : "AQI " + f.AirQuality;
                default: return null;
            }
        }

        public static string For(BarMode mode, Forecast f)
        {
            switch (mode)
            {
                case BarMode.Conditions: return For(BarStat.Conditions, f);
                case BarMode.FeelsLike: return For(BarStat.FeelsLike, f) ?? For(BarStat.Temperature, f);
                case BarMode.HighLow: return For(BarStat.HighLow, f) ?? For(BarStat.Temperature, f);
                default: return For(BarStat.Temperature, f);
            }
        }

        /// <summary>The stats to rotate through: the picked ones that have a value right now (at least the temperature).</summary>
        public static List<string> Cycle(IEnumerable<BarStat> stats, Forecast f)
        {
            List<string> list = (stats ?? Enumerable.Empty<BarStat>()).Select(s => For(s, f)).Where(s => s != null).ToList();
            if (list.Count == 0) list.Add(For(BarStat.Temperature, f));
            return list;
        }

        public static string Label(BarStat stat)
        {
            switch (stat)
            {
                case BarStat.FeelsLike: return "Feels like";
                case BarStat.HighLow: return "High / low";
                case BarStat.Rain: return "Rain chance";
                case BarStat.AirQuality: return "Air quality";
                default: return stat.ToString();
            }
        }

        public static string Uv(double uv) => Math.Round(uv).ToString("0", CultureInfo.CurrentCulture);

        public static string UvLevel(double uv) =>
            uv < 2.5 ? "Low" : uv < 5.5 ? "Moderate" : uv < 7.5 ? "High" : uv < 10.5 ? "Very high" : "Extreme";

        public static string AqiLevel(int aqi) =>
            aqi <= 50 ? "Good" : aqi <= 100 ? "Moderate" : aqi <= 150 ? "Unhealthy for some" : aqi <= 200 ? "Unhealthy" : aqi <= 300 ? "Very unhealthy" : "Hazardous";

        public static bool Imperial(Forecast f) => f.TempUnit == "°F";

        public static string Pressure(Forecast f) =>
            f.Pressure == null ? null
            : Imperial(f) ? (f.Pressure.Value * 0.02953).ToString("0.00", CultureInfo.CurrentCulture) + " inHg"
            : Math.Round(f.Pressure.Value).ToString("0", CultureInfo.CurrentCulture) + " hPa";

        public static string Visibility(Forecast f)
        {
            if (f.Visibility == null) return null;
            double v = Imperial(f) ? f.Visibility.Value / 1609.344 : f.Visibility.Value / 1000;
            return (v < 10 ? v.ToString("0.#", CultureInfo.CurrentCulture) : Math.Round(v).ToString("0", CultureInfo.CurrentCulture)) + (Imperial(f) ? " mi" : " km");
        }
    }
}
