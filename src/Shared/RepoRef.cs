using System;
using System.Text.RegularExpressions;

namespace CairoDesktop.ManagerCommon
{
    /// <summary>
    /// A GitHub repo reference. Accepts:
    ///   owner/repo
    ///   https://github.com/owner/repo(.git)
    ///   https://github.com/owner/repo/tree/branch(/sub/path)
    ///   git@github.com:owner/repo.git
    /// </summary>
    internal sealed class RepoRef
    {
        public string Owner { get; set; }
        public string Name { get; set; }
        public string Branch { get; set; }   // null = default branch
        public string SubPath { get; set; }  // null = whole repo

        public string Key => $"{Owner}/{Name}".ToLowerInvariant();

        private static readonly Regex Short = new Regex(@"^(?<o>[\w.-]+)/(?<r>[\w.-]+)$");
        private static readonly Regex Https = new Regex(
            @"^https?://(www\.)?github\.com/(?<o>[\w.-]+)/(?<r>[\w.-]+?)(\.git)?(/tree/(?<b>[^/]+)(/(?<p>.+?))?)?/?$",
            RegexOptions.IgnoreCase);
        private static readonly Regex Ssh = new Regex(@"^git@github\.com:(?<o>[\w.-]+)/(?<r>[\w.-]+?)(\.git)?$", RegexOptions.IgnoreCase);

        public static bool TryParse(string input, out RepoRef repo)
        {
            repo = null;
            if (string.IsNullOrWhiteSpace(input)) return false;
            input = input.Trim();

            Match m = Https.Match(input);
            if (!m.Success) m = Ssh.Match(input);
            if (!m.Success) m = Short.Match(input);
            if (!m.Success) return false;

            repo = new RepoRef
            {
                Owner = m.Groups["o"].Value,
                Name = m.Groups["r"].Value,
                Branch = m.Groups["b"].Success ? Uri.UnescapeDataString(m.Groups["b"].Value) : null,
                SubPath = m.Groups["p"].Success ? Uri.UnescapeDataString(m.Groups["p"].Value).Trim('/') : null,
            };
            return true;
        }

        public override string ToString()
        {
            string s = $"https://github.com/{Owner}/{Name}";
            if (Branch != null) s += $"/tree/{Branch}";
            if (Branch != null && SubPath != null) s += $"/{SubPath}";
            return s;
        }
    }
}
