using System;
using System.Globalization;

namespace CairoDesktop.SystemStats
{
    public static class Format
    {
        public static string Percent(double value) => Math.Round(value).ToString("0", CultureInfo.CurrentCulture) + "%";

        /// <summary>Bytes per second as KB/s, MB/s or GB/s. Never plain bytes, which would only be flicker.</summary>
        public static string Rate(double bytesPerSecond)
        {
            double value = bytesPerSecond / 1024;
            if (Math.Round(value) < 1000) return value.ToString("0", CultureInfo.CurrentCulture) + " KB/s";
            value /= 1024;
            if (value < 999.5) return Short(value) + " MB/s";
            return Short(value / 1024) + " GB/s";
        }

        public static string Gigabytes(ulong bytes) => (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.CurrentCulture) + " GB";

        /// <summary>One decimal below 10, none above.</summary>
        private static string Short(double value) => value.ToString(value < 9.95 ? "0.0" : "0", CultureInfo.CurrentCulture);
    }
}
