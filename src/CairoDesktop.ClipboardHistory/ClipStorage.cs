using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// What reaches the disk, in %LOCALAPPDATA%\Cairo Desktop\ClipboardHistory: pinned entries (encrypted with DPAPI for
    /// the current user) and whether recording is paused. Everything else lives in memory only.
    /// </summary>
    internal sealed class ClipStorage
    {
        private readonly string _pinsPath;
        private readonly string _pausedPath;

        public ClipStorage(string folder)
        {
            _pinsPath = Path.Combine(folder, "pins.bin");
            _pausedPath = Path.Combine(folder, "paused");
        }

        public static string DefaultFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "ClipboardHistory");

        /// <summary>Survives a restart: resuming on its own would record things the user expects not to be.</summary>
        public bool Paused
        {
            get => File.Exists(_pausedPath);
            set
            {
                if (value)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_pausedPath));
                    File.WriteAllText(_pausedPath, "");
                }
                else if (File.Exists(_pausedPath)) File.Delete(_pausedPath);
            }
        }

        public List<ClipEntry> LoadPins()
        {
            if (!File.Exists(_pinsPath)) return new List<ClipEntry>();
            List<ClipEntry> pins = Parse(new TokenStore(_pinsPath).Load());
            if (pins != null) return pins;
            // Unreadable (another Windows account, damaged file): set it aside so the next pin doesn't overwrite it.
            File.Copy(_pinsPath, _pinsPath + ".unreadable", overwrite: true);
            return new List<ClipEntry>();
        }

        public void SavePins(IReadOnlyCollection<ClipEntry> pins)
        {
            if (pins.Count == 0)
            {
                if (File.Exists(_pinsPath)) File.Delete(_pinsPath);
                return;
            }
            string tmp = _pinsPath + ".tmp";
            new TokenStore(tmp).Save(JsonSerializer.Serialize(pins));
            if (File.Exists(_pinsPath)) File.Replace(tmp, _pinsPath, null);
            else File.Move(tmp, _pinsPath);
        }

        /// <summary>Null when the JSON can't be read.</summary>
        internal static List<ClipEntry> Parse(string json)
        {
            if (json == null) return null;
            try { return JsonSerializer.Deserialize<List<ClipEntry>>(json)?.Where(e => e != null && e.IsValid).ToList(); }
            catch (JsonException) { return null; }
        }
    }
}
