using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace CairoDesktop.ManagerCommon
{
    internal sealed class GitHubException : Exception
    {
        public GitHubException(string message) : base(message) { }
    }

    internal sealed class ReleaseInfo
    {
        public string Tag { get; set; }
        public string Name { get; set; }
        public System.Collections.Generic.List<ReleaseAsset> Assets { get; } = new System.Collections.Generic.List<ReleaseAsset>();
    }

    internal sealed class ReleaseAsset
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public long Size { get; set; }
    }

    /// <summary>Minimal GitHub REST client: default branch, head commit, zipball.</summary>
    internal sealed class GitHubClient : IDisposable
    {
        private readonly HttpClient _http;

        public GitHubClient(string token, HttpMessageHandler handler = null)
        {
#if NETFRAMEWORK
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            _http = handler != null ? new HttpClient(handler) : new HttpClient();
            _http.BaseAddress = new Uri("https://api.github.com/");
            _http.Timeout = TimeSpan.FromMinutes(2);
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("CairoThemeManager/0.1");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            if (!string.IsNullOrWhiteSpace(token))
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        }

        public async Task<string> GetDefaultBranchAsync(string owner, string repo)
        {
            using (var doc = JsonDocument.Parse(await GetStringAsync($"repos/{owner}/{repo}")))
                return doc.RootElement.GetProperty("default_branch").GetString();
        }

        public async Task<string> GetHeadCommitAsync(string owner, string repo, string branch)
        {
            using (var doc = JsonDocument.Parse(await GetStringAsync($"repos/{owner}/{repo}/commits/{Uri.EscapeDataString(branch)}")))
                return doc.RootElement.GetProperty("sha").GetString();
        }

        /// <summary>Downloads the repo at a commit as a zip into a temp file; caller deletes it.</summary>
        public async Task<string> DownloadZipAsync(string owner, string repo, string commit)
        {
            using (var resp = await _http.GetAsync($"repos/{owner}/{repo}/zipball/{commit}", HttpCompletionOption.ResponseHeadersRead))
            {
                await EnsureOk(resp, owner, repo);
                string tmp = Path.Combine(Path.GetTempPath(), $"cairo-theme-{Guid.NewGuid():N}.zip");
                using (var fs = File.Create(tmp))
                    await resp.Content.CopyToAsync(fs);
                return tmp;
            }
        }

        /// <summary>The latest published release, or null if the repo has none.</summary>
        public async Task<ReleaseInfo> GetLatestReleaseAsync(string owner, string repo)
        {
            using (var resp = await _http.GetAsync($"repos/{owner}/{repo}/releases/latest"))
            {
                if ((int)resp.StatusCode == 404)
                {
                    // 404 means either no repo access or no releases; tell them apart.
                    await GetDefaultBranchAsync(owner, repo);
                    return null;
                }
                await EnsureOk(resp, owner, repo);
                using (var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()))
                {
                    JsonElement root = doc.RootElement;
                    var release = new ReleaseInfo
                    {
                        Tag = root.GetProperty("tag_name").GetString(),
                        Name = root.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null,
                    };
                    foreach (JsonElement a in root.GetProperty("assets").EnumerateArray())
                    {
                        release.Assets.Add(new ReleaseAsset
                        {
                            Id = a.GetProperty("id").GetInt64(),
                            Name = a.GetProperty("name").GetString(),
                            Size = a.TryGetProperty("size", out JsonElement sz) ? sz.GetInt64() : 0,
                        });
                    }
                    return release;
                }
            }
        }

        /// <summary>Downloads a release asset into a temp file (works for private repos with a token); caller deletes it.</summary>
        public async Task<string> DownloadAssetAsync(string owner, string repo, ReleaseAsset asset)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"repos/{owner}/{repo}/releases/assets/{asset.Id}");
            req.Headers.Accept.Clear();
            req.Headers.Accept.ParseAdd("application/octet-stream");
            using (req)
            using (var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead))
            {
                await EnsureOk(resp, owner, repo);
                string tmp = Path.Combine(Path.GetTempPath(), $"cairo-ext-{Guid.NewGuid():N}{Path.GetExtension(asset.Name)}");
                using (var fs = File.Create(tmp))
                    await resp.Content.CopyToAsync(fs);
                return tmp;
            }
        }

        private async Task<string> GetStringAsync(string path)
        {
            using (var resp = await _http.GetAsync(path))
            {
                await EnsureOk(resp, null, null);
                return await resp.Content.ReadAsStringAsync();
            }
        }

        private static async Task EnsureOk(HttpResponseMessage resp, string owner, string repo)
        {
            if (resp.IsSuccessStatusCode) return;
            string body = await resp.Content.ReadAsStringAsync();
            switch ((int)resp.StatusCode)
            {
                case 404:
                    throw new GitHubException("Repo or branch not found. If it's private, set a GitHub token.");
                case 401:
                    throw new GitHubException("GitHub token was rejected (401).");
                case 403 when body.Contains("rate limit"):
                    throw new GitHubException("GitHub rate limit hit. Set a token or try later.");
                default:
                    throw new GitHubException($"GitHub returned {(int)resp.StatusCode}: {Truncate(body, 200)}");
            }
        }

        private static string Truncate(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, n) + "...";

        public void Dispose() => _http.Dispose();
    }
}
