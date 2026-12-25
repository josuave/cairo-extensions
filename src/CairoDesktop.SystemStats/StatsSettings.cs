using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CairoDesktop.SystemStats
{
    public enum Stat { Network, Cpu, Memory }

    public enum WidgetSize { Small, Medium, Large }

    /// <summary>What the menu bar and the desktop widget show. Saved to %LOCALAPPDATA%\Cairo Desktop\SystemStats\settings.json.</summary>
    public sealed class StatsSettings
    {
        public bool ShowNetwork { get; set; } = true;
        public bool ShowCpu { get; set; } = true;
        public bool ShowMemory { get; set; } = true;

        public bool ShowWidget { get; set; } = true;
        public WidgetSize WidgetSize { get; set; } = WidgetSize.Medium;
        public bool WidgetLocked { get; set; }
        /// <summary>Where the user dragged the widget, in WPF units. Null: the default corner.</summary>
        public double? WidgetLeft { get; set; }
        public double? WidgetTop { get; set; }

        [JsonIgnore]
        public double WidgetScale => WidgetSize == WidgetSize.Small ? 0.8 : WidgetSize == WidgetSize.Large ? 1.35 : 1;

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "SystemStats", "settings.json");

        [JsonIgnore]
        public string FilePath { get; private set; }

        [JsonIgnore]
        public int ShownCount => (ShowNetwork ? 1 : 0) + (ShowCpu ? 1 : 0) + (ShowMemory ? 1 : 0);

        public bool IsShown(Stat stat) => stat == Stat.Network ? ShowNetwork : stat == Stat.Cpu ? ShowCpu : ShowMemory;

        /// <summary>Shows or hides a stat. The last one can't be hidden: the item would have nothing to click.</summary>
        public bool TrySetShown(Stat stat, bool shown)
        {
            if (!shown && IsShown(stat) && ShownCount == 1) return false;
            switch (stat)
            {
                case Stat.Network: ShowNetwork = shown; break;
                case Stat.Cpu: ShowCpu = shown; break;
                default: ShowMemory = shown; break;
            }
            return true;
        }

        public static StatsSettings Load(string path)
        {
            StatsSettings s = null;
            try
            {
                if (File.Exists(path)) s = JsonSerializer.Deserialize<StatsSettings>(File.ReadAllText(path));
            }
            catch { /* unreadable or corrupt file: start fresh */ }
            s = s ?? new StatsSettings();
            if (s.ShownCount == 0) s.ShowCpu = true;
            s.FilePath = path;
            return s;
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(FilePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
