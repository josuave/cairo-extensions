using System;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// Honors the formats apps such as password managers put on the clipboard to stay out of clipboard histories.
    /// https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats
    /// </summary>
    public static class ClipboardPrivacy
    {
        /// <summary>Any data in this format means: do not record.</summary>
        public const string Exclude = "ExcludeClipboardContentFromMonitorProcessing";
        /// <summary>A DWORD; zero means: do not record.</summary>
        public const string CanInclude = "CanIncludeInClipboardHistory";
        /// <summary>Older convention, from before Windows had its own: do not record.</summary>
        public const string ViewerIgnore = "Clipboard Viewer Ignore";

        /// <param name="present">Whether a format is on the clipboard.</param>
        /// <param name="read">A format's bytes, or null if they can't be read.</param>
        public static bool MayRecord(Func<string, bool> present, Func<string, byte[]> read)
        {
            if (present(Exclude) || present(ViewerIgnore)) return false;
            if (!present(CanInclude)) return true;
            // The app has an opinion. If it can't be read, assume it said no.
            byte[] value = read(CanInclude);
            return value != null && value.Length >= 4 && BitConverter.ToUInt32(value, 0) != 0;
        }
    }
}
