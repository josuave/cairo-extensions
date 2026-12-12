using System;
using System.IO;

namespace CairoDesktop.ExtensionManager
{
    internal sealed class ExtensionPaths
    {
        public string CairoDataFolder { get; }
        /// <summary>The per-user folder Cairo loads extension DLLs from.</summary>
        public string ExtensionsFolder => Path.Combine(CairoDataFolder, "Extensions");
        /// <summary>Extensions shipped next to CairoDesktop.exe (read-only to us).</summary>
        public string BuiltInExtensionsFolder { get; }
        public string DataFolder => Path.Combine(CairoDataFolder, "ExtensionManager");
        public string ManifestFile => Path.Combine(DataFolder, "extensions.json");

        public ExtensionPaths(string cairoDataFolder, string builtInFolder)
        {
            CairoDataFolder = cairoDataFolder;
            BuiltInExtensionsFolder = builtInFolder;
        }

        public static ExtensionPaths Default => new ExtensionPaths(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Extensions"));
    }
}
