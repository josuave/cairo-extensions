using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// Windows' icon for a kind of file. Looked up by extension, never by opening the file: it may be gone, or on a network
    /// drive that takes a minute to answer, and this runs on the shell's UI thread.
    /// </summary>
    internal static class FileIcons
    {
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80, SHGFI_ICON = 0x100, SHGFI_USEFILEATTRIBUTES = 0x10;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Null when there is no extension to go by (often a folder).</summary>
        public static ImageSource For(string path)
        {
            string extension;
            try { extension = Path.GetExtension(path); }
            catch (ArgumentException) { return null; }
            if (string.IsNullOrEmpty(extension)) return null;
            if (!Cache.TryGetValue(extension, out ImageSource icon)) Cache[extension] = icon = Load(extension);
            return icon;
        }

        private static ImageSource Load(string extension)
        {
            var info = new SHFILEINFO();
            SHGetFileInfo("file" + extension, FILE_ATTRIBUTE_NORMAL, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_USEFILEATTRIBUTES);
            if (info.hIcon == IntPtr.Zero) return null;
            try
            {
                BitmapSource icon = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();
                return icon;
            }
            catch (Exception) { return null; }
            finally { DestroyIcon(info.hIcon); }
        }
    }
}
