using System;
using System.Globalization;

namespace DiskSpaceFinder.Core
{
    /// <summary>Turns sizes and shares into short text for the screen.</summary>
    public static class SizeFormat
    {
        private static readonly string[] Units = { "bytes", "KB", "MB", "GB", "TB", "PB" };

        /// <summary>"512 bytes", "1.5 MB", "120 GB". Uses 1024 steps, like File Explorer.</summary>
        public static string Format(long bytes, CultureInfo culture = null)
        {
            culture = culture ?? CultureInfo.CurrentCulture;
            if (bytes < 0) bytes = 0;
            if (bytes == 1) return "1 byte";
            if (bytes < 1024) return bytes.ToString(culture) + " bytes";
            double value = bytes;
            var unit = 0;
            while (value >= 1024 && unit < Units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            // 1023.9 KB would round up to "1024 KB": step up instead.
            if (Math.Round(value, 1) >= 1024 && unit < Units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            var text = value >= 100 ? value.ToString("0", culture) : value.ToString("0.0", culture);
            return text + " " + Units[unit];
        }

        /// <summary>Share of the whole, 0 to 100. Zero when the whole is empty.</summary>
        public static double Percent(long part, long whole)
        {
            if (whole <= 0 || part <= 0) return 0;
            return Math.Min(100.0, part * 100.0 / whole);
        }

        /// <summary>"42 %", or "&lt;1 %" for a tiny share, or "0 %".</summary>
        public static string FormatPercent(double percent)
        {
            if (percent <= 0) return "0 %";
            if (percent < 1) return "<1 %";
            return Math.Round(percent, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>A simple text bar of solid blocks, longer for a bigger share. Any non-zero share shows at least one block.</summary>
        public static string Bar(double percent, int width = 12)
        {
            if (width <= 0) return "";
            var filled = (int)Math.Round(percent / 100.0 * width, MidpointRounding.AwayFromZero);
            if (percent > 0 && filled < 1) filled = 1;
            if (filled > width) filled = width;
            return new string('█', filled);
        }

        /// <summary>"1 item", "2,345 items".</summary>
        public static string Items(long count, CultureInfo culture = null) =>
            count.ToString("N0", culture ?? CultureInfo.CurrentCulture) + (count == 1 ? " item" : " items");
    }
}
