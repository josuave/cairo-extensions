using System;
using System.IO;

namespace CairoDesktop.ThemeManager
{
    internal sealed class ThemePaths
    {
        public string ThemesFolder { get; }
        public string DataFolder { get; }
        public string ManifestFile => Path.Combine(DataFolder, "repos.json");
        public string TokenFile => Path.Combine(DataFolder, "github-token.bin");

        public ThemePaths(string cairoDataFolder)
        {
            ThemesFolder = Path.Combine(cairoDataFolder, "Themes");
            DataFolder = Path.Combine(cairoDataFolder, "ThemeManager");
        }

        public static ThemePaths Default => new ThemePaths(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop"));
    }
}
