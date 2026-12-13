using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CairoDesktop.VirusTotal.Api
{
    /// <summary>
    /// Minimal client for the VirusTotal API v3: https://docs.virustotal.com/reference/overview
    /// </summary>
    public sealed class VirusTotalClient : IDisposable
    {
        public const string ApiBaseUrl = "https://www.virustotal.com/api/v3/";
        public const string GuiBaseUrl = "https://www.virustotal.com/gui/";

        /// <summary>Files up to this size can be POSTed to /files directly.</summary>
        public const long DirectUploadLimit = 32L * 1024 * 1024;

        /// <summary>Largest file accepted through an upload URL.</summary>
        public const long MaxUploadSize = 650L * 1024 * 1024;

        private static readonly Regex HashPattern = new Regex("^([a-fA-F0-9]{32}|[a-fA-F0-9]{40}|[a-fA-F0-9]{64})$", RegexOptions.Compiled);

        private readonly HttpClient _http;

        public VirusTotalClient()
        {
#if NETFRAMEWORK
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            _http = new HttpClient
            {
                BaseAddress = new Uri(ApiBaseUrl),
                Timeout = TimeSpan.FromMinutes(10) // large uploads
            };
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("CairoDesktop-VirusTotal/1.0");
        }

        public static bool IsValidHash(string hash) => !string.IsNullOrWhiteSpace(hash) && HashPattern.IsMatch(hash.Trim());

        public static string GetGuiUrl(string hash) => GuiBaseUrl + "file/" + hash;

        public static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1024 * 1024, useAsync: true))
            using (var sha = SHA256.Create())
            {
                byte[] buffer = new byte[1024 * 1024];
                int read;
                while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    sha.TransformBlock(buffer, 0, read, null, 0);
                }
                sha.TransformFinalBlock(buffer, 0, 0);

                var sb = new StringBuilder(64);
                foreach (byte b in sha.Hash)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }

        /// <summary>
        /// Looks up a file report by MD5, SHA-1 or SHA-256. Returns null if VirusTotal has never seen the file.
        /// </summary>
        public async Task<VirusTotalReport> GetFileReportAsync(string apiKey, string hash, CancellationToken cancellationToken)
        {
            using (var request = CreateRequest(HttpMethod.Get, "files/" + Uri.EscapeDataString(hash.Trim()), apiKey))
            using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                using (var doc = await ReadJsonAsync(response).ConfigureAwait(false))
                {
                    return VirusTotalReport.FromFileObject(doc.RootElement.GetProperty("data"));
                }
            }
        }

        /// <summary>
        /// Uploads a file for analysis and returns the analysis id.
        /// </summary>
        public async Task<string> UploadFileAsync(string apiKey, string path, CancellationToken cancellationToken)
        {
            var info = new FileInfo(path);
            if (info.Length > MaxUploadSize)
            {
                throw new VirusTotalException($"The file is larger than VirusTotal's {MaxUploadSize / (1024 * 1024)} MB upload limit.");
            }

            string target = "files";
            if (info.Length > DirectUploadLimit)
            {
                target = await GetUploadUrlAsync(apiKey, cancellationToken).ConfigureAwait(false);
            }

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1024 * 1024, useAsync: true))
            using (var content = new MultipartFormDataContent())
            {
                var fileContent = new StreamContent(stream);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                content.Add(fileContent, "file", info.Name);

                using (var request = CreateRequest(HttpMethod.Post, target, apiKey))
                {
                    request.Content = content;
                    using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                    using (var doc = await ReadJsonAsync(response).ConfigureAwait(false))
                    {
                        return doc.RootElement.GetProperty("data").GetProperty("id").GetString();
                    }
                }
            }
        }

        /// <summary>
        /// Gets the status of an analysis. Returns the report once completed, otherwise null.
        /// </summary>
        public async Task<VirusTotalReport> GetAnalysisAsync(string apiKey, string analysisId, string sha256, CancellationToken cancellationToken)
        {
            using (var request = CreateRequest(HttpMethod.Get, "analyses/" + Uri.EscapeDataString(analysisId), apiKey))
            using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            using (var doc = await ReadJsonAsync(response).ConfigureAwait(false))
            {
                JsonElement data = doc.RootElement.GetProperty("data");
                string status = data.TryGetProperty("attributes", out JsonElement attributes) && attributes.TryGetProperty("status", out JsonElement s)
                    ? s.GetString()
                    : null;

                return status == "completed" ? VirusTotalReport.FromAnalysisObject(data, sha256) : null;
            }
        }

        private async Task<string> GetUploadUrlAsync(string apiKey, CancellationToken cancellationToken)
        {
            using (var request = CreateRequest(HttpMethod.Get, "files/upload_url", apiKey))
            using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            using (var doc = await ReadJsonAsync(response).ConfigureAwait(false))
            {
                return doc.RootElement.GetProperty("data").GetString();
            }
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, string relativeOrAbsoluteUrl, string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new VirusTotalException("A VirusTotal API key is required.", HttpStatusCode.Unauthorized, "AuthenticationRequiredError");
            }

            var request = new HttpRequestMessage(method, relativeOrAbsoluteUrl);
            request.Headers.Add("x-apikey", apiKey.Trim());
            return request;
        }

        private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
        {
            string body = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string code = null;
                string message = null;
                try
                {
                    using (var errorDoc = JsonDocument.Parse(body ?? "{}"))
                    {
                        if (errorDoc.RootElement.TryGetProperty("error", out JsonElement error))
                        {
                            code = error.TryGetProperty("code", out JsonElement c) ? c.GetString() : null;
                            message = error.TryGetProperty("message", out JsonElement m) ? m.GetString() : null;
                        }
                    }
                }
                catch (JsonException)
                {
                    // Not a JSON error body
                }

                throw new VirusTotalException(message ?? $"VirusTotal returned {(int)response.StatusCode} {response.ReasonPhrase}.", response.StatusCode, code);
            }

            try
            {
                return JsonDocument.Parse(body ?? "{}");
            }
            catch (JsonException ex)
            {
                throw new VirusTotalException("VirusTotal returned an unexpected response.", response.StatusCode, null, ex);
            }
        }

        public void Dispose()
        {
            _http.Dispose();
        }
    }
}
