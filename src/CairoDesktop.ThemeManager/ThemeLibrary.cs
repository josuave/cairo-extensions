using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace CairoDesktop.ThemeManager
{
    /// <summary>
    /// Loads theme dictionaries the way Cairo does (Cairo.xaml defaults, then the theme's overrides)
    /// so the manager window can preview a theme without applying it. Cached per theme.
    /// </summary>
    internal sealed class ThemeLibrary
    {
        public const string DefaultTheme = "Default";
        private const string CairoDefaultsUri = "pack://application:,,,/CairoDesktop;component/Themes/Cairo.xaml";

        private readonly ThemePaths _paths;
        private readonly Dictionary<string, ResourceDictionary> _cache = new Dictionary<string, ResourceDictionary>(StringComparer.OrdinalIgnoreCase);
        private ResourceDictionary _defaults;
        private bool _defaultsFailed;

        public ThemeLibrary(ThemePaths paths) => _paths = paths;

        /// <summary>Where a theme's file is, using Cairo's search order (install dir, then user folder).</summary>
        public string FindFile(string theme)
        {
            foreach (string dir in new[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Themes"), _paths.ThemesFolder })
            {
                string path = Path.Combine(dir, theme + ".xaml");
                if (File.Exists(path)) return path;
            }
            return null;
        }

        public bool IsBuiltIn(string theme) =>
            theme == DefaultTheme || File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Themes", theme + ".xaml"));

        /// <summary>Cairo defaults + the theme, or null if it can't be loaded.</summary>
        public ResourceDictionary Get(string theme)
        {
            if (_cache.TryGetValue(theme, out ResourceDictionary cached)) return cached;

            ResourceDictionary result = null;
            try
            {
                var merged = new ResourceDictionary();
                ResourceDictionary defaults = Defaults();
                if (defaults != null) merged.MergedDictionaries.Add(defaults);

                if (!string.Equals(theme, DefaultTheme, StringComparison.OrdinalIgnoreCase))
                {
                    string file = FindFile(theme);
                    if (file == null) return null;
                    merged.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(file, UriKind.Absolute) });
                }
                else if (defaults == null)
                {
                    return null;
                }

                result = merged;
            }
            catch
            {
                result = null;
            }

            _cache[theme] = result;
            return result;
        }

        /// <summary>Forget cached dictionaries (after install/update changes files).</summary>
        public void Invalidate() => _cache.Clear();

        private ResourceDictionary Defaults()
        {
            if (_defaults != null || _defaultsFailed) return _defaults;
            try
            {
                _defaults = new ResourceDictionary { Source = new Uri(CairoDefaultsUri, UriKind.Absolute) };
            }
            catch
            {
                _defaultsFailed = true; // e.g. not running inside Cairo
            }
            return _defaults;
        }

        /// <summary>Resource lookup with WPF's precedence: own keys, then merged dictionaries last-to-first.</summary>
        public static object Find(ResourceDictionary dict, string key)
        {
            if (dict == null) return null;
            if (dict.Contains(key)) return dict[key];
            for (int i = dict.MergedDictionaries.Count - 1; i >= 0; i--)
            {
                object v = Find(dict.MergedDictionaries[i], key);
                if (v != null) return v;
            }
            return null;
        }

        public static Brush Brush(ResourceDictionary dict, string key) => Find(dict, key) as Brush;

        public static bool IsDark(ResourceDictionary dict) => !(Find(dict, "EnableDarkMode") is bool b) || b;

        /// <summary>Opaque base under Cairo's translucent menu brushes, so windows look like Cairo's menus.</summary>
        public static Brush BaseFor(bool dark) =>
            dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));
    }
}
