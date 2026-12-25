using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CairoDesktop.Widgets
{
    public enum WidgetSize { Small, Medium, Large }

    /// <summary>What the user chose for one widget.</summary>
    public sealed class WidgetState
    {
        /// <summary>Null: never chosen, so the widget's own default applies.</summary>
        public bool? Shown { get; set; }
        public WidgetSize Size { get; set; } = WidgetSize.Medium;
        /// <summary>Where it was dragged, in screen pixels. Null: placed automatically.</summary>
        public int? Left { get; set; }
        public int? Top { get; set; }

        [JsonIgnore]
        public double Scale => Size == WidgetSize.Small ? 0.8 : Size == WidgetSize.Large ? 1.35 : 1;
    }

    /// <summary>Saved to %LOCALAPPDATA%\Cairo Desktop\Widgets\settings.json. Widgets that aren't installed any more keep their entry.</summary>
    public sealed class WidgetsSettings
    {
        public bool Locked { get; set; }
        public Dictionary<string, WidgetState> Widgets { get; set; } = new Dictionary<string, WidgetState>();

        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "Widgets", "settings.json");

        [JsonIgnore]
        public string FilePath { get; private set; }

        public WidgetState For(string id)
        {
            if (!Widgets.TryGetValue(id, out WidgetState state)) Widgets[id] = state = new WidgetState();
            return state;
        }

        public static WidgetsSettings Load(string path)
        {
            WidgetsSettings s = null;
            try
            {
                if (File.Exists(path)) s = JsonSerializer.Deserialize<WidgetsSettings>(File.ReadAllText(path));
            }
            catch { /* unreadable or corrupt file: start fresh */ }
            s = s ?? new WidgetsSettings();
            s.Widgets = (s.Widgets ?? new Dictionary<string, WidgetState>()).Where(w => w.Value != null).ToDictionary(w => w.Key, w => w.Value);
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
