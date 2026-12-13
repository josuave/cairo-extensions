using CairoDesktop.Common;
using Microsoft.Win32;
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace CairoDesktop.WallpaperOfTheDay
{
    /// <summary>
    /// Puts a picture on the desktop in both places it can come from: Cairo's own desktop (drawn only when Cairo is the shell)
    /// and the Windows wallpaper (what shows when Cairo runs alongside Explorer, and on the lock screen's blur).
    /// </summary>
    internal static class DesktopWallpaper
    {
        public const string CairoImageType = "cairoImageWallpaper";
        private const string DesktopKey = @"Control Panel\Desktop";

        /// <summary>Cairo reloads its desktop background when these settings change. UI thread.</summary>
        public static void ApplyCairo(Settings settings, string path, FitStyle style)
        {
            settings.CairoBackgroundImageStyle = (int)style;
            settings.CairoBackgroundImagePath = path;
            settings.DesktopBackgroundType = CairoImageType;
        }

        public static Task ApplyWindowsAsync(string path, FitStyle style) => Task.Run(() =>
        {
            (string wallpaperStyle, string tile) = WindowsStyle(style);
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DesktopKey))
            {
                key.SetValue("WallpaperStyle", wallpaperStyle);
                key.SetValue("TileWallpaper", tile);
            }
            SetWindowsWallpaper(path);
        });

        public static PreviousBackground Capture(Settings settings)
        {
            var p = new PreviousBackground
            {
                CairoType = settings.DesktopBackgroundType,
                CairoImagePath = settings.CairoBackgroundImagePath,
                CairoImageStyle = settings.CairoBackgroundImageStyle,
            };
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(DesktopKey))
                {
                    p.WindowsWallpaper = key?.GetValue("Wallpaper") as string;
                    p.WindowsStyle = key?.GetValue("WallpaperStyle") as string;
                    p.WindowsTile = key?.GetValue("TileWallpaper") as string;
                }
                // One of our own old pictures (e.g. settings were reset): nothing worth restoring.
                if (p.WindowsWallpaper != null && p.WindowsWallpaper.IndexOf(@"\WallpaperOfTheDay\", StringComparison.OrdinalIgnoreCase) >= 0)
                    p.WindowsWallpaper = null;
            }
            catch { }
            return p;
        }

        public static async Task RestoreAsync(Settings settings, PreviousBackground p, bool windowsToo)
        {
            if (p == null) return;
            settings.CairoBackgroundImageStyle = p.CairoImageStyle;
            settings.CairoBackgroundImagePath = p.CairoImagePath ?? "";
            settings.DesktopBackgroundType = string.IsNullOrEmpty(p.CairoType) ? "windowsDefaultBackground" : p.CairoType;
            if (!windowsToo || p.WindowsWallpaper == null) return;
            await Task.Run(() =>
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DesktopKey))
                {
                    if (p.WindowsStyle != null) key.SetValue("WallpaperStyle", p.WindowsStyle);
                    if (p.WindowsTile != null) key.SetValue("TileWallpaper", p.WindowsTile);
                }
                SetWindowsWallpaper(p.WindowsWallpaper);
            });
        }

        private static (string, string) WindowsStyle(FitStyle style)
        {
            switch (style)
            {
                case FitStyle.Tile: return ("0", "1");
                case FitStyle.Center: return ("0", "0");
                case FitStyle.Fit: return ("6", "0");
                case FitStyle.Stretch: return ("2", "0");
                case FitStyle.Span: return ("22", "0");
                default: return ("10", "0"); // Fill
            }
        }

        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDWININICHANGE = 0x02;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(int action, int param, string vparam, int winIni);

        private static void SetWindowsWallpaper(string path)
        {
            if (!SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the wallpaper");
        }
    }
}
