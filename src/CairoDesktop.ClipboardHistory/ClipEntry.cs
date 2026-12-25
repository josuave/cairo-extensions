using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace CairoDesktop.ClipboardHistory
{
    public enum ClipKind { Text, Image, Files }

    /// <summary>One copied thing. Content never changes after capture; only Pinned and CopiedUtc do.</summary>
    public sealed class ClipEntry
    {
        public ClipKind Kind { get; set; }
        public string Text { get; set; }
        /// <summary>The formatted versions of Text, when the source app offered them.</summary>
        public string Html { get; set; }
        public string Rtf { get; set; }
        public string[] Files { get; set; }
        public byte[] Png { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public DateTime CopiedUtc { get; set; } = DateTime.UtcNow;
        public bool Pinned { get; set; }

        /// <summary>Small decoded bitmap for the list (a WPF object; this file stays free of WPF so it can be unit tested).</summary>
        [JsonIgnore]
        public object Thumbnail { get; set; }

        /// <summary>What the text looks like (a link, a color...). Worked out when first shown.</summary>
        [JsonIgnore]
        public ClipContent Content => _content ?? (_content = Kind == ClipKind.Text ? ClipContent.Of(Text) : new ClipContent());
        private ClipContent _content;

        [JsonIgnore]
        public bool HasFormatting => Html != null || Rtf != null;

        /// <summary>Rough memory use of the content.</summary>
        [JsonIgnore]
        public long Size => 2L * ((Text?.Length ?? 0) + (Html?.Length ?? 0) + (Rtf?.Length ?? 0) + (Files?.Sum(f => f?.Length ?? 0) ?? 0)) + (Png?.Length ?? 0);

        [JsonIgnore]
        public bool IsValid => Kind == ClipKind.Text ? !string.IsNullOrWhiteSpace(Text)
            : Kind == ClipKind.Image ? Png != null && Png.Length > 0
            : Files != null && Files.Length > 0 && Files.All(f => !string.IsNullOrEmpty(f));

        /// <summary>Same content. Formatting is ignored: the same words copied from two apps are one entry.</summary>
        public bool SameContent(ClipEntry other)
        {
            if (other == null || other.Kind != Kind) return false;
            switch (Kind)
            {
                case ClipKind.Text: return string.Equals(Text, other.Text, StringComparison.Ordinal);
                case ClipKind.Image: return Png.Length == other.Png.Length && Png.SequenceEqual(other.Png);
                default: return Files.SequenceEqual(other.Files, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>Every word of the query must appear somewhere (any order, any case).</summary>
        public bool Matches(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            IEnumerable<string> haystacks = Kind == ClipKind.Text ? new[] { Text }
                : Kind == ClipKind.Files ? Files
                : new[] { "image " + Width + "x" + Height };
            return query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .All(word => haystacks.Any(h => h.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0));
        }

        /// <summary>What the list shows: whitespace collapsed to single spaces, cut at <paramref name="max"/> characters.</summary>
        public string Preview(int max = 160)
        {
            if (Kind == ClipKind.Image) return "Image";
            if (Kind == ClipKind.Files) return Shorten(string.Join(", ", Files.Select(NameOf)), max);
            return Shorten(Text, max);
        }

        public string Detail(DateTime nowUtc)
        {
            string age = Age(nowUtc - CopiedUtc, CopiedUtc);
            switch (Kind)
            {
                case ClipKind.Image: return Width + " × " + Height + " · " + age;
                case ClipKind.Files: return (Files.Length == 1 ? "1 file" : Files.Length + " files") + " · " + age;
                default:
                    switch (Content.Type)
                    {
                        case ContentType.Link: return (Content.Path == null ? "Link" : Shorten(Content.Path, 80)) + " · " + age;
                        case ContentType.Email: return "Email · " + age;
                        case ContentType.Color: return "Color · " + age;
                        case ContentType.Code:
                            int lines = ClipContent.LineCount(Text);
                            return (lines == 1 ? "Code" : "Code · " + lines + " lines") + " · " + age;
                        default: return age;
                    }
            }
        }

        private static string Age(TimeSpan age, DateTime utc)
        {
            if (age < TimeSpan.FromMinutes(1)) return "Just now";
            if (age < TimeSpan.FromHours(1)) return (int)age.TotalMinutes + " min ago";
            if (age < TimeSpan.FromDays(1)) return (int)age.TotalHours + " h ago";
            return utc.ToLocalTime().ToString("d");
        }

        private static string NameOf(string path)
        {
            // Not Path.GetFileName alone: it returns "" for "C:\" and does not split on '\' off Windows.
            string trimmed = path.TrimEnd('\\', '/');
            string name = trimmed.Substring(trimmed.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            return name.Length == 0 ? path : name;
        }

        private static string Shorten(string s, int max)
        {
            var sb = new StringBuilder(Math.Min(s.Length, max) + 1);
            bool space = false;
            foreach (char c in s)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) { space = sb.Length > 0; continue; }
                if (space) sb.Append(' ');
                space = false;
                if (sb.Length >= max)
                {
                    if (char.IsHighSurrogate(sb[sb.Length - 1])) sb.Length--;
                    return sb.ToString().TrimEnd() + "…";
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
