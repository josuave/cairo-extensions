using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace CairoDesktop.Weather
{
    public enum UnitMode { Auto, Fahrenheit, Celsius }

    /// <summary>Saved to %LOCALAPPDATA%\Cairo Desktop\Weather\settings.json.</summary>
    public sealed class WeatherSettings
    {
        public string LocationName { get; set; }
        public string LocationDetail { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public UnitMode Units { get; set; } = UnitMode.Auto;
        public bool ShowConditions { get; set; }
        public int RefreshMinutes { get; set; } = 15;

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "Weather", "settings.json");

        public bool HasLocation => Latitude.HasValue && Longitude.HasValue;

        public bool UseFahrenheit => Units == UnitMode.Fahrenheit ||
            (Units == UnitMode.Auto && !SafeIsMetric());

        private static bool SafeIsMetric()
        {
            try { return RegionInfo.CurrentRegion.IsMetric; } catch { return true; }
        }

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        [System.Text.Json.Serialization.JsonIgnore]
        public string FilePath { get; private set; }

        public static WeatherSettings Load(string path)
        {
            WeatherSettings s = null;
            try
            {
                if (File.Exists(path)) s = JsonSerializer.Deserialize<WeatherSettings>(File.ReadAllText(path));
            }
            catch { /* corrupt file: start fresh */ }
            s = s ?? new WeatherSettings();
            if (s.RefreshMinutes < 5) s.RefreshMinutes = 5;
            s.FilePath = path;
            return s;
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(FilePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }
    }
}
