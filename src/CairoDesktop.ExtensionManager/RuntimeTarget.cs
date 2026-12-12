using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CairoDesktop.ExtensionManager
{
    /// <summary>Which build of an extension fits the running Cairo (net480 / net6.0-windows / net10.0-windows ...).</summary>
    internal static class RuntimeTarget
    {
        private static readonly Regex TfmPattern = new Regex(@"^net(?<maj>\d+)(\.(?<min>\d+))?(-windows[\d.]*)?$", RegexOptions.IgnoreCase);

        /// <summary>Human label, e.g. ".NET 6.0.36".</summary>
        public static string Description => RuntimeInformation.FrameworkDescription;

        public static bool IsNetFramework => Description.StartsWith(".NET Framework", StringComparison.OrdinalIgnoreCase);

        public static int CoreMajor => Environment.Version.Major;

        /// <summary>
        /// Rank how well a TFM fits: 0 = exact, higher = older but compatible, null = can't load here.
        /// "net48"/"net480"/"net471" are .NET Framework; "net6.0-windows" etc are .NET.
        /// </summary>
        public static int? Score(string tfm)
        {
            if (string.IsNullOrEmpty(tfm)) return 1000; // asset without a TFM: last resort
            Match m = TfmPattern.Match(tfm);
            if (!m.Success) return null;
            int maj = int.Parse(m.Groups["maj"].Value);

            bool framework = !m.Groups["min"].Success && maj >= 40; // net48, net480, net471
            if (IsNetFramework) return framework ? 0 : (int?)null;
            if (framework) return null;
            if (maj > CoreMajor) return null;
            return CoreMajor - maj;
        }

        /// <summary>Picks the best asset per package; null TFM entries are a fallback.</summary>
        public static T Best<T>(IEnumerable<T> candidates, Func<T, string> tfmOf) =>
            candidates.Select(c => (c, score: Score(tfmOf(c))))
                      .Where(x => x.score != null)
                      .OrderBy(x => x.score)
                      .Select(x => x.c)
                      .FirstOrDefault();
    }
}
