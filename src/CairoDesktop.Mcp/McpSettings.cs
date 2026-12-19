using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using CairoDesktop.ManagerCommon;

namespace CairoDesktop.Mcp
{
    /// <summary>%LOCALAPPDATA%\Cairo Desktop\Mcp\settings.json. The server is off until the user turns it on.</summary>
    internal sealed class McpSettings
    {
        public const int DefaultPort = 47811;

        public bool Enabled { get; set; }
        public int Port { get; set; } = DefaultPort;

        /// <summary>Tools the user switched off. Everything else is on.</summary>
        public List<string> DisabledTools { get; set; } = new List<string>();

        /// <summary>Cairo command identifiers invoke_command refuses. Defaults to commands that end the session,
        /// exit the shell or delete files.</summary>
        public List<string> BlockedCommands { get; set; } = new List<string>(DefaultBlockedCommands);

        public static readonly string[] DefaultBlockedCommands =
        {
            "ExitCairo", "Restart", "ShutDown", "LogOff", "Sleep", "Hibernate", "Lock", "DeleteFile",
        };

        public bool IsToolEnabled(string name) => !DisabledTools.Contains(name);

        public bool IsCommandBlocked(string identifier) =>
            BlockedCommands.Exists(c => string.Equals(c, identifier, StringComparison.OrdinalIgnoreCase));

        // ---- persistence ----

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "Mcp");
        private static string SettingsPath => Path.Combine(Folder, "settings.json");

        public static McpSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var s = JsonSerializer.Deserialize<McpSettings>(File.ReadAllText(SettingsPath)) ?? new McpSettings();
                    if (s.Port < 1024 || s.Port > 65535) s.Port = DefaultPort;
                    s.DisabledTools ??= new List<string>();
                    s.BlockedCommands ??= new List<string>(DefaultBlockedCommands);
                    return s;
                }
            }
            catch { /* fall back to defaults */ }
            return new McpSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }

        /// <summary>The bearer token clients must send. Created on first use, stored with DPAPI.</summary>
        public static string LoadOrCreateToken()
        {
            var store = new TokenStore(Path.Combine(Folder, "token.bin"));
            string token = store.Load();
            if (string.IsNullOrEmpty(token)) token = NewToken(store);
            return token;
        }

        public static string NewToken() => NewToken(new TokenStore(Path.Combine(Folder, "token.bin")));

        private static string NewToken(TokenStore store)
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            string token = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            store.Save(token);
            return token;
        }
    }
}
