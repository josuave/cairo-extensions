using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CairoDesktop.WallpaperOfTheDay
{
    /// <summary>How the picture fills the screen. Values match Cairo's CairoWallpaperStyle.</summary>
    public enum FitStyle { Tile = 0, Center = 1, Fit = 2, Fill = 3, Stretch = 4, Span = 5 }

    /// <summary>The background that was in place before we took over, so turning the extension off puts it back.</summary>
    public sealed class PreviousBackground
    {
        public string CairoType { get; set; }
        public string CairoImagePath { get; set; }
        public int CairoImageStyle { get; set; }
        public string WindowsWallpaper { get; set; }
        public string WindowsStyle { get; set; }
        public string WindowsTile { get; set; }
    }

    /// <summary>Saved to %LOCALAPPDATA%\Cairo Desktop\WallpaperOfTheDay\settings.json.</summary>
    public sealed class WallpaperSettings
    {
        public bool Enabled { get; set; } = true;
        public WallpaperSource Source { get; set; } = WallpaperSource.Bing;
        public FitStyle Style { get; set; } = FitStyle.Fill;
        public bool SetWindowsWallpaper { get; set; } = true;
        public bool BingUhd { get; set; } = true;
        public string BingMarket { get; set; }
        public string NasaApiKey { get; set; }
        public int KeepDays { get; set; } = 14;

        public WallpaperInfo Current { get; set; }
        public PreviousBackground Previous { get; set; }

        public static string DataDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "WallpaperOfTheDay");

        public static string DefaultPath => Path.Combine(DataDir, "settings.json");

        [JsonIgnore]
        public string FilePath { get; private set; }

        [JsonIgnore]
        public string ImagesDir => Path.Combine(Path.GetDirectoryName(FilePath ?? DefaultPath), "Images");

        public WallpaperOptions Options => new WallpaperOptions { BingMarket = BingMarket, BingUhd = BingUhd, NasaApiKey = NasaApiKey };

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
        };

        public static WallpaperSettings Load(string path)
        {
            WallpaperSettings s = null;
            try
            {
                if (File.Exists(path)) s = JsonSerializer.Deserialize<WallpaperSettings>(File.ReadAllText(path), Json);
            }
            catch { /* corrupt file: start fresh */ }
            s = s ?? new WallpaperSettings();
            if (s.KeepDays < 1) s.KeepDays = 1;
            s.FilePath = path;
            return s;
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(FilePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }
    }
}
