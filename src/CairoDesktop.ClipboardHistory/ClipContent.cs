using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CairoDesktop.ClipboardHistory
{
    public enum ContentType { Text, Link, Email, Color, Code }

    /// <summary>What a copied text looks like, so the list can show it as that. A guess for display only (and free of WPF, for the unit tests).</summary>
    public sealed class ClipContent
    {
        private const int Inspected = 4000;

        private static readonly Regex Hex = new Regex(@"^#(?:[0-9a-f]{3}|[0-9a-f]{6}|[0-9a-f]{8})$", RegexOptions.IgnoreCase);
        private static readonly Regex Rgb = new Regex(@"^rgba?\(\s*(\d{1,3})\s*[,\s]\s*(\d{1,3})\s*[,\s]\s*(\d{1,3})\s*(?:[,/]\s*(\d*\.?\d+)(%?)\s*)?\)$", RegexOptions.IgnoreCase);
        private static readonly Regex Mail = new Regex(@"^[^\s@<>,;:""()]+@[^\s@<>,;:""()]+\.[a-z]{2,}$", RegexOptions.IgnoreCase);
        private static readonly Regex LineEnd = new Regex(@"[;{}]\s*$", RegexOptions.Multiline);
        private static readonly Regex Operator = new Regex(@"=>|->|::|==|!=|&&|\|\||\+=|</|/>|\w\(\)|\w\[\d*\]|\$\{|"":");
        private static readonly Regex Keyword = new Regex(
            @"^\s*(?:(?:public|private|protected|internal|static|async|export|const|let|var|function|def|class|import|using|namespace|return|func|fn|struct|enum|interface)\s+[\w{(*""']"
            + @"|(?:if|for|foreach|while|switch)\s*\(|#include\b|<\w+[^>]*>|SELECT\s.+\sFROM\s)", RegexOptions.Multiline);
        private static readonly Regex Indented = new Regex(@"^(?:\t| {2,})\S", RegexOptions.Multiline);

        public ContentType Type { get; private set; }
        /// <summary>A link's domain; otherwise null.</summary>
        public string Domain { get; private set; }
        /// <summary>What follows a link's domain, or null when there is nothing.</summary>
        public string Path { get; private set; }
        /// <summary>A color as 0xAARRGGBB.</summary>
        public uint Argb { get; private set; }

        public static ClipContent Of(string text)
        {
            var content = new ClipContent();
            if (string.IsNullOrWhiteSpace(text)) return content;
            string head = (text.Length > Inspected ? text.Substring(0, Inspected) : text).Trim();
            if (text.Length <= Inspected && head.IndexOfAny(new[] { '\r', '\n' }) < 0)
            {
                if (TryColor(head, out uint argb))
                {
                    content.Type = ContentType.Color;
                    content.Argb = argb;
                    return content;
                }
                if (Mail.IsMatch(head))
                {
                    content.Type = ContentType.Email;
                    return content;
                }
                if (!head.Any(char.IsWhiteSpace) && Uri.TryCreate(head, UriKind.Absolute, out Uri uri)
                    && (uri.Scheme == "http" || uri.Scheme == "https") && uri.Host.Length > 0)
                {
                    content.Type = ContentType.Link;
                    content.Domain = (uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host.Substring(4) : uri.Host) + (uri.IsDefaultPort ? "" : ":" + uri.Port);
                    string rest = uri.PathAndQuery + uri.Fragment;
                    content.Path = rest == "/" ? null : rest;
                    return content;
                }
            }
            if (LooksLikeCode(head)) content.Type = ContentType.Code;
            return content;
        }

        private static bool TryColor(string s, out uint argb)
        {
            argb = 0;
            if (Hex.IsMatch(s))
            {
                string h = s.Substring(1);
                if (h.Length == 3)
                {
                    if (h.All(char.IsDigit)) return false; // "#123" is far more often an issue number
                    h = string.Concat(h.Select(c => new string(c, 2)));
                }
                uint v = uint.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                argb = h.Length == 8 ? (v >> 8) | (v << 24) : 0xFF000000 | v; // CSS order: #RRGGBBAA
                return true;
            }
            Match m = Rgb.Match(s);
            if (!m.Success) return false;
            uint r = uint.Parse(m.Groups[1].Value), g = uint.Parse(m.Groups[2].Value), b = uint.Parse(m.Groups[3].Value);
            if (r > 255 || g > 255 || b > 255) return false;
            double a = m.Groups[4].Success ? double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) / (m.Groups[5].Value == "%" ? 100 : 1) : 1;
            argb = (uint)Math.Round(Math.Max(0, Math.Min(1, a)) * 255) << 24 | r << 16 | g << 8 | b;
            return true;
        }

        /// <summary>Two different hints are needed: prose has the odd semicolon or arrow too.</summary>
        private static bool LooksLikeCode(string s) =>
            (LineEnd.IsMatch(s) ? 1 : 0) + (Operator.IsMatch(s) ? 1 : 0) + (Keyword.IsMatch(s) ? 1 : 0) + (Indented.IsMatch(s) ? 1 : 0) >= 2;

        /// <summary>The first lines of code as written, without the indentation they share.</summary>
        public static string Snippet(string text, int maxLines, int maxWidth = 120)
        {
            List<string> lines = (text.Length > Inspected ? text.Substring(0, Inspected) : text).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ")
                .Split('\n').Select(l => l.TrimEnd()).SkipWhile(l => l.Length == 0).Take(maxLines).ToList();
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            int indent = lines.Where(l => l.Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
            return string.Join("\n", lines.Select(l => l.Length == 0 ? l : l.Substring(indent, Math.Min(maxWidth, l.Length - indent))));
        }

        public static int LineCount(string text) => text.TrimEnd().Count(c => c == '\n') + 1;
    }
}
