using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text.Json;

namespace CairoDesktop.Weather
{
    public enum UnitMode { Auto, Fahrenheit, Celsius }

    /// <summary>What the menu bar shows next to the icon.</summary>
    public enum BarMode { Temperature, Conditions, FeelsLike, HighLow, Cycle }

    /// <summary>One thing the menu bar can show; Cycle rotates through the ones picked.</summary>
    public enum BarStat { Temperature, Conditions, FeelsLike, HighLow, Humidity, Wind, Rain, UV, AirQuality }

    /// <summary>How Cycle mode moves from one stat to the next.</summary>
    /// Saved as a number, so new styles go on the end; <see cref="WeatherSettings.TransitionOrder"/> is the order shown.
    /// <summary>Where the weather icon sits relative to the menu bar text.</summary>
    public enum IconPosition { Left, Right, Hidden }

    public enum CycleTransition { Drift, Fade, Roll, Blur, None, Slide, Flip, Random }

    public sealed class SavedPlace
    {
        public string Name { get; set; }
        public string Detail { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        public bool SameAs(double lat, double lon) => Math.Abs(Latitude - lat) < 0.01 && Math.Abs(Longitude - lon) < 0.01;
    }

    /// <summary>Saved to %LOCALAPPDATA%\Cairo Desktop\Weather\settings.json.</summary>
    public sealed class WeatherSettings
    {
        public string LocationName { get; set; }
        public string LocationDetail { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public UnitMode Units { get; set; } = UnitMode.Auto;
        /// <summary>Old setting (before BarMode); read once and migrated.</summary>
        public bool ShowConditions { get; set; }
        public BarMode Bar { get; set; } = BarMode.Temperature;
        public List<BarStat> CycleStats { get; set; }
        public int CycleSeconds { get; set; } = 6;
        public CycleTransition Transition { get; set; } = CycleTransition.Drift;
        /// <summary>Play the cycle transition on the icon as well as the text.</summary>
        public bool AnimateIcon { get; set; }
        public IconPosition Icon { get; set; } = IconPosition.Right; // right: pinned next to the tray, text grows left
        public int RefreshMinutes { get; set; } = 15;
        public List<SavedPlace> Places { get; set; } = new List<SavedPlace>();

        public const int MaxPlaces = 8;
        /// <summary>Styles Random picks from: every animated one.</summary>
        public static readonly CycleTransition[] RandomPool =
        {
            CycleTransition.Drift, CycleTransition.Fade, CycleTransition.Slide, CycleTransition.Roll, CycleTransition.Flip, CycleTransition.Blur,
        };

        /// <summary>A random animated style, never the same as the previous one.</summary>
        public static CycleTransition PickRandom(Random rng, CycleTransition previous)
        {
            CycleTransition[] pool = RandomPool.Where(t => t != previous).ToArray();
            return pool[rng.Next(pool.Length)];
        }

        public static readonly CycleTransition[] TransitionOrder =
        {
            CycleTransition.Drift, CycleTransition.Fade, CycleTransition.Slide, CycleTransition.Roll,
            CycleTransition.Flip, CycleTransition.Blur, CycleTransition.Random, CycleTransition.None,
        };
        public static readonly int[] RefreshChoices = { 5, 10, 15, 30, 60 };
        public static readonly BarStat[] DefaultCycle = { BarStat.Temperature, BarStat.FeelsLike, BarStat.HighLow, BarStat.Rain, BarStat.Wind };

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
            s.Normalize();
            s.FilePath = path;
            return s;
        }

        /// <summary>Fixes values from old or hand-edited files.</summary>
        public void Normalize()
        {
            if (RefreshMinutes < 5) RefreshMinutes = 5;
            if (CycleSeconds < 2) CycleSeconds = 2;
            if (!Enum.IsDefined(typeof(IconPosition), Icon)) Icon = IconPosition.Right;
            if (!Enum.IsDefined(typeof(CycleTransition), Transition)) Transition = CycleTransition.Drift;
            if (ShowConditions)
            {
                if (Bar == BarMode.Temperature) Bar = BarMode.Conditions;
                ShowConditions = false;
            }
            CycleStats = (CycleStats ?? new List<BarStat>()).Where(x => Enum.IsDefined(typeof(BarStat), x)).Distinct().ToList();
            if (CycleStats.Count == 0) CycleStats = DefaultCycle.ToList();
            Places = (Places ?? new List<SavedPlace>()).Where(p => p != null && !string.IsNullOrEmpty(p.Name)).Take(MaxPlaces).ToList();
            if (HasLocation) Remember();
        }

        /// <summary>Makes the current location the first saved place (deduped, capped).</summary>
        public void Remember()
        {
            if (!HasLocation) return;
            double lat = Latitude.Value, lon = Longitude.Value;
            Places.RemoveAll(p => p.SameAs(lat, lon));
            Places.Insert(0, new SavedPlace { Name = LocationName, Detail = LocationDetail, Latitude = lat, Longitude = lon });
            if (Places.Count > MaxPlaces) Places.RemoveRange(MaxPlaces, Places.Count - MaxPlaces);
        }

        public void Use(SavedPlace p)
        {
            LocationName = p.Name;
            LocationDetail = p.Detail;
            Latitude = p.Latitude;
            Longitude = p.Longitude;
            Remember();
        }

        public bool IsCurrent(SavedPlace p) => HasLocation && p.SameAs(Latitude.Value, Longitude.Value);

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
