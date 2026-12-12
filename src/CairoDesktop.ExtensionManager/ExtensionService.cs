using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CairoDesktop.ExtensionManager
{
    /// <summary>An installable build of one extension: a release asset or a local .zip/.dll.</summary>
    internal sealed class ExtensionPackage
    {
        public string Name { get; set; }
        public string Tfm { get; set; }
        public string Version { get; set; }
        public string Owner { get; set; }
        public string Repo { get; set; }
        public ReleaseAsset Asset { get; set; }   // GitHub
        public string FilePath { get; set; }      // local file

        public string Label => string.IsNullOrEmpty(Tfm) ? Name : $"{Name} ({Tfm})";
        public override string ToString() => Name;
    }

    internal enum ExtensionState { Running, RestartToLoad, RestartToRemove, BuiltIn }

    /// <summary>One row in the manager: a managed extension, or a DLL someone put in the folder by hand.</summary>
    internal sealed class ExtensionInfo
    {
        public string Name { get; set; }
        public string Source { get; set; }
        public string Version { get; set; }
        public ExtensionState State { get; set; }
        public InstalledExtension Managed { get; set; }   // null for hand-added / built-in
        public string HandFile { get; set; }              // hand-added DLL path
        public string UpdateVersion { get; set; }         // set by update check
        public bool Removable => State != ExtensionState.BuiltIn && State != ExtensionState.RestartToRemove;
    }

    /// <summary>
    /// Installs Cairo extensions from GitHub releases (assets named Name-&lt;tfm&gt;.zip or .dll) or local files.
    /// Cairo locks every loaded extension DLL, so changes take effect after a restart: a locked file is renamed
    /// to "*.dll.replaced-&lt;n&gt;" (which Cairo's "*.dll" scan ignores) and the new file written in its place;
    /// leftovers are deleted on the next start.
    /// </summary>
    internal sealed class ExtensionService
    {
        private const string ReplacedMarker = ".replaced-";
        private static readonly Regex AssetPattern = new Regex(
            @"^(?<name>.+?)(-(?<tfm>net\d[\w.]*?(-windows[\d.]*)?))?\.(?<ext>zip|dll)$", RegexOptions.IgnoreCase);

        private readonly ExtensionPaths _paths;
        private readonly TokenStore _tokens;
        private readonly Func<string, GitHubClient> _github;
        private readonly HashSet<string> _pendingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _pendingRemovals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, InstalledExtension> _removed = new Dictionary<string, InstalledExtension>(StringComparer.OrdinalIgnoreCase);

        public ExtensionService(ExtensionPaths paths, Func<string, GitHubClient> github = null)
        {
            _paths = paths;
            _tokens = TokenStore.Shared(paths.CairoDataFolder);
            _github = github ?? (token => new GitHubClient(token));
        }

        public ExtensionPaths Paths => _paths;
        public bool HasToken => _tokens.HasToken;
        public void SetToken(string token) => _tokens.Save(token);
        public bool RestartPending => _pendingKeys.Count > 0 || _pendingRemovals.Count > 0;

        // ---------- discovery ----------

        public static bool LooksLikeFile(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return false;
            string path = input.Trim().Trim('"');
            return (Path.IsPathRooted(path) || path.Contains("\\")) && Regex.IsMatch(path, @"\.(zip|dll)$", RegexOptions.IgnoreCase);
        }

        /// <summary>Packages that fit this Cairo, from a GitHub repo's latest release or a local .zip/.dll.</summary>
        public async Task<List<ExtensionPackage>> FindPackagesAsync(string input)
        {
            input = (input ?? "").Trim().Trim('"');
            if (LooksLikeFile(input))
            {
                if (!File.Exists(input)) throw new FileNotFoundException("File not found: " + input);
                Match m = AssetPattern.Match(Path.GetFileName(input));
                if (!m.Success) throw new InvalidOperationException("Expected a .zip or .dll.");
                if (m.Groups["tfm"].Success && RuntimeTarget.Score(m.Groups["tfm"].Value) == null)
                    throw new InvalidOperationException($"{Path.GetFileName(input)} is built for {m.Groups["tfm"].Value}, but Cairo runs on {RuntimeTarget.Description}.");
                return new List<ExtensionPackage>
                {
                    new ExtensionPackage
                    {
                        Name = m.Groups["name"].Value,
                        Tfm = m.Groups["tfm"].Success ? m.Groups["tfm"].Value : null,
                        Version = File.GetLastWriteTime(input).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                        FilePath = Path.GetFullPath(input),
                    }
                };
            }

            if (!RepoRef.TryParse(input, out RepoRef repo))
                throw new ArgumentException("Enter a GitHub repo (owner/repo or its URL), or the path to a .zip or .dll.");

            using (GitHubClient gh = _github(_tokens.Load()))
            {
                ReleaseInfo release = await gh.GetLatestReleaseAsync(repo.Owner, repo.Name)
                    ?? throw new InvalidOperationException($"{repo.Owner}/{repo.Name} has no published release to install from.");
                return PackagesFromRelease(release, repo.Owner, repo.Name);
            }
        }

        internal static List<ExtensionPackage> PackagesFromRelease(ReleaseInfo release, string owner, string repo)
        {
            var all = release.Assets
                .Select(a => (asset: a, m: AssetPattern.Match(a.Name)))
                .Where(x => x.m.Success)
                .Select(x => new ExtensionPackage
                {
                    Name = x.m.Groups["name"].Value,
                    Tfm = x.m.Groups["tfm"].Success ? x.m.Groups["tfm"].Value : null,
                    Version = release.Tag,
                    Owner = owner,
                    Repo = repo,
                    Asset = x.asset,
                })
                .ToList();

            if (all.Count == 0)
                throw new InvalidOperationException($"Release {release.Tag} has no .zip or .dll assets.");

            var best = all.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                          .Select(g => RuntimeTarget.Best(g, p => p.Tfm))
                          .Where(p => p != null)
                          .OrderBy(p => p.Name)
                          .ToList();

            if (best.Count == 0)
                throw new InvalidOperationException($"Release {release.Tag} has no build for {RuntimeTarget.Description} (found: "
                    + string.Join(", ", all.Select(p => p.Tfm ?? "?").Distinct()) + ").");
            return best;
        }

        /// <summary>Everything in the Extensions folders, managed or not, with its state.</summary>
        public List<ExtensionInfo> List()
        {
            ExtensionManifest manifest = Manifest();
            var rows = new List<ExtensionInfo>();

            foreach (InstalledExtension e in manifest.Extensions)
            {
                rows.Add(new ExtensionInfo
                {
                    Name = e.Name,
                    Source = e.SourceLabel,
                    Version = e.Version,
                    Managed = e,
                    State = _pendingRemovals.Contains(e.Key) ? ExtensionState.RestartToRemove
                          : _pendingKeys.Contains(e.Key) ? ExtensionState.RestartToLoad
                          : ExtensionState.Running,
                });
            }

            foreach (string dll in DllsIn(_paths.ExtensionsFolder))
            {
                string file = Path.GetFileName(dll);
                if (manifest.OwnerOf(file) != null) continue;
                rows.Add(new ExtensionInfo
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Source = "Added by hand",
                    Version = File.GetLastWriteTime(dll).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    HandFile = dll,
                    State = _pendingKeys.Contains("hand#" + file) ? ExtensionState.RestartToLoad : ExtensionState.Running,
                });
            }

            foreach (string dll in DllsIn(_paths.BuiltInExtensionsFolder))
            {
                rows.Add(new ExtensionInfo
                {
                    Name = Path.GetFileNameWithoutExtension(dll),
                    Source = "Built in",
                    Version = "",
                    State = ExtensionState.BuiltIn,
                });
            }

            // Removed extensions are gone from the folder and manifest; show them until restart.
            foreach (InstalledExtension e in _removed.Values.Where(r => manifest.FindByName(r.Name) == null))
                rows.Add(new ExtensionInfo { Name = e.Name, Source = e.SourceLabel, Version = e.Version, State = ExtensionState.RestartToRemove });
            foreach (string key in _pendingRemovals.Where(k => k.StartsWith("hand#")))
                rows.Add(new ExtensionInfo { Name = Path.GetFileNameWithoutExtension(key.Substring(5)), Source = "Added by hand", Version = "", State = ExtensionState.RestartToRemove });

            return rows.OrderBy(r => r.State == ExtensionState.BuiltIn).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---------- install / update / remove ----------

        public async Task<string> InstallAsync(ExtensionPackage package)
        {
            string download = null;
            string staging = Path.Combine(Path.GetTempPath(), "cairo-ext-" + Guid.NewGuid().ToString("N"));
            try
            {
                string source = package.FilePath;
                if (source == null)
                {
                    using (GitHubClient gh = _github(_tokens.Load()))
                        source = download = await gh.DownloadAssetAsync(package.Owner, package.Repo, package.Asset);
                }

                Directory.CreateDirectory(staging);
                if (source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    ExtractFlat(source, staging);
                else
                    File.Copy(source, Path.Combine(staging, package.Name + ".dll"));

                List<string> files = Directory.GetFiles(staging).Select(Path.GetFileName).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                if (!files.Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"{package.Label} contains no .dll.");

                ExtensionManifest manifest = Manifest();
                InstalledExtension previous = manifest.FindByName(package.Name);

                foreach (string f in files)
                {
                    InstalledExtension owner = manifest.OwnerOf(f);
                    if (owner != null && owner != previous)
                        throw new InvalidOperationException($"{f} already belongs to {owner.Name}.");
                    if (f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(_paths.BuiltInExtensionsFolder, f)))
                        throw new InvalidOperationException($"{f} is already built into Cairo.");
                }

                Directory.CreateDirectory(_paths.ExtensionsFolder);
                foreach (string f in files)
                    ReplaceFile(Path.Combine(staging, f), Path.Combine(_paths.ExtensionsFolder, f));

                if (previous != null)
                {
                    foreach (string old in previous.Files.Where(o => !files.Contains(o, StringComparer.OrdinalIgnoreCase)))
                        RetireFile(Path.Combine(_paths.ExtensionsFolder, old));
                    manifest.Extensions.Remove(previous);
                }

                var installed = new InstalledExtension
                {
                    Name = package.Name,
                    SourceKind = package.FilePath != null ? "file" : "github",
                    Owner = package.Owner,
                    Repo = package.Repo,
                    FilePath = package.FilePath,
                    Version = package.Version,
                    AssetName = package.Asset?.Name ?? Path.GetFileName(package.FilePath),
                    InstalledAt = DateTime.UtcNow.ToString("o"),
                    Files = files,
                };
                manifest.Extensions.Add(installed);
                manifest.Save(_paths.ManifestFile);

                _pendingRemovals.Remove(installed.Key);
                _removed.Remove(installed.Key);
                _pendingKeys.Add(installed.Key);
                return previous == null
                    ? $"Installed {package.Name} {package.Version}."
                    : $"Updated {package.Name} {previous.Version} → {package.Version}.";
            }
            finally
            {
                TryDeleteFile(download);
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            }
        }

        /// <summary>Newer release tag for each GitHub-installed extension, keyed by extension name.</summary>
        public async Task<Dictionary<string, ExtensionPackage>> CheckUpdatesAsync()
        {
            var updates = new Dictionary<string, ExtensionPackage>(StringComparer.OrdinalIgnoreCase);
            var byRepo = Manifest().Extensions.Where(e => e.SourceKind == "github")
                                              .GroupBy(e => (e.Owner + "/" + e.Repo).ToLowerInvariant());
            foreach (var group in byRepo)
            {
                InstalledExtension first = group.First();
                List<ExtensionPackage> packages;
                using (GitHubClient gh = _github(_tokens.Load()))
                {
                    ReleaseInfo release = await gh.GetLatestReleaseAsync(first.Owner, first.Repo);
                    if (release == null) continue;
                    packages = PackagesFromRelease(release, first.Owner, first.Repo);
                }
                foreach (InstalledExtension e in group)
                {
                    ExtensionPackage p = packages.FirstOrDefault(x => string.Equals(x.Name, e.Name, StringComparison.OrdinalIgnoreCase));
                    if (p != null && p.Version != e.Version) updates[e.Name] = p;
                }
            }
            return updates;
        }

        /// <summary>Re-installs a file-installed extension from its original path.</summary>
        public Task<string> ReinstallFromFileAsync(InstalledExtension e)
        {
            if (e.FilePath == null || !File.Exists(e.FilePath))
                throw new FileNotFoundException("The original file is gone: " + e.FilePath);
            return InstallAsync(FindPackagesAsync(e.FilePath).GetAwaiter().GetResult().First());
        }

        public string Remove(ExtensionInfo info)
        {
            if (info.Managed != null)
            {
                ExtensionManifest manifest = Manifest();
                InstalledExtension e = manifest.FindByName(info.Managed.Name);
                if (e == null) return $"{info.Name} is not installed.";
                foreach (string f in e.Files) RetireFile(Path.Combine(_paths.ExtensionsFolder, f));
                manifest.Extensions.Remove(e);
                manifest.Save(_paths.ManifestFile);
                _pendingKeys.Remove(e.Key);
                _pendingRemovals.Add(e.Key);
                _removed[e.Key] = e;
            }
            else if (info.HandFile != null)
            {
                RetireFile(info.HandFile);
                _pendingRemovals.Add("hand#" + Path.GetFileName(info.HandFile));
            }
            else
            {
                return $"{info.Name} is built into Cairo and can't be removed here.";
            }
            return $"Removed {info.Name}. Restart Cairo to unload it.";
        }

        /// <summary>Called at startup: deletes files replaced or removed before the restart.</summary>
        public void CleanUpReplacedFiles()
        {
            if (!Directory.Exists(_paths.ExtensionsFolder)) return;
            foreach (string f in Directory.GetFiles(_paths.ExtensionsFolder, "*" + ReplacedMarker + "*"))
                TryDeleteFile(f);
        }

        // ---------- helpers ----------

        private ExtensionManifest Manifest() => ExtensionManifest.Load(_paths.ManifestFile);

        private static IEnumerable<string> DllsIn(string folder) =>
            Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.dll").Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                : Enumerable.Empty<string>();

        private static void ExtractFlat(string zip, string dest)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string name = Path.GetFileName(entry.FullName);
                    if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                    string target = Path.Combine(dest, name);
                    if (File.Exists(target)) throw new InvalidOperationException($"The zip has two files named {name}.");
                    entry.ExtractToFile(target);
                }
            }
        }

        /// <summary>Writes a file, moving a locked (loaded) original out of the way first.</summary>
        private static void ReplaceFile(string source, string dest)
        {
            RetireFile(dest);
            File.Copy(source, dest);
        }

        /// <summary>Deletes a file, or if Cairo has it loaded, renames it so it isn't loaded next start.</summary>
        private static void RetireFile(string path)
        {
            if (!File.Exists(path)) return;
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Windows allows renaming a loaded DLL in place, just not deleting it.
                File.Move(path, path + ReplacedMarker + DateTime.UtcNow.Ticks);
            }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (path != null && File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
