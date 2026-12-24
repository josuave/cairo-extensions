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
