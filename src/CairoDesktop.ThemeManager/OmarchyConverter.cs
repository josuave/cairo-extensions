using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace CairoDesktop.ThemeManager
{
    /// <summary>
    /// Turns an Omarchy theme palette (read and resolved by <see cref="OmarchyPalette"/>) into a Cairo theme.
    /// The palette is reduced to ten roles (background, darker background, surface,
    /// border, text, muted text, accent, attention, red, green) and poured into the same
    /// templates the bundled "Omarchy *" themes were made from (Nord for dark, Catppuccin Latte for light).
    /// </summary>
    internal static class OmarchyConverter
    {
        private static readonly Regex Placeholder = new Regex(@"\{(bg|bgd|s1|brd|fg|mut|acc|sec|red|grn|name|source)\}", RegexOptions.Compiled);

        /// <summary>"omarchy-tokyo-night-theme" -> "Omarchy Tokyo Night".</summary>
        public static string ThemeName(string folderOrRepo)
        {
            string n = folderOrRepo ?? "";
            if (n.StartsWith("omarchy-", StringComparison.OrdinalIgnoreCase)) n = n.Substring(8);
            if (n.EndsWith("-theme", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 6);
            var words = n.Split(new[] { '-', '_', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1));
            string name = string.Join(" ", words);
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
            return "Omarchy " + (name.Length > 0 ? name : "Theme");
        }

        /// <summary>
        /// Builds the XAML from a palette <see cref="OmarchyPalette.Resolve"/> filled in,
        /// or returns null with a reason when the palette is incomplete.
        /// </summary>
        public static string Convert(IDictionary<string, string> p, string themeName, string source, out string problem)
        {
            problem = null;
            string Hex(string key) => p.TryGetValue(key, out string v) && OmarchyPalette.IsHex(v) ? v : null;

            string[] needed = { "background", "foreground", "red", "green" };
            string missing = string.Join(", ", needed.Where(k => Hex(k) == null));
            if (missing.Length > 0) { problem = "palette is missing " + missing; return null; }

            Rgb bg = Rgb.Parse(Hex("background")), fg = Rgb.Parse(Hex("foreground"));
            Rgb red = Rgb.Parse(Hex("red")), green = Rgb.Parse(Hex("green"));
            Rgb yellow = Rgb.Parse(Hex("yellow") ?? Hex("red"));
            Rgb accent = Rgb.Parse(Hex("accent") ?? Hex("blue") ?? Hex("green"));
            bool dark = !(p.TryGetValue("mode", out string mode) && mode == "light");

            var roles = new Dictionary<string, string>
            {
                ["bg"] = bg.Hex,
                ["bgd"] = bg.Mix(Rgb.Black, dark ? 0.26 : 0.05).Hex,
                ["s1"] = bg.Mix(fg, dark ? 0.08 : 0.117).Hex,
                ["brd"] = bg.Mix(fg, dark ? 0.12 : 0.21).Hex,
                ["fg"] = fg.Hex,
                ["mut"] = bg.Mix(fg, 0.33).Hex,
                ["acc"] = accent.Hex,
                ["sec"] = red.Mix(yellow, 0.5).Hex,
                ["red"] = red.Hex,
                ["grn"] = green.Hex,
                ["name"] = SecurityElement.Escape(themeName).Replace("--", "-"),
                ["source"] = SecurityElement.Escape(source).Replace("--", "-"),
            };

            string template = LoadTemplate(dark ? "OmarchyDark.xaml.tpl" : "OmarchyLight.xaml.tpl");
            return Placeholder.Replace(template, m => roles[m.Groups[1].Value]);
        }

        private static readonly Dictionary<string, string> Templates = new Dictionary<string, string>();

        private static string LoadTemplate(string file)
        {
            lock (Templates)
            {
                if (Templates.TryGetValue(file, out string t)) return t;
                Assembly asm = typeof(OmarchyConverter).Assembly;
                string res = asm.GetManifestResourceNames().First(n => n.EndsWith(file, StringComparison.OrdinalIgnoreCase));
                using (Stream s = asm.GetManifestResourceStream(res))
                using (var r = new StreamReader(s, Encoding.UTF8))
                    return Templates[file] = r.ReadToEnd();
            }
        }

        private struct Rgb
        {
            public double R, G, B;
            public static readonly Rgb Black = new Rgb();

            public static Rgb Parse(string hex) => new Rgb
            {
                R = int.Parse(hex.Substring(0, 2), NumberStyles.HexNumber),
                G = int.Parse(hex.Substring(2, 2), NumberStyles.HexNumber),
                B = int.Parse(hex.Substring(4, 2), NumberStyles.HexNumber),
            };

            public Rgb Mix(Rgb o, double t) => new Rgb { R = R + (o.R - R) * t, G = G + (o.G - G) * t, B = B + (o.B - B) * t };
            public string Hex => C(R) + C(G) + C(B);
            private static string C(double v) => ((int)Math.Round(Math.Max(0, Math.Min(255, v)), MidpointRounding.AwayFromZero)).ToString("X2");
        }
    }
}
