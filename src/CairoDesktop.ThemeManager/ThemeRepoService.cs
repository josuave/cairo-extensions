using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CairoDesktop.ThemeManager
{
    public sealed class InstallResult
    {
        public InstalledRepo Repo { get; set; }
        public bool Changed { get; set; }
        public List<string> Added { get; } = new List<string>();
        public List<string> Removed { get; } = new List<string>();
        public List<string> Skipped { get; } = new List<string>(); // "file: reason"

        public string Summary()
        {
            if (!Changed) return $"{Repo.Owner}/{Repo.Name} is up to date ({Repo.ShortCommit}).";
            string s = $"{Repo.Owner}/{Repo.Name} @ {Repo.ShortCommit}: {Repo.Files.Count} theme" + (Repo.Files.Count == 1 ? "" : "s");
            if (Added.Count > 0) s += $", {Added.Count} new";
            if (Removed.Count > 0) s += $", {Removed.Count} removed";
            if (Skipped.Count > 0) s += $", {Skipped.Count} skipped:\n  " + string.Join("\n  ", Skipped);
            return s;
        }
    }

    /// <summary>
    /// Omarchy-style "install a theme from a git repo", adapted to Cairo:
    /// Cairo themes are single .xaml files in one flat Themes folder, so a repo can hold
    /// many themes. We download the repo zip (no git needed), copy every ResourceDictionary
    /// .xaml into Themes, and keep a manifest of which repo owns which files.
    /// </summary>
    internal sealed class ThemeRepoService
    {
        private readonly ThemePaths _paths;
        private readonly TokenStore _tokens;

        public ThemeRepoService(ThemePaths paths)
        {
            _paths = paths;
            _tokens = TokenStore.Shared(Path.GetDirectoryName(paths.ThemesFolder));
        }

        public ThemePaths Paths => _paths;
        public bool HasToken => _tokens.HasToken;
        public void SetToken(string token) => _tokens.Save(token);

        public IReadOnlyList<InstalledRepo> GetRepos() => Manifest.Load(_paths.ManifestFile).Repos;

        public Task<InstallResult> InstallAsync(string url) =>
            RepoRef.TryParse(url, out RepoRef r)
                ? InstallOrUpdateAsync(r, force: true)
                : throw new ArgumentException("Enter a GitHub repo: owner/repo or https://github.com/owner/repo[/tree/branch/path]");

        public Task<InstallResult> UpdateAsync(InstalledRepo repo) =>
            InstallOrUpdateAsync(new RepoRef
            {
                Owner = repo.Owner,
                Name = repo.Name,
                Branch = repo.TrackDefault ? null : repo.Branch,
                SubPath = repo.SubPath
            }, force: false);

        public async Task<List<InstallResult>> UpdateAllAsync()
        {
            var results = new List<InstallResult>();
            foreach (InstalledRepo repo in GetRepos().ToList())
                results.Add(await UpdateAsync(repo));
            return results;
        }

        /// <summary>
        /// Repos whose branch has moved past the installed commit, keyed by <see cref="InstalledRepo.Key"/>, with the new commit.
        /// Checks only; a repo that can't be reached is left out.
        /// </summary>
        public async Task<Dictionary<string, string>> CheckUpdatesAsync()
        {
            var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<InstalledRepo> repos = GetRepos();
            if (repos.Count == 0) return updates;
            Exception lastError = null;
            int failed = 0;

            using (var gh = new GitHubClient(_tokens.Load()))
            {
                foreach (InstalledRepo repo in repos)
                {
                    try
                    {
                        string branch = repo.TrackDefault ? await gh.GetDefaultBranchAsync(repo.Owner, repo.Name) : repo.Branch;
                        string commit = await gh.GetHeadCommitAsync(repo.Owner, repo.Name, branch);
                        if (!string.Equals(commit, repo.Commit, StringComparison.OrdinalIgnoreCase))
                            updates[repo.Key] = commit;
                    }
                    catch (Exception ex) when (ex is GitHubException || ex is System.Net.Http.HttpRequestException || ex is TaskCanceledException)
                    {
                        // Deleted, private without a token, offline: the manager's Update reports it.
                        lastError = ex;
                        failed++;
                    }
                }
            }
            if (failed == repos.Count) throw lastError; // offline: keep what was known before
            return updates;
        }

        /// <summary>Deletes the repo's theme files. Returns the removed theme names.</summary>
        public List<string> Remove(InstalledRepo repo)
        {
            Manifest manifest = Manifest.Load(_paths.ManifestFile);
            InstalledRepo existing = manifest.Find(repo.Key);
            if (existing == null) return new List<string>();

            foreach (string file in existing.Files)
                TryDelete(Path.Combine(_paths.ThemesFolder, file));

            manifest.Repos.Remove(existing);
            manifest.Save(_paths.ManifestFile);
            return existing.ThemeNames.ToList();
        }

        private async Task<InstallResult> InstallOrUpdateAsync(RepoRef target, bool force)
        {
            using (var gh = new GitHubClient(_tokens.Load()))
            {
                bool trackDefault = target.Branch == null;
                string branch = target.Branch ?? await gh.GetDefaultBranchAsync(target.Owner, target.Name);
                string commit = await gh.GetHeadCommitAsync(target.Owner, target.Name, branch);

                Manifest manifest = Manifest.Load(_paths.ManifestFile);
                InstalledRepo previous = manifest.Find(target.Key);

                if (!force && previous != null && previous.Commit == commit)
                    return new InstallResult { Repo = previous, Changed = false };

                string zip = await gh.DownloadZipAsync(target.Owner, target.Name, commit);
                try
                {
                    var result = new InstallResult { Changed = true };
                    var repo = new InstalledRepo
                    {
                        Url = new RepoRef { Owner = target.Owner, Name = target.Name, Branch = trackDefault ? null : branch, SubPath = target.SubPath }.ToString(),
                        Owner = target.Owner,
                        Name = target.Name,
                        Branch = branch,
                        TrackDefault = trackDefault,
                        SubPath = target.SubPath,
                        Commit = commit,
                        InstalledAt = DateTime.UtcNow.ToString("o"),
                    };

                    Directory.CreateDirectory(_paths.ThemesFolder);
                    ExtractThemes(zip, target.SubPath, repo, manifest, result);

                    if (repo.Files.Count == 0)
                        throw new InvalidOperationException("No Cairo themes (.xaml ResourceDictionary files) or Omarchy themes (colors.toml, alacritty.toml, kitty.conf or ghostty.conf) found in that repo"
                            + (target.SubPath != null ? $" under '{target.SubPath}'." : ".")
                            + (result.Skipped.Count > 0 ? "\n  " + string.Join("\n  ", result.Skipped) : ""));

                    // Files the previous version had that the new one doesn't.
                    if (previous != null)
                    {
                        foreach (string old in previous.Files.Where(f => !repo.Files.Contains(f, StringComparer.OrdinalIgnoreCase)))
                        {
                            TryDelete(Path.Combine(_paths.ThemesFolder, old));
                            result.Removed.Add(Path.GetFileNameWithoutExtension(old));
                        }
                        manifest.Repos.Remove(previous);
                    }

                    manifest.Repos.Add(repo);
                    manifest.Repos = manifest.Repos.OrderBy(r => r.Key).ToList();
                    manifest.Save(_paths.ManifestFile);

                    result.Repo = repo;
                    return result;
                }
                finally
                {
                    TryDelete(zip);
                }
            }
        }

        private void ExtractThemes(string zipPath, string subPath, InstalledRepo repo, Manifest manifest, InstallResult result)
        {
            string prefix = string.IsNullOrEmpty(subPath) ? null : subPath.Replace('\\', '/').Trim('/') + "/";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // dir -> its Omarchy palette files, accent hints and light.mode (file name -> text)
            var omarchy = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    // GitHub zipballs wrap everything in "<owner>-<repo>-<sha>/".
                    int slash = entry.FullName.IndexOf('/');
                    string relative = slash >= 0 ? entry.FullName.Substring(slash + 1) : entry.FullName;
                    if (prefix != null && !relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    string fileName = Path.GetFileName(relative);

                    if (OmarchyPalette.IsSource(fileName) || OmarchyPalette.IsAccentHint(fileName) ||
                        fileName.Equals(OmarchyPalette.LightModeFile, StringComparison.OrdinalIgnoreCase))
                    {
                        // Possibly an Omarchy theme folder; OmarchyPalette picks the best palette file once all are read.
                        string dir = relative.Substring(0, relative.Length - fileName.Length);
                        if (!omarchy.TryGetValue(dir, out Dictionary<string, string> files))
                            omarchy[dir] = files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        if (entry.Length <= 1024 * 1024)
                            using (var r = new StreamReader(entry.Open()))
                                files[fileName] = r.ReadToEnd();
                        continue;
                    }

                    if (!entry.FullName.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.IsNullOrEmpty(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;

                    byte[] bytes;
                    using (Stream s = entry.Open())
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        bytes = ms.ToArray();
                    }
                    AddTheme(relative, fileName, bytes, repo, manifest, result, seen, quietIfNotTheme: true);
                }

                foreach (KeyValuePair<string, Dictionary<string, string>> p in omarchy)
                {
                    Dictionary<string, string> palette = OmarchyPalette.Load(p.Value, out string paletteFile);
                    if (palette == null) continue; // only accent hints, no palette: not a theme

                    string dir = p.Key.TrimEnd('/');
                    string folder = dir.Length == 0 ? repo.Name : dir.Substring(dir.LastIndexOf('/') + 1);
                    string theme = OmarchyConverter.ThemeName(folder);
                    string relative = p.Key + paletteFile;
                    string source = $"the Omarchy theme {repo.Owner}/{repo.Name}" + (dir.Length > 0 ? "/" + dir : "");
                    string xaml = OmarchyConverter.Convert(palette, theme, source, out string problem);
                    if (xaml == null)
                    {
                        // A terminal config without a palette is usually just terminal config, not a theme.
                        if (paletteFile.Equals(OmarchyPalette.ColorsFile, StringComparison.OrdinalIgnoreCase))
                            result.Skipped.Add($"{relative}: {problem}");
                        continue;
                    }
                    AddTheme(relative, theme + ".xaml", new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(xaml)).ToArray(),
                        repo, manifest, result, seen, quietIfNotTheme: false);
                }
            }

            repo.Files.Sort(StringComparer.OrdinalIgnoreCase);
        }

        private void AddTheme(string relative, string fileName, byte[] bytes, InstalledRepo repo, Manifest manifest, InstallResult result,
            HashSet<string> seen, bool quietIfNotTheme)
        {
            string theme = Path.GetFileNameWithoutExtension(fileName);
            if (string.Equals(theme, "Cairo", StringComparison.OrdinalIgnoreCase) || string.Equals(theme, "Default", StringComparison.OrdinalIgnoreCase))
            {
                result.Skipped.Add($"{relative}: reserved name");
                return;
            }

            if (!seen.Add(fileName))
            {
                result.Skipped.Add($"{relative}: duplicate name in repo");
                return;
            }

            InstalledRepo owner = manifest.OwnerOf(fileName);
            string dest = Path.Combine(_paths.ThemesFolder, fileName);
            if (owner != null && owner.Key != repo.Key)
            {
                result.Skipped.Add($"{relative}: already installed by {owner.Owner}/{owner.Name}");
                return;
            }

            string problem;
            using (var ms = new MemoryStream(bytes))
                problem = XamlSafety.Check(ms);
            if (problem != null)
            {
                // Non-theme XAML (e.g. a WPF app) is common in repos; only report real-looking themes.
                if (!quietIfNotTheme || problem != "root is not a WPF ResourceDictionary")
                    result.Skipped.Add($"{relative}: {problem}");
                return;
            }

            bool existedBefore = File.Exists(dest);
            if (existedBefore && owner == null)
            {
                // A hand-installed theme with the same name: keep a backup rather than clobbering it.
                string backup = dest + ".bak";
                if (!File.Exists(backup)) File.Copy(dest, backup);
            }

            string tmp = dest + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);

            repo.Files.Add(fileName);
            if (owner == null) result.Added.Add(theme);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
        }
    }
}
