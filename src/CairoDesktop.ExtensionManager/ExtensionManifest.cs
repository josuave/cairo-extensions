using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CairoDesktop.ExtensionManager
{
    public sealed class InstalledExtension
    {
        public string Name { get; set; }          // package name, e.g. CairoDesktop.ThemeManager
        public string SourceKind { get; set; }    // "github" or "file"
        public string Owner { get; set; }
        public string Repo { get; set; }
        public string FilePath { get; set; }      // for "file"
        public string Version { get; set; }       // release tag, or file timestamp
        public string AssetName { get; set; }
        public string InstalledAt { get; set; }
        public List<string> Files { get; set; } = new List<string>(); // file names in the Extensions folder

        public string Key => (SourceKind == "github" ? $"{Owner}/{Repo}#{Name}" : $"file#{Name}").ToLowerInvariant();
        public string SourceLabel => SourceKind == "github" ? $"{Owner}/{Repo}" : "Installed from file";
    }

    internal sealed class ExtensionManifest
    {
        public List<InstalledExtension> Extensions { get; set; } = new List<InstalledExtension>();

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        public static ExtensionManifest Load(string path)
        {
            if (!File.Exists(path)) return new ExtensionManifest();
            return JsonSerializer.Deserialize<ExtensionManifest>(File.ReadAllText(path)) ?? new ExtensionManifest();
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public InstalledExtension FindByName(string name) =>
            Extensions.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

        public InstalledExtension OwnerOf(string fileName) =>
            Extensions.FirstOrDefault(e => e.Files.Any(f => string.Equals(f, fileName, StringComparison.OrdinalIgnoreCase)));
    }
}
