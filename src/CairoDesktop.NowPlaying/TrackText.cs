using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CairoDesktop.NowPlaying
{
    /// <summary>Wording for tracks and players. No WPF or Windows types, so it can be unit tested anywhere.</summary>
    public static class TrackText
    {
        /// <summary>What the menu bar shows: "Title · Artist", or whichever is known, or the player's name.</summary>
        public static string Bar(string title, string artist, string app)
        {
            title = Clean(title);
            artist = Clean(artist);
            if (title.Length == 0) return artist.Length > 0 ? artist : Clean(app);
            return artist.Length == 0 ? title : title + " · " + artist;
        }

        /// <summary>The texts the menu bar shows for a style, in order: more than one means it cycles.</summary>
        public static List<string> BarTexts(BarStyle style, string title, string artist, string album, string app)
        {
            string both = Bar(title, artist, app);
            title = Clean(title);
            artist = Clean(artist);
            album = Clean(album);
            var texts = new List<string>();
            switch (style)
            {
                case BarStyle.Title: texts.Add(title); break;
                case BarStyle.Artist: texts.Add(artist); break;
                case BarStyle.Cycle: texts.AddRange(new[] { title, artist, album }); break;
            }
            texts = texts.Where(t => t.Length > 0).Distinct().ToList();
            if (texts.Count == 0) texts.Add(both);
            return texts;
        }

        /// <summary>3:07, or 1:02:45 from an hour up.</summary>
        public static string Time(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return t.TotalHours >= 1
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", t.Minutes, t.Seconds);
        }

        /// <summary>One line: players may send line breaks or runs of spaces.</summary>
        public static string Clean(string s) =>
            string.IsNullOrWhiteSpace(s) ? "" : string.Join(" ", s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        private static readonly Dictionary<string, string> KnownApps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["msedge"] = "Microsoft Edge",
            ["chrome"] = "Google Chrome",
            ["firefox"] = "Firefox",
            ["308046B0AF4A39CB"] = "Firefox", // Firefox's default install registers a hash
            ["brave"] = "Brave",
            ["vlc"] = "VLC",
            ["Microsoft.ZuneMusic"] = "Media Player",
            ["Microsoft.ZuneVideo"] = "Movies & TV",
            ["SpotifyAB.SpotifyMusic"] = "Spotify",
            ["AppleInc.AppleMusicWin"] = "Apple Music",
        };

        /// <summary>
        /// A readable name from an AppUserModelID, which can be an exe name ("Spotify.exe"), a path, a bare id ("MSEdge"),
        /// or a Store id ("Publisher.App_hash!Entry").
        /// </summary>
        public static string AppName(string id)
        {
            id = Clean(id);
            if (id.Length == 0) return "";

            int bang = id.IndexOf('!');
            if (bang > 0)
            {
                string package = id.Substring(0, bang);
                int underscore = package.LastIndexOf('_');
                if (underscore > 0) package = package.Substring(0, underscore);
                if (KnownApps.TryGetValue(package, out string store)) return store;
                return Capitalize(package.Substring(package.LastIndexOf('.') + 1));
            }

            string name = id.Substring(id.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            if (KnownApps.TryGetValue(name, out string known)) return known;
            // Browser profiles and web apps add a suffix: "Chrome.UserData.Profile1", "Brave.ABC123".
            int dot = name.IndexOf('.');
            if (dot > 0)
            {
                if (KnownApps.TryGetValue(name.Substring(0, dot), out known)) return known;
                name = name.Substring(name.LastIndexOf('.') + 1);
            }
            return Capitalize(name);
        }

        private static string Capitalize(string s) =>
            s.Length == 0 ? s : s.Substring(0, 1).ToUpper(CultureInfo.CurrentCulture) + s.Substring(1);
    }
}
