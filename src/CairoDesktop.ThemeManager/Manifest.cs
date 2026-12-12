using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CairoDesktop.ThemeManager
{
    public sealed class InstalledRepo
    {
        public string Url { get; set; }
        public string Owner { get; set; }
        public string Name { get; set; }
        public string Branch { get; set; }       // resolved branch
        public bool TrackDefault { get; set; }    // branch came from repo default
        public string SubPath { get; set; }
        public string Commit { get; set; }
        public string InstalledAt { get; set; }
        public List<string> Files { get; set; } = new List<string>(); // theme file names (e.g. "Dracula.xaml")

        public string Key => $"{Owner}/{Name}".ToLowerInvariant();
        public string ShortCommit => string.IsNullOrEmpty(Commit) ? "" : Commit.Substring(0, System.Math.Min(7, Commit.Length));
        public IEnumerable<string> ThemeNames => Files.Select(Path.GetFileNameWithoutExtension).OrderBy(n => n);
    }

    internal sealed class Manifest
    {
        public List<InstalledRepo> Repos { get; set; } = new List<InstalledRepo>();

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        public static Manifest Load(string path)
        {
            if (!File.Exists(path)) return new Manifest();
            return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)) ?? new Manifest();
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public InstalledRepo Find(string key) => Repos.FirstOrDefault(r => r.Key == key);

        /// <summary>Which repo owns a theme file, if any.</summary>
        public InstalledRepo OwnerOf(string fileName) =>
            Repos.FirstOrDefault(r => r.Files.Any(f => string.Equals(f, fileName, System.StringComparison.OrdinalIgnoreCase)));
    }
}
