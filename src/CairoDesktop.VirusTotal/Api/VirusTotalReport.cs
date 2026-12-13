using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace CairoDesktop.VirusTotal.Api
{
    /// <summary>
    /// A single antivirus engine verdict from a VirusTotal analysis.
    /// </summary>
    public sealed class EngineResult
    {
        public string Engine { get; set; }

        public string Category { get; set; }

        public string Result { get; set; }
    }

    /// <summary>
    /// Summary of a VirusTotal file report (GET /files/{id}) or a completed analysis (GET /analyses/{id}).
    /// </summary>
    public sealed class VirusTotalReport
    {
        public string Sha256 { get; set; }

        public string Name { get; set; }

        public int Malicious { get; set; }

        public int Suspicious { get; set; }

        public int Undetected { get; set; }

        public int Harmless { get; set; }

        public int Timeout { get; set; }

        public int Unsupported { get; set; }

        public int Failure { get; set; }

        public DateTime? AnalysisDate { get; set; }

        public string ThreatLabel { get; set; }

        public int Reputation { get; set; }

        public List<EngineResult> Detections { get; set; } = new List<EngineResult>();

        /// <summary>
        /// Engines that produced a usable verdict (excludes timeouts, failures and unsupported types).
        /// </summary>
        public int TotalEngines => Malicious + Suspicious + Undetected + Harmless;

        public bool IsMalicious => Malicious > 0;

        public bool IsSuspicious => Malicious == 0 && Suspicious > 0;

        public string GuiUrl => VirusTotalClient.GetGuiUrl(Sha256);

        /// <summary>
        /// Parses the "data" object of a file report.
        /// </summary>
        public static VirusTotalReport FromFileObject(JsonElement data)
        {
            var report = new VirusTotalReport
            {
                Sha256 = GetString(data, "id")
            };

            if (!data.TryGetProperty("attributes", out JsonElement attributes))
            {
                return report;
            }

            report.Sha256 = GetString(attributes, "sha256") ?? report.Sha256;
            report.Name = GetString(attributes, "meaningful_name");
            report.Reputation = GetInt(attributes, "reputation");

            if (attributes.TryGetProperty("last_analysis_date", out JsonElement date) && date.ValueKind == JsonValueKind.Number)
            {
                report.AnalysisDate = DateTimeOffset.FromUnixTimeSeconds(date.GetInt64()).LocalDateTime;
            }

            if (attributes.TryGetProperty("popular_threat_classification", out JsonElement threat))
            {
                report.ThreatLabel = GetString(threat, "suggested_threat_label");
            }

            if (attributes.TryGetProperty("last_analysis_stats", out JsonElement stats))
            {
                report.ReadStats(stats);
            }

            if (attributes.TryGetProperty("last_analysis_results", out JsonElement results))
            {
                report.ReadResults(results);
            }

            return report;
        }

        /// <summary>
        /// Parses the "data" object of an analysis (returned after an upload).
        /// </summary>
        public static VirusTotalReport FromAnalysisObject(JsonElement data, string sha256)
        {
            var report = new VirusTotalReport { Sha256 = sha256 };

            if (!data.TryGetProperty("attributes", out JsonElement attributes))
            {
                return report;
            }

            if (attributes.TryGetProperty("date", out JsonElement date) && date.ValueKind == JsonValueKind.Number)
            {
                report.AnalysisDate = DateTimeOffset.FromUnixTimeSeconds(date.GetInt64()).LocalDateTime;
            }

            if (attributes.TryGetProperty("stats", out JsonElement stats))
            {
                report.ReadStats(stats);
            }

            if (attributes.TryGetProperty("results", out JsonElement results))
            {
                report.ReadResults(results);
            }

            return report;
        }

        private void ReadStats(JsonElement stats)
        {
            Malicious = GetInt(stats, "malicious");
            Suspicious = GetInt(stats, "suspicious");
            Undetected = GetInt(stats, "undetected");
            Harmless = GetInt(stats, "harmless");
            Timeout = GetInt(stats, "timeout") + GetInt(stats, "confirmed-timeout");
            Unsupported = GetInt(stats, "type-unsupported");
            Failure = GetInt(stats, "failure");
        }

        private void ReadResults(JsonElement results)
        {
            if (results.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            Detections = results.EnumerateObject()
                .Select(engine => new EngineResult
                {
                    Engine = GetString(engine.Value, "engine_name") ?? engine.Name,
                    Category = GetString(engine.Value, "category"),
                    Result = GetString(engine.Value, "result") ?? GetString(engine.Value, "category")
                })
                .Where(r => r.Category == "malicious" || r.Category == "suspicious")
                .OrderBy(r => r.Category == "malicious" ? 0 : 1)
                .ThenBy(r => r.Engine, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string GetString(JsonElement element, string name)
        {
            return element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        private static int GetInt(JsonElement element, string name)
        {
            return element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt32(out int result)
                ? result
                : 0;
        }
    }
}
