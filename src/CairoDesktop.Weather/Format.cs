using System;
using System.Globalization;

namespace CairoDesktop.Weather
{
    internal static class Format
    {
        public static string Temp(double t) => ((int)Math.Round(t, MidpointRounding.AwayFromZero)).ToString(CultureInfo.CurrentCulture) + "°"; // int: no "-0°"

        public static string Hour(DateTime t)
        {
            string p = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern;
            return p.Contains("t") ? t.ToString("h tt", CultureInfo.CurrentCulture) : t.ToString("HH:mm", CultureInfo.CurrentCulture);
        }

        public static string Time(DateTime t) => t.ToString(CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern, CultureInfo.CurrentCulture);

        public static string Day(DateTime d, DateTime today) =>
            d.Date == today.Date ? "Today" : d.ToString("ddd", CultureInfo.CurrentCulture);

        public static string Wind(Forecast f) =>
            Math.Round(f.WindSpeed).ToString("0", CultureInfo.CurrentCulture) + " " + WindUnit(f.WindUnit) + " " + WeatherCodes.Compass(f.WindDirection);

        // Open-Meteo labels mph as "mp/h".
        public static string WindUnit(string unit) => unit == "mp/h" ? "mph" : unit;

        public static string Ago(DateTime t)
        {
            TimeSpan d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "just now";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " min ago";
            return "at " + Time(t);
        }
    }
}
