using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CairoDesktop.NowPlaying
{
    /// <summary>What the menu bar says. Saved as a number, so new values go on the end.</summary>
    public enum BarStyle { TitleAndArtist, Title, Artist, Cycle }

    /// <summary>What sits next to the text. Saved as a number, so new values go on the end.</summary>
    public enum BarIcon { AlbumArt, Note, None }

    /// <summary>Saved to %LOCALAPPDATA%\Cairo Desktop\NowPlaying\settings.json.</summary>
    public sealed class NowPlayingSettings
    {
        public BarStyle Text { get; set; } = BarStyle.TitleAndArtist;
        public BarIcon Icon { get; set; } = BarIcon.AlbumArt;
        public bool ShowProgress { get; set; } = true;
        public bool HideWhenPaused { get; set; }

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "NowPlaying", "settings.json");

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        [JsonIgnore]
        public string FilePath { get; private set; }

        public static NowPlayingSettings Load(string path)
        {
            NowPlayingSettings s = null;
            try
            {
                if (File.Exists(path)) s = JsonSerializer.Deserialize<NowPlayingSettings>(File.ReadAllText(path));
            }
            catch { /* corrupt or unreadable: use the defaults */ }
            s = s ?? new NowPlayingSettings();
            if (!Enum.IsDefined(typeof(BarStyle), s.Text)) s.Text = BarStyle.TitleAndArtist;
            if (!Enum.IsDefined(typeof(BarIcon), s.Icon)) s.Icon = BarIcon.AlbumArt;
            s.FilePath = path;
            return s;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }
    }
}
