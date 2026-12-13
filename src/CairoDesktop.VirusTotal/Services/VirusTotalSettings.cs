using ManagedShell.Common.Logging;
using System;
using System.IO;
using System.Text.Json;

namespace CairoDesktop.VirusTotal.Services
{
    public enum UploadPolicy
    {
        /// <summary>Ask before uploading a file VirusTotal has never seen.</summary>
        Ask,

        /// <summary>Never upload; only look up hashes.</summary>
        Never
    }

    /// <summary>
    /// Extension settings, stored in %LocalAppData%\Cairo Desktop\VirusTotal\settings.json.
    /// The API key is encrypted with DPAPI for the current user.
    /// </summary>
    public sealed class VirusTotalSettings
    {
        internal sealed class SettingsFile
        {
            public string ProtectedApiKey { get; set; }

            public UploadPolicy UploadPolicy { get; set; } = UploadPolicy.Ask;
        }

        public static readonly string SettingsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "VirusTotal");

        private static readonly string SettingsPath = Path.Combine(SettingsFolder, "settings.json");

        private readonly object _lock = new object();
        private SettingsFile _file;

        public event EventHandler Changed;

        public VirusTotalSettings()
        {
            _file = Load();
        }

        public bool HasApiKey => !string.IsNullOrEmpty(_file.ProtectedApiKey);

        public UploadPolicy UploadPolicy
        {
            get => _file.UploadPolicy;
            set
            {
                if (_file.UploadPolicy == value) return;
                _file.UploadPolicy = value;
                Save();
            }
        }

        public string GetApiKey()
        {
            try
            {
                return DataProtection.Unprotect(_file.ProtectedApiKey);
            }
            catch (Exception ex)
            {
                ShellLogger.Warning($"VirusTotal: Unable to decrypt the stored API key: {ex.Message}");
                return null;
            }
        }

        public void SetApiKey(string apiKey)
        {
            apiKey = apiKey?.Trim();
            _file.ProtectedApiKey = string.IsNullOrEmpty(apiKey) ? null : DataProtection.Protect(apiKey);
            Save();
        }

        private static SettingsFile Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    return JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(SettingsPath)) ?? new SettingsFile();
                }
            }
            catch (Exception ex)
            {
                ShellLogger.Warning($"VirusTotal: Unable to read settings: {ex.Message}");
            }

            return new SettingsFile();
        }

        private void Save()
        {
            lock (_lock)
            {
                try
                {
                    Directory.CreateDirectory(SettingsFolder);
                    File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_file, new JsonSerializerOptions { WriteIndented = true }));
                }
                catch (Exception ex)
                {
                    ShellLogger.Error($"VirusTotal: Unable to save settings: {ex.Message}");
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
