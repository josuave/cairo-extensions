namespace CairoDesktop.Weather
{
    public enum IconKind { Sun, Moon, PartlyDay, PartlyNight, Cloud, Fog, Drizzle, Rain, Snow, Storm }

    /// <summary>WMO weather interpretation codes, as returned by Open-Meteo.</summary>
    public static class WeatherCodes
    {
        public static string Describe(int code)
        {
            switch (code)
            {
                case 0: return "Clear";
                case 1: return "Mostly clear";
                case 2: return "Partly cloudy";
                case 3: return "Cloudy";
                case 45: return "Fog";
                case 48: return "Freezing fog";
                case 51: return "Light drizzle";
                case 53: return "Drizzle";
                case 55: return "Heavy drizzle";
                case 56: case 57: return "Freezing drizzle";
                case 61: return "Light rain";
                case 63: return "Rain";
                case 65: return "Heavy rain";
                case 66: case 67: return "Freezing rain";
                case 71: return "Light snow";
                case 73: return "Snow";
                case 75: return "Heavy snow";
                case 77: return "Snow grains";
                case 80: return "Light showers";
                case 81: return "Showers";
                case 82: return "Heavy showers";
                case 85: return "Snow showers";
                case 86: return "Heavy snow showers";
                case 95: return "Thunderstorm";
                case 96: case 99: return "Thunderstorm with hail";
                default: return "Unknown";
            }
        }

        public static IconKind Icon(int code, bool isDay)
        {
            if (code == 0 || code == 1) return isDay ? IconKind.Sun : IconKind.Moon;
            if (code == 2) return isDay ? IconKind.PartlyDay : IconKind.PartlyNight;
            if (code == 3) return IconKind.Cloud;
            if (code == 45 || code == 48) return IconKind.Fog;
            if (code >= 51 && code <= 57) return IconKind.Drizzle;
            if ((code >= 61 && code <= 67) || (code >= 80 && code <= 82)) return IconKind.Rain;
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return IconKind.Snow;
            if (code >= 95) return IconKind.Storm;
            return IconKind.Cloud;
        }

        public static string Compass(double degrees)
        {
            string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int i = (int)System.Math.Round(((degrees % 360) + 360) % 360 / 45.0) % 8;
            return dirs[i];
        }
    }
}
