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
    /// Turns an Omarchy theme (colors.toml, or the older alacritty.toml) into a Cairo theme.
    /// The terminal palette is reduced to ten roles (background, darker background, surface,
    /// border, text, muted text, accent, attention, red, green) and poured into the same
    /// templates the bundled "Omarchy *" themes were made from (Nord for dark, Catppuccin Latte for light).
    /// </summary>
    internal static class OmarchyConverter
    {
        public const string ColorsFile = "colors.toml";
        public const string AlacrittyFile = "alacritty.toml";

        private static readonly Regex KeyValue = new Regex(@"^\s*([A-Za-z0-9_]+)\s*=\s*[""']?(?:#|0x)([0-9A-Fa-f]{6})[""']?", RegexOptions.Compiled);
        private static readonly Regex Section = new Regex(@"^\s*\[\s*([^\]]+?)\s*\]", RegexOptions.Compiled);
        private static readonly Regex Placeholder = new Regex(@"\{(bg|bgd|s1|brd|fg|mut|acc|sec|red|grn|name|source)\}", RegexOptions.Compiled);
        private static readonly string[] AnsiNames = { "black", "red", "green", "yellow", "blue", "magenta", "cyan", "white" };

        public static bool IsPaletteFile(string fileName) =>
            string.Equals(fileName, ColorsFile, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fileName, AlacrittyFile, StringComparison.OrdinalIgnoreCase);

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

        /// <summary>Reads a palette file into the colors.toml key set (background, foreground, accent, color0..15).</summary>
        public static Dictionary<string, string> Parse(string fileName, string text)
        {
            bool alacritty = string.Equals(fileName, AlacrittyFile, StringComparison.OrdinalIgnoreCase);
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string section = "";
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                Match s = Section.Match(line);
                if (s.Success) { section = s.Groups[1].Value.ToLowerInvariant(); continue; }
                Match kv = KeyValue.Match(line);
                if (!kv.Success) continue;
                string key = kv.Groups[1].Value.ToLowerInvariant(), hex = kv.Groups[2].Value.ToUpperInvariant();

                if (!alacritty)
                {
                    if (section.Length == 0 && !d.ContainsKey(key)) d[key] = hex;
                    continue;
                }
                if (section == "colors.primary" && (key == "background" || key == "foreground")) d[key] = hex;
                int i = Array.IndexOf(AnsiNames, key);
                if (i >= 0 && section == "colors.normal") d["color" + i] = hex;
                if (i >= 0 && section == "colors.bright") d["color" + (i + 8)] = hex;
            }
            return d;
        }

        /// <summary>Builds the XAML, or returns null with a reason when the palette is incomplete.</summary>
        public static string Convert(Dictionary<string, string> p, string themeName, string source, out string problem)
        {
            problem = null;
            string[] needed = { "background", "foreground", "color1", "color2" };
            string missing = string.Join(", ", needed.Where(k => !p.ContainsKey(k)));
            if (missing.Length > 0) { problem = "palette is missing " + missing; return null; }

            Rgb bg = Rgb.Parse(p["background"]), fg = Rgb.Parse(p["foreground"]);
            Rgb red = Rgb.Parse(p["color1"]), green = Rgb.Parse(p["color2"]);
            Rgb yellow = p.TryGetValue("color3", out string y) ? Rgb.Parse(y) : red;
            Rgb accent = Rgb.Parse(p.TryGetValue("accent", out string a) ? a : p.TryGetValue("color4", out string b) ? b : p["color2"]);
            bool dark = bg.Luminance < 0.5;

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
            public double Luminance => (0.2126 * R + 0.7152 * G + 0.0722 * B) / 255;
            public string Hex => C(R) + C(G) + C(B);
            private static string C(double v) => ((int)Math.Round(Math.Max(0, Math.Min(255, v)), MidpointRounding.AwayFromZero)).ToString("X2");
        }
    }
}
