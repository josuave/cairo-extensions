using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CairoDesktop.ThemeManager
{
    /// <summary>
    /// Reads every palette format an Omarchy theme has used and resolves it the way Omarchy does.
    ///
    /// colors.toml has gone through several key sets, and themes in the wild use all of them:
    ///   2026-01  accent, cursor, foreground, background, selection_*, color0..color15
    ///            (the first release also had active_border_color / active_tab_background)
    ///   2026-06  adds mode and semantic names: bg, fg, dark_bg, lighter_bg, red ... purple
    ///   2026-06  purple renamed magenta; ANSI and duplicate keys dropped
    ///   2026-07  bg/fg short names renamed background/foreground, dark_background, ...
    /// Themes from before colors.toml only have terminal configs (alacritty.toml, kitty.conf,
    /// ghostty.conf); their accent lived in walker.css, hyprland.conf and mako.ini.
    ///
    /// <see cref="Resolve"/> is a port of Omarchy's bin/omarchy-theme-color, so a theme gets the same
    /// colors here as on Omarchy, whichever generation it was written for.
    /// </summary>
    internal static class OmarchyPalette
    {
        public const string ColorsFile = "colors.toml";
        public const string AlacrittyFile = "alacritty.toml";
        public const string KittyFile = "kitty.conf";
        public const string GhosttyFile = "ghostty.conf";
        public const string LightModeFile = "light.mode";

        /// <summary>Files that can define a theme's palette, best first.</summary>
        public static readonly string[] Sources = { ColorsFile, AlacrittyFile, KittyFile, GhosttyFile };

        /// <summary>Files from pre-colors.toml themes that only say which color is the accent.</summary>
        public static readonly string[] AccentHints = { "walker.css", "hyprland.conf", "mako.ini" };

        private static readonly string[] AnsiNames = { "black", "red", "green", "yellow", "blue", "magenta", "cyan", "white" };

        public static bool IsSource(string fileName) => Rank(fileName) >= 0;

        public static bool IsAccentHint(string fileName) =>
            AccentHints.Any(h => string.Equals(h, fileName, StringComparison.OrdinalIgnoreCase));

        /// <summary>0 for colors.toml, higher for older formats, -1 if not a palette file.</summary>
        public static int Rank(string fileName) =>
            Array.FindIndex(Sources, s => string.Equals(s, fileName, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Resolves a theme folder's palette from its files (file name -> text). Uses the newest palette
        /// file that yields a usable palette, else the newest one there is; <paramref name="sourceFile"/>
        /// says which, or is null if the folder has none.
        /// </summary>
        public static Dictionary<string, string> Load(IDictionary<string, string> files, out string sourceFile)
        {
            var byName = new Dictionary<string, string>(files, StringComparer.OrdinalIgnoreCase);
            bool light = byName.ContainsKey(LightModeFile);
            Dictionary<string, string> first = null;
            sourceFile = null;

            foreach (string source in Sources.Where(byName.ContainsKey))
            {
                Dictionary<string, string> raw = Read(source, byName[source]);
                Dictionary<string, string> resolved = Resolve(raw, light);
                if (Rank(source) > 0 && !raw.ContainsKey("accent") && resolved.TryGetValue("background", out string bg) && IsHex(bg))
                {
                    // Pre-colors.toml themes kept their accent outside the terminal palette. Some walker themes
                    // set selected-text to the background (it was text on the selection), so that is no accent.
                    string hint = AccentHints.Where(byName.ContainsKey).Select(h => ReadAccentHint(h, byName[h]))
                        .FirstOrDefault(h => h != null && Distance(h, bg) >= 64);
                    if (hint != null)
                    {
                        raw["accent"] = hint;
                        resolved = Resolve(raw, light);
                    }
                }
                if (first == null) { first = resolved; sourceFile = source; }
                if (new[] { "background", "foreground", "red", "green" }.All(k => resolved.TryGetValue(k, out string v) && IsHex(v)))
                {
                    sourceFile = source;
                    return resolved;
                }
            }
            return first;
        }

        // ---------- reading ----------

        /// <summary>
        /// Reads a palette file into colors.toml keys. colors.toml keys come back as written (colors as
        /// six upper-case hex digits, other values like mode verbatim); terminal configs come back as
        /// background, foreground, selection_background and color0..color15.
        /// </summary>
        public static Dictionary<string, string> Read(string fileName, string text)
        {
            switch (Rank(fileName))
            {
                case 0: return ReadColorsToml(text);
                case 1: return ReadAlacritty(text);
                case 2: return ReadKitty(text);
                case 3: return ReadGhostty(text);
                default: return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>Like Omarchy's parser: every key = value line counts, wherever it is, and a later line wins.</summary>
        private static Dictionary<string, string> ReadColorsToml(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in Lines(text))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().Trim('"', '\'').Trim();
                if (!Regex.IsMatch(key, "^[A-Za-z0-9_-]+$")) continue;
                string value = Unquote(line.Substring(eq + 1));
                d[key.ToLowerInvariant()] = Color(value) ?? value;
            }
            return d;
        }

        private static Dictionary<string, string> ReadAlacritty(string text)
        {
            // Flatten to "colors.normal.black" style paths: [colors.normal] black = ..., [colors] normal.black = ...,
            // and [colors] normal = { black = ..., ... } all land on the same path. The first value of a path wins.
            var flat = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string section = "";
            foreach (string raw in Lines(text))
            {
                string line = StripComment(raw).Trim();
                if (line.Length == 0) continue;
                if (line[0] == '[')
                {
                    int close = line.IndexOf(']');
                    section = close > 0 ? line.Substring(1, close - 1).Trim('[', ' ').Replace("\"", "").Replace(" ", "") : "";
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Replace("\"", "").Replace(" ", "");
                string value = line.Substring(eq + 1).Trim();
                string path = section.Length > 0 ? section + "." + key : key;

                if (value.StartsWith("{"))
                {
                    foreach (Match m in Regex.Matches(value, @"([A-Za-z0-9_]+)\s*=\s*(""[^""]*""|'[^']*'|[^,}\s]+)"))
                        Put(flat, path + "." + m.Groups[1].Value, Color(Unquote(m.Groups[2].Value)));
                }
                else Put(flat, path, Color(Unquote(value)));
            }

            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < 8; i++)
            {
                if (flat.TryGetValue("colors.normal." + AnsiNames[i], out string n)) d["color" + i] = n;
                if (flat.TryGetValue("colors.bright." + AnsiNames[i], out string b)) d["color" + (i + 8)] = b;
            }
            Copy(flat, "colors.primary.background", d, "background");
            Copy(flat, "colors.primary.foreground", d, "foreground");
            Copy(flat, "colors.selection.background", d, "selection_background");
            return d;
        }

        private static Dictionary<string, string> ReadKitty(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in Lines(text))
            {
                string[] parts = raw.Trim().Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || parts[0].StartsWith("#")) continue;
                string key = parts[0].ToLowerInvariant();
                if (key == "background" || key == "foreground" || key == "selection_background" || Regex.IsMatch(key, "^color([0-9]|1[0-5])$"))
                    Put(d, key, Color(StripComment(parts[1]).Trim()));
            }
            return d;
        }

        private static Dictionary<string, string> ReadGhostty(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in Lines(text))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.StartsWith("#") || eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string value = Unquote(line.Substring(eq + 1));
                if (key == "palette")
                {
                    Match m = Regex.Match(value, @"^(\d+)\s*=\s*(.+)$");
                    if (m.Success && int.Parse(m.Groups[1].Value) < 16) Put(d, "color" + m.Groups[1].Value, Color(m.Groups[2].Value));
                }
                else if (key == "background" || key == "foreground") Put(d, key, Color(value));
                else if (key == "selection-background") Put(d, "selection_background", Color(value));
            }
            return d;
        }

        /// <summary>The accent a pre-colors.toml theme showed: walker's selection, else Hyprland's active border, else mako's border.</summary>
        public static string ReadAccentHint(string fileName, string text)
        {
            Match m;
            switch (fileName.ToLowerInvariant())
            {
                case "walker.css":
                    m = Regex.Match(text, @"@define-color\s+selected-text\s+([^;]+);");
                    return m.Success ? Color(m.Groups[1].Value.Trim()) : null;
                case "hyprland.conf":
                    // $activeBorderColor = rgb(...), or col.active_border = rgba(...) rgba(...) 45deg (first stop).
                    m = Regex.Match(text, @"(?:\$activeBorderColor|col\.active_border)\s*=\s*((?:rgba?\([^)]*\)|0x[0-9A-Fa-f]{6,8}))");
                    string c = m.Success ? Color(m.Groups[1].Value) : null;
                    return c != null && Saturation(c) >= 0.25 ? c : null; // a grey border is not an accent
                case "mako.ini":
                    m = Regex.Match(text, @"^\s*border-color\s*=\s*(\S+)", RegexOptions.Multiline);
                    return m.Success ? Color(m.Groups[1].Value) : null;
                default:
                    return null;
            }
        }

        // ---------- resolving (port of omarchy-theme-color) ----------

        /// <summary>
        /// Fills in every key Omarchy resolves (background, foreground, red ... bright_magenta, accent,
        /// selection, muted, shades, mode), mapping legacy names both ways. <paramref name="lightModeFile"/>
        /// is whether the theme folder has a light.mode file.
        /// </summary>
        public static Dictionary<string, string> Resolve(IDictionary<string, string> raw, bool lightModeFile = false)
        {
            var c = new Dictionary<string, string>(raw, StringComparer.OrdinalIgnoreCase);
            string Get(string k) => c.TryGetValue(k, out string v) && !string.IsNullOrEmpty(v) ? v : null;
            void Alias(string key, string from) { if (Get(key) == null && Get(from) != null) c[key] = c[from]; }
            void Default(string key, params string[] from) { if (Get(key) == null) { string v = from.Select(Get).FirstOrDefault(x => x != null); if (v != null) c[key] = v; } }
            void Derive(string key, string baseKey, string toward, double amount) { if (Get(key) == null && Get(baseKey) != null) c[key] = Mix(c[baseKey], toward, amount); }

            var shortNames = new (string full, string shortName)[]
            {
                ("background", "bg"), ("dark_background", "dark_bg"), ("darker_background", "darker_bg"), ("lighter_background", "lighter_bg"),
                ("foreground", "fg"), ("dark_foreground", "dark_fg"), ("light_foreground", "light_fg"), ("bright_foreground", "bright_fg"),
            };
            foreach (var (full, s) in shortNames) Alias(full, s);

            // Themes generated before the semantic palette may only define ANSI names.
            Alias("background", "color0");
            Alias("foreground", "color7");
            if (Get("background") != null) c["color0"] = c["background"];
            if (Get("foreground") != null) c["color7"] = c["foreground"];

            string[] semantic = { "red", "green", "yellow", "blue", "magenta", "cyan" };
            for (int i = 0; i < semantic.Length; i++)
            {
                Alias(semantic[i], "color" + (i + 1));
                Alias("bright_" + semantic[i], "color" + (i + 9));
            }
            Alias("magenta", "purple");
            Alias("bright_magenta", "bright_purple");

            Default("light_foreground", "color7", "foreground");
            Default("bright_foreground", "color15", "foreground");
            if (Get("bright_foreground") != null) c["cursor"] = c["bright_foreground"];
            Default("lighter_background", "color0", "background");
            Default("dark_foreground", "color8", "foreground");
            Default("muted", "color8", "dark_foreground");
            Default("selection", "selection_background", "color8", "color0", "background");
            Default("selection_background", "selection");
            Default("selection_foreground", "bright_foreground");
            Default("orange", "yellow");
            if (Get("brown") == null && Get("orange") != null) c["brown"] = Mix(c["orange"], "000000", 0.5);

            Derive("dark_background", "background", "000000", 0.25);
            Derive("darker_background", "background", "000000", 0.5);
            foreach (string s in semantic) Derive("bright_" + s, s, "FFFFFF", 0.2);
            Alias("purple", "magenta");
            Alias("bright_purple", "bright_magenta");

            string[] ansi = { "background", "red", "green", "yellow", "blue", "magenta", "cyan", "foreground",
                              "muted", "bright_red", "bright_green", "bright_yellow", "bright_blue", "bright_magenta", "bright_cyan", "bright_foreground" };
            for (int i = 0; i < ansi.Length; i++) Alias("color" + i, ansi[i]);
            Alias("accent", "color4");

            foreach (var (full, s) in shortNames)
                if (Get(full) != null) c[s] = c[full];

            // Mode: mode key, legacy theme_type key, a light.mode file, background luminance, dark.
            string mode = Get("mode") ?? Get("theme_type");
            if (mode == null)
            {
                string bg = Get("background");
                mode = lightModeFile ? "light"
                    : bg != null && IsHex(bg) ? (Channel(bg, 0) + Channel(bg, 2) + Channel(bg, 4) > 382 ? "light" : "dark")
                    : "dark";
            }
            c["mode"] = c["theme_type"] = mode.Trim().ToLowerInvariant();
            return c;
        }

        // ---------- colors ----------

        /// <summary>
        /// A color in any form these files use (#RRGGBB, #RRGGBBAA, 0xRRGGBB, RRGGBB, #RGB, rgb(r, g, b),
        /// rgba(r, g, b, a), Hyprland's rgb(RRGGBB) / rgba(RRGGBBAA)) as six upper-case hex digits, or null.
        /// </summary>
        public static string Color(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string v = value.Trim().Trim('"', '\'').Trim();

            Match m = Regex.Match(v, @"^(?:#|0[xX])?([0-9A-Fa-f]{6})(?:[0-9A-Fa-f]{2})?$");
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();

            m = Regex.Match(v, @"^#([0-9A-Fa-f])([0-9A-Fa-f])([0-9A-Fa-f])$");
            if (m.Success) return string.Concat(m.Groups[1].Value, m.Groups[1].Value, m.Groups[2].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[3].Value).ToUpperInvariant();

            m = Regex.Match(v, @"^rgba?\(\s*([0-9A-Fa-f]{6})(?:[0-9A-Fa-f]{2})?\s*\)$");
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();

            m = Regex.Match(v, @"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*(?:,\s*[\d.]+%?\s*)?\)$");
            if (m.Success)
                return string.Concat(Enumerable.Range(1, 3).Select(i => Math.Min(255, int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToString("X2")));

            return null;
        }

        public static bool IsHex(string v) => v != null && Regex.IsMatch(v, "^[0-9A-Fa-f]{6}$");

        /// <summary>Like Omarchy's mix_color: <paramref name="amount"/> of the way from one color to the other.</summary>
        public static string Mix(string from, string to, double amount)
        {
            if (!IsHex(from)) from = "000000";
            if (!IsHex(to)) to = "000000";
            return string.Concat(new[] { 0, 2, 4 }.Select(i =>
                ((int)Math.Round(Channel(from, i) * (1 - amount) + Channel(to, i) * amount, MidpointRounding.AwayFromZero)).ToString("X2")));
        }

        private static int Channel(string hex, int at) => int.Parse(hex.Substring(at, 2), NumberStyles.HexNumber);

        private static double Distance(string a, string b) =>
            Math.Sqrt(new[] { 0, 2, 4 }.Sum(i => Math.Pow(Channel(a, i) - Channel(b, i), 2)));

        private static double Saturation(string hex)
        {
            double r = Channel(hex, 0) / 255.0, g = Channel(hex, 2) / 255.0, b = Channel(hex, 4) / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            return max == 0 ? 0 : (max - min) / max;
        }

        // ---------- text helpers ----------

        private static IEnumerable<string> Lines(string text) => (text ?? "").Replace("\r", "").Split('\n');

        /// <summary>The value between the first pair of quotes (ignoring any trailing comment), or the trimmed bare value.</summary>
        private static string Unquote(string value)
        {
            string v = value.Trim();
            if (v.Length > 0 && (v[0] == '"' || v[0] == '\''))
            {
                int end = v.IndexOf(v[0], 1);
                return end > 0 ? v.Substring(1, end - 1) : v.Substring(1);
            }
            return StripComment(v).Trim();
        }

        /// <summary>Drops a " # comment" tail, keeping a leading #RRGGBB.</summary>
        private static string StripComment(string line)
        {
            int at = line.IndexOf(" #", StringComparison.Ordinal);
            if (at < 0) at = line.IndexOf("\t#", StringComparison.Ordinal);
            string s = at >= 0 ? line.Substring(0, at) : line;
            return s.TrimStart().StartsWith("#") && !Regex.IsMatch(s.Trim(), "^#[0-9A-Fa-f]{3,8}$") ? "" : s;
        }

        private static void Put(Dictionary<string, string> d, string key, string value)
        {
            if (value != null && !d.ContainsKey(key)) d[key] = value;
        }

        private static void Copy(Dictionary<string, string> from, string fromKey, Dictionary<string, string> to, string toKey)
        {
            if (from.TryGetValue(fromKey, out string v)) to[toKey] = v;
        }
    }
}
