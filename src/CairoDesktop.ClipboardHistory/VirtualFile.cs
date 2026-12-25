using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// Describes a file that only exists in memory, so a dragged image can be dropped into a folder without us writing it to
    /// disk first. Free of WPF, for the unit tests.
    /// </summary>
    public static class VirtualFile
    {
        public const string DescriptorFormat = "FileGroupDescriptorW";
        public const string ContentsFormat = "FileContents";

        private const int MaxName = 260; // characters, with the terminating zero
        private const uint FD_ATTRIBUTES = 0x4, FD_FILESIZE = 0x40, FD_PROGRESSUI = 0x4000, FD_UNICODE = 0x80000000;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;

        public static string ImageName(DateTime copied) => "Clipboard " + copied.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".png";

        /// <summary>A FILEGROUPDESCRIPTORW with one file.</summary>
        public static byte[] Descriptor(string name, long size)
        {
            if (string.IsNullOrEmpty(name) || name.Length >= MaxName) throw new ArgumentException("Not a usable file name.", nameof(name));
            var nameBytes = new byte[MaxName * 2];
            Encoding.Unicode.GetBytes(name, 0, name.Length, nameBytes, 0);
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(1u);                                                          // cItems
                w.Write(FD_ATTRIBUTES | FD_FILESIZE | FD_PROGRESSUI | FD_UNICODE);    // dwFlags
                w.Write(new byte[16 + 8 + 8]);                                        // clsid, sizel, pointl
                w.Write(FILE_ATTRIBUTE_NORMAL);
                w.Write(new byte[3 * 8]);                                             // creation, access and write times
                w.Write((uint)(size >> 32));
                w.Write((uint)size);
                w.Write(nameBytes);
                w.Flush();
                return stream.ToArray();
            }
        }
    }
}
