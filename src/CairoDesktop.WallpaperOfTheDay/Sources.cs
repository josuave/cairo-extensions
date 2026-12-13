using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CairoDesktop.WallpaperOfTheDay
{
    public enum WallpaperSource { Bing, Wikimedia, NasaApod }

    /// <summary>One day's picture from one source. Saved in settings.json as the current wallpaper.</summary>
    public sealed class WallpaperInfo
    {
        public string Id { get; set; }              // stable per image: "bing-OHR.Foo_EN-US123", "wikimedia-2026-12-12"
        public WallpaperSource Source { get; set; }
        public DateTime Date { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Credit { get; set; }
        public string ImageUrl { get; set; }
        public string InfoUrl { get; set; }
        public string LocalPath { get; set; }

        public static string SourceName(WallpaperSource s) => s switch
        {
            WallpaperSource.Wikimedia => "Wikimedia Commons",
            WallpaperSource.NasaApod => "NASA APOD",
            _ => "Bing",
        };
    }

    /// <summary>
    /// Free, keyless picture-of-the-day feeds: Bing's homepage image, Wikimedia Commons' Picture of the Day,
    /// and NASA's Astronomy Picture of the Day (with the public DEMO_KEY unless the user adds a key).
    /// </summary>
    public sealed class WallpaperClient : IDisposable
    {
        public const string NasaDemoKey = "DEMO_KEY";

        /// <summary>How far back each source can go from the menu (Bing's archive only serves the last 8 days).</summary>
        public static int MaxDaysBack(WallpaperSource s) => s == WallpaperSource.Bing ? 7 : 30;

        private readonly HttpClient _http;

        public WallpaperClient(HttpMessageHandler handler = null)
        {
#if NETFRAMEWORK
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            _http = handler != null ? new HttpClient(handler) : new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(60);
            // Wikimedia asks clients to identify themselves; Bing has served empty bodies to unknown agents before.
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CairoWallpaperOfTheDay/1.0");
        }

        public Task<WallpaperInfo> GetAsync(WallpaperSource source, int daysBack, WallpaperOptions options, CancellationToken ct = default)
        {
            switch (source)
            {
                case WallpaperSource.Wikimedia: return GetWikimediaAsync(daysBack, ct);
                case WallpaperSource.NasaApod: return GetApodAsync(daysBack, options?.NasaApiKey, ct);
                default: return GetBingAsync(daysBack, options?.BingMarket, options?.BingUhd ?? true, ct);
            }
        }

        // ---------- Bing ----------

        public async Task<WallpaperInfo> GetBingAsync(int daysBack, string market, bool uhd, CancellationToken ct = default)
        {
            string mkt = string.IsNullOrWhiteSpace(market) ? SafeMarket() : market.Trim();
            string url = "https://www.bing.com/HPImageArchive.aspx?format=js&n=1&idx=" + Clamp(daysBack, 0, 7) + "&mkt=" + Uri.EscapeDataString(mkt);
            return ParseBing(await GetStringAsync(url, "Bing", ct), uhd);
        }

        public static WallpaperInfo ParseBing(string json, bool uhd)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("Bing returned an empty response");
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                if (!doc.RootElement.TryGetProperty("images", out JsonElement images) || images.ValueKind != JsonValueKind.Array || images.GetArrayLength() == 0)
                    throw new InvalidDataException("Bing returned no image");
                JsonElement img = images[0];
                string urlBase = Str(img, "urlbase");
                string path = !string.IsNullOrEmpty(urlBase) ? urlBase + (uhd ? "_UHD.jpg" : "_1920x1080.jpg") : Str(img, "url");
                if (string.IsNullOrEmpty(path)) throw new InvalidDataException("Bing returned no image URL");

                // "copyright": "Snowy owl in flight, Quebec, Canada (© Jim Cumming/Getty Images)"
                string copyright = Str(img, "copyright") ?? "";
                string description = copyright, credit = null;
                Match m = Regex.Match(copyright, @"^(.*?)\s*\((©[^)]*)\)\s*$");
                if (m.Success) { description = m.Groups[1].Value; credit = m.Groups[2].Value; }

                string title = Str(img, "title");
                if (string.IsNullOrWhiteSpace(title) || title == "Info") title = description;

                DateTime date = ParseDate(Str(img, "startdate"), "yyyyMMdd") ?? DateTime.Today;
                string id = Regex.Match(urlBase ?? path, @"id=([^&]+)").Groups[1].Value;
                if (string.IsNullOrEmpty(id)) id = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

                string link = Str(img, "copyrightlink");
                return new WallpaperInfo
                {
                    Id = "bing-" + id + (uhd ? "-uhd" : ""),
                    Source = WallpaperSource.Bing,
                    Date = date,
                    Title = title,
                    Description = description == title ? null : description,
                    Credit = credit,
                    ImageUrl = path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : "https://www.bing.com" + path,
                    InfoUrl = string.IsNullOrEmpty(link) || link.Contains("javascript:") ? "https://www.bing.com/" : link,
                };
            }
        }

        // ---------- Wikimedia Commons Picture of the Day ----------

        public async Task<WallpaperInfo> GetWikimediaAsync(int daysBack, CancellationToken ct = default)
        {
            // The feed's day starts at 00:00 UTC.
            DateTime date = DateTime.UtcNow.Date.AddDays(-Clamp(daysBack, 0, 30));
            string url = "https://en.wikipedia.org/api/rest_v1/feed/featured/" + date.ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture);
            return ParseWikimedia(await GetStringAsync(url, "Wikimedia", ct), date);
        }

        public static WallpaperInfo ParseWikimedia(string json, DateTime date)
        {
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                if (!doc.RootElement.TryGetProperty("image", out JsonElement img) || img.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("No Wikimedia picture for " + date.ToString("d", CultureInfo.CurrentCulture));

                string original = null, thumb = null;
                int width = 0;
                if (img.TryGetProperty("image", out JsonElement full))
                {
                    original = Str(full, "source");
                    if (full.TryGetProperty("width", out JsonElement w) && w.TryGetInt32(out int wv)) width = wv;
                }
                if (img.TryGetProperty("thumbnail", out JsonElement t)) thumb = Str(t, "source");

                string fileTitle = Str(img, "title") ?? "";                   // "File:Some picture.jpg"
                string name = fileTitle.StartsWith("File:", StringComparison.Ordinal) ? fileTitle.Substring(5) : fileTitle;
                string title = Path.GetFileNameWithoutExtension(name).Replace('_', ' ');

                string artist = Text(img, "artist");
                string license = img.TryGetProperty("license", out JsonElement lic) ? Str(lic, "type") : null;
                string credit = artist;
                if (!string.IsNullOrEmpty(license)) credit = string.IsNullOrEmpty(credit) ? license : credit + " · " + license;

                return new WallpaperInfo
                {
                    Id = "wikimedia-" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Source = WallpaperSource.Wikimedia,
                    Date = date,
                    Title = string.IsNullOrWhiteSpace(title) ? "Picture of the Day" : title,
                    Description = Text(img, "description"),
                    Credit = credit,
                    ImageUrl = PickWikimediaUrl(original, thumb, width) ?? throw new InvalidDataException("Wikimedia returned no image URL"),
                    InfoUrl = Str(img, "file_page") ?? "https://commons.wikimedia.org/wiki/Commons:Picture_of_the_day",
                };
            }
        }

        /// <summary>
        /// Originals can be 50+ MB or not JPEG/PNG (TIFF, SVG). Use a standard thumbnail width (1920 or 3840, which the
        /// image servers keep cached) when the original is bigger or not a plain photo format.
        /// </summary>
        public static string PickWikimediaUrl(string original, string thumb, int width)
        {
            bool plain = original != null && Regex.IsMatch(original, @"\.(jpe?g|png)$", RegexOptions.IgnoreCase);
            if (thumb == null || !Regex.IsMatch(thumb, @"[/-]\d+px-")) return plain ? original : thumb;
            if (plain && width > 0 && width <= 3840) return original;
            int target = width >= 3840 || width == 0 ? 3840 : 1920;
            return Regex.Replace(thumb, @"([/-])\d+px-", "${1}" + target + "px-");
        }

        // ---------- NASA Astronomy Picture of the Day ----------

        public async Task<WallpaperInfo> GetApodAsync(int daysBack, string apiKey, CancellationToken ct = default)
        {
            string key = string.IsNullOrWhiteSpace(apiKey) ? NasaDemoKey : apiKey.Trim();
            string url = "https://api.nasa.gov/planetary/apod?thumbs=true&api_key=" + Uri.EscapeDataString(key);
            if (daysBack > 0)
            {
                // APOD days follow US Eastern time; UTC-5 is close enough for "N days ago".
                DateTime date = DateTime.UtcNow.AddHours(-5).Date.AddDays(-Clamp(daysBack, 0, 30));
                url += "&date=" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            return ParseApod(await GetStringAsync(url, "NASA", ct));
        }

        public static WallpaperInfo ParseApod(string json)
        {
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                JsonElement r = doc.RootElement;
                DateTime date = ParseDate(Str(r, "date"), "yyyy-MM-dd") ?? DateTime.Today;
                string media = Str(r, "media_type");
                string image = media == "image" ? Str(r, "hdurl") ?? Str(r, "url") : Str(r, "thumbnail_url");
                if (string.IsNullOrEmpty(image)) throw new InvalidDataException("Today's NASA picture is a video with no still image");
                string copyright = Str(r, "copyright");
                return new WallpaperInfo
                {
                    Id = "apod-" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Source = WallpaperSource.NasaApod,
                    Date = date,
                    Title = Str(r, "title") ?? "Astronomy Picture of the Day",
                    Description = Str(r, "explanation"),
                    Credit = string.IsNullOrWhiteSpace(copyright) ? "NASA (public domain)" : "© " + Regex.Replace(copyright.Trim(), @"\s+", " "),
                    ImageUrl = image,
                    InfoUrl = "https://apod.nasa.gov/apod/ap" + date.ToString("yyMMdd", CultureInfo.InvariantCulture) + ".html",
                };
            }
        }

        // ---------- download ----------

        /// <summary>Downloads the image to <paramref name="path"/> (via a temp file, so a half-written file never becomes the wallpaper).</summary>
        public async Task DownloadAsync(string url, string path, CancellationToken ct = default)
        {
            using (HttpResponseMessage r = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                if (!r.IsSuccessStatusCode) throw new HttpRequestException("Image download failed: " + (int)r.StatusCode + " " + r.ReasonPhrase);
                string type = r.Content.Headers.ContentType?.MediaType;
                if (type != null && !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Expected an image but got " + type);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".part";
                using (Stream src = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    await src.CopyToAsync(dst, 81920, ct).ConfigureAwait(false);
                if (new FileInfo(tmp).Length < 1024) { File.Delete(tmp); throw new InvalidDataException("Downloaded image is empty"); }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
        }

        private async Task<string> GetStringAsync(string url, string who, CancellationToken ct)
        {
            using (HttpResponseMessage r = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                string body = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!r.IsSuccessStatusCode)
                {
                    string reason = null;
                    try
                    {
                        using (var d = JsonDocument.Parse(body))
                        {
                            JsonElement e = d.RootElement;
                            reason = Str(e, "msg") ?? Str(e, "detail") ?? Str(e, "title") ??
                                     (e.TryGetProperty("error", out JsonElement err) ? (err.ValueKind == JsonValueKind.Object ? Str(err, "message") : err.ToString()) : null);
                        }
                    }
                    catch { }
                    throw new HttpRequestException(who + ": " + (reason ?? ((int)r.StatusCode + " " + r.ReasonPhrase)));
                }
                return body;
            }
        }

        // ---------- helpers ----------

        /// <summary>File name for an image id, keeping the URL's extension.</summary>
        public static string FileNameFor(WallpaperInfo info)
        {
            string ext = ".jpg";
            try
            {
                string p = new Uri(info.ImageUrl).AbsolutePath;
                Match m = Regex.Match(p, @"\.(jpe?g|png|gif|bmp|webp)$", RegexOptions.IgnoreCase);
                if (m.Success) ext = m.Value.ToLowerInvariant();
            }
            catch { }
            string safe = Regex.Replace(info.Id ?? "wallpaper", @"[^A-Za-z0-9._-]", "_");
            if (safe.Length > 80) safe = safe.Substring(0, 80);
            return safe + ext;
        }

        private static string SafeMarket()
        {
            try
            {
                string n = CultureInfo.CurrentCulture.Name;
                return string.IsNullOrEmpty(n) || !n.Contains("-") ? "en-US" : n;
            }
            catch { return "en-US"; }
        }

        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        private static string Str(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        /// <summary>Wikimedia's { "text": ..., "html": ... } fields, whitespace collapsed.</summary>
        private static string Text(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out JsonElement v)) return null;
            string s = v.ValueKind == JsonValueKind.String ? v.GetString() : Str(v, "text");
            return string.IsNullOrWhiteSpace(s) ? null : Regex.Replace(s.Trim(), @"\s+", " ");
        }

        private static DateTime? ParseDate(string s, string format) =>
            s != null && DateTime.TryParseExact(s, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null;

        public void Dispose() => _http.Dispose();
    }

    public sealed class WallpaperOptions
    {
        public string BingMarket { get; set; }
        public bool BingUhd { get; set; } = true;
        public string NasaApiKey { get; set; }
    }
}
