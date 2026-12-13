using CairoDesktop.Common;
using CairoDesktop.VirusTotal.Api;
using CairoDesktop.VirusTotal.Views;
using ManagedShell.Common.Logging;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace CairoDesktop.VirusTotal.Services
{
    /// <summary>
    /// Runs the user-facing VirusTotal workflows: hash a file, look it up, optionally upload, and show the result.
    /// All public methods must be called on the UI thread.
    /// </summary>
    public sealed class VirusTotalScanService : IDisposable
    {
        // Community API keys are limited to 4 requests per minute, so poll gently.
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(20);
        private const int MaxPolls = 15;

        private const string UploadWarning = "Uploaded files are shared with VirusTotal's security community and partners. Do not upload files that contain personal or confidential information.";

        private readonly VirusTotalSettings _settings;
        private readonly VirusTotalClient _client = new VirusTotalClient();

        public VirusTotalScanService(VirusTotalSettings settings)
        {
            _settings = settings;
        }

        public void PromptForFile()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a file to check with VirusTotal",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog() == true)
            {
                ScanFile(dialog.FileName);
            }
        }

        public void PromptForHash()
        {
            var control = new HashInputControl();
            CairoMessage.ShowControl("Enter an MD5, SHA-1 or SHA-256 hash to look up.", "Look up hash on VirusTotal", CairoMessageImage.Default, control, "Look up", null, result =>
            {
                if (result != true)
                {
                    return;
                }

                if (!VirusTotalClient.IsValidHash(control.Hash))
                {
                    CairoMessage.Show("That doesn't look like an MD5, SHA-1 or SHA-256 hash.", "VirusTotal", CairoMessageImage.Warning);
                    return;
                }

                LookUpHash(control.Hash);
            });
        }

        public void ShowSettings(Action onSaved = null)
        {
            var control = new SettingsControl(_settings);
            CairoMessage.ShowControl("Cairo checks files against VirusTotal using your own API key.", "VirusTotal settings", CairoMessageImage.Default, control, "Save", null, result =>
            {
                if (result != true)
                {
                    return;
                }

                if (control.EnteredApiKey != null)
                {
                    _settings.SetApiKey(control.EnteredApiKey);
                }
                else if (control.ForgetKey)
                {
                    _settings.SetApiKey(null);
                }

                _settings.UploadPolicy = control.SelectedUploadPolicy;

                if (_settings.HasApiKey)
                {
                    onSaved?.Invoke();
                }
            });
        }

        public void ScanFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                CairoMessage.Show("Only files can be checked with VirusTotal.", "VirusTotal", CairoMessageImage.Warning);
                return;
            }

            if (!EnsureApiKey(() => ScanFile(path)))
            {
                return;
            }

            var window = new ResultWindow(Path.GetFileName(path));
            window.Show();
            _ = RunFileScanAsync(path, window);
        }

        public void LookUpHash(string hash)
        {
            if (!EnsureApiKey(() => LookUpHash(hash)))
            {
                return;
            }

            hash = hash.Trim().ToLowerInvariant();
            var window = new ResultWindow("Hash lookup");
            window.SetHash(hash);
            window.Show();
            _ = RunHashLookupAsync(hash, window);
        }

        private bool EnsureApiKey(Action retry)
        {
            if (_settings.HasApiKey)
            {
                return true;
            }

            ShowSettings(retry);
            return false;
        }

        private async Task RunHashLookupAsync(string hash, ResultWindow window)
        {
            CancellationToken token = window.CancellationToken;
            try
            {
                window.SetStatus("Looking up hash...");
                VirusTotalReport report = await _client.GetFileReportAsync(_settings.GetApiKey(), hash, token);

                if (report == null)
                {
                    window.ShowNotFound(hash, false, "Scan the file itself to upload it for analysis.");
                    return;
                }

                window.ShowReport(report);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                window.ShowError(DescribeError(ex));
            }
            catch (OperationCanceledException)
            {
                // Window was closed
            }
        }

        private async Task RunFileScanAsync(string path, ResultWindow window)
        {
            CancellationToken token = window.CancellationToken;
            try
            {
                window.SetStatus("Calculating SHA-256...");
                string sha256 = await Task.Run(() => VirusTotalClient.ComputeSha256Async(path, token), token);
                window.SetHash(sha256);

                window.SetStatus("Looking up file...");
                VirusTotalReport report = await _client.GetFileReportAsync(_settings.GetApiKey(), sha256, token);

                if (report != null)
                {
                    window.ShowReport(report);
                    return;
                }

                bool canUpload = _settings.UploadPolicy == UploadPolicy.Ask;
                window.ShowNotFound(sha256, canUpload, canUpload
                    ? "You can upload it for analysis. " + UploadWarning
                    : "Uploading is turned off in VirusTotal settings, so only the file's hash was sent.");

                if (canUpload)
                {
                    window.UploadRequested += async (_, __) => await RunUploadAsync(path, sha256, window);
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                window.ShowError(DescribeError(ex));
            }
            catch (OperationCanceledException)
            {
                // Window was closed
            }
        }

        private async Task RunUploadAsync(string path, string sha256, ResultWindow window)
        {
            CancellationToken token = window.CancellationToken;
            try
            {
                window.SetStatus("Uploading file...");
                string analysisId = await _client.UploadFileAsync(_settings.GetApiKey(), path, token);
                window.SetLink(VirusTotalClient.GetGuiUrl(sha256));

                for (int poll = 0; poll < MaxPolls; poll++)
                {
                    window.SetStatus("Waiting for analysis to finish. This can take a few minutes...");
                    await Task.Delay(PollInterval, token);

                    VirusTotalReport analysis = await _client.GetAnalysisAsync(_settings.GetApiKey(), analysisId, sha256, token);
                    if (analysis == null)
                    {
                        continue;
                    }

                    // Prefer the full file report (it includes names and threat labels); fall back to the analysis.
                    VirusTotalReport report = null;
                    try
                    {
                        report = await _client.GetFileReportAsync(_settings.GetApiKey(), sha256, token);
                    }
                    catch (VirusTotalException ex)
                    {
                        ShellLogger.Warning($"VirusTotal: Unable to fetch file report after analysis: {ex.Message}");
                    }

                    window.ShowReport(report != null && report.TotalEngines > 0 ? report : analysis);
                    return;
                }

                window.ShowError("VirusTotal is still analyzing this file. Use \"View on VirusTotal\" to check the result later.");
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                window.ShowError(DescribeError(ex));
            }
            catch (OperationCanceledException)
            {
                // Window was closed
            }
        }

        private static string DescribeError(Exception ex)
        {
            ShellLogger.Warning($"VirusTotal: {ex.GetType().Name}: {ex.Message}");

            switch (ex)
            {
                case VirusTotalException vt when vt.IsAuthenticationError:
                    return "VirusTotal rejected the API key. Check it in VirusTotal settings.";
                case VirusTotalException vt when vt.IsQuotaError:
                    return "Your VirusTotal API quota is used up. Community keys allow 4 requests per minute and 500 per day. Try again shortly.";
                case VirusTotalException vt:
                    return vt.Message;
                case System.Net.Http.HttpRequestException _:
                    return "Couldn't reach VirusTotal. Check your internet connection.";
                case TaskCanceledException _:
                    return "The request to VirusTotal timed out.";
                case IOException _:
                case UnauthorizedAccessException _:
                    return "Couldn't read the file: " + ex.Message;
                default:
                    return ex.Message;
            }
        }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}
