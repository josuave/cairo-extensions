using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using CairoDesktop.ManagerCommon;

namespace CairoDesktop.Mcp
{
    internal enum ToolMode { Off, Ask, Allow }

    /// <summary>%LOCALAPPDATA%\Cairo Desktop\Mcp\settings.json. The server is off until the user turns it on.</summary>
    internal sealed class McpSettings
    {
        public const int DefaultPort = 47811;

        public bool Enabled { get; set; }
        public int Port { get; set; } = DefaultPort;

        /// <summary>Per-tool mode: Off, Ask or Allow. Tools not listed use <see cref="DefaultMode"/>.</summary>
        public Dictionary<string, ToolMode> ToolModes { get; set; } = new Dictionary<string, ToolMode>();

        /// <summary>Pre-0.2 setting; read once and moved into <see cref="ToolModes"/>.</summary>
        public List<string> DisabledTools { get; set; }

        /// <summary>Protected settings the user unlocked for set_setting, one by one.</summary>
        public List<string> AllowedSensitiveSettings { get; set; } = new List<string>();

        /// <summary>Pre-0.2 switch that unlocked every protected setting; read once and moved into <see cref="AllowedSensitiveSettings"/>.</summary>
        public bool? AllowAllSettings { get; set; }

        /// <summary>How long an Ask popup waits before it counts as Deny.</summary>
        public int ConfirmTimeoutSeconds { get; set; } = 60;

        /// <summary>Settings that can run programs, point Cairo at other files, or hide the way back to this window.</summary>
        public static readonly string[] SensitiveSettings =
        {
            "FileManager", "DesktopDirectory", "CairoBackgroundImagePath", "CairoBackgroundVideoPath",
            "EnableMenuBar", "EnableWinKey", "ForceSoftwareRendering", "LogSeverity", "Language",
        };

        public static bool IsSensitive(string name) =>
            Array.Exists(SensitiveSettings, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

        public bool IsSettingAllowed(string name) =>
            !IsSensitive(name) || AllowedSensitiveSettings.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

        public void SetSettingAllowed(string name, bool allowed)
        {
            AllowedSensitiveSettings.RemoveAll(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (allowed) AllowedSensitiveSettings.Add(name);
        }

        /// <summary>Plain name of a protected setting, for the settings window.</summary>
        public static string SensitiveLabel(string name)
        {
            switch (name)
            {
                case "FileManager": return "File manager";
                case "DesktopDirectory": return "Desktop folder";
                case "CairoBackgroundImagePath": return "Background image";
                case "CairoBackgroundVideoPath": return "Background video";
                case "EnableMenuBar": return "Show menu bar";
                case "EnableWinKey": return "Windows key opens Cairo menu";
                case "ForceSoftwareRendering": return "Software rendering";
                case "LogSeverity": return "Log level";
                case "Language": return "Language";
                default: return name;
            }
        }

        /// <summary>Why each protected setting is protected, for the settings window.</summary>
        public static string SensitiveReason(string name)
        {
            switch (name)
            {
                case "FileManager": return "the program Cairo runs to open folders";
                case "DesktopDirectory": return "which folder the desktop shows";
                case "CairoBackgroundImagePath":
                case "CairoBackgroundVideoPath": return "a file path Cairo loads";
                case "EnableMenuBar": return "turning it off hides this window's menu entry";
                case "EnableWinKey": return "changes what the Windows key does";
                case "ForceSoftwareRendering": return "needs a restart; can make Cairo slow";
                case "LogSeverity": return "controls what Cairo logs";
                case "Language": return "changes Cairo's language";
                default: return "";
            }
        }

        public void SetCommandBlocked(string identifier, bool blocked)
        {
            BlockedCommands.RemoveAll(c => string.Equals(c, identifier, StringComparison.OrdinalIgnoreCase));
            if (blocked) BlockedCommands.Add(identifier);
        }

        /// <summary>Cairo command identifiers invoke_command refuses. Defaults to commands that end the session,
        /// exit the shell or delete files.</summary>
        public List<string> BlockedCommands { get; set; } = new List<string>(DefaultBlockedCommands);

        public static readonly string[] DefaultBlockedCommands =
        {
            "ExitCairo", "Restart", "ShutDown", "LogOff", "Sleep", "Hibernate", "Lock", "DeleteFile",
        };

        /// <summary>Tools that only read default to Allow; tools that change things default to Ask.</summary>
        public static ToolMode DefaultMode(McpTool tool) => tool.ReadOnly ? ToolMode.Allow : ToolMode.Ask;

        public ToolMode GetMode(McpTool tool) => ToolModes.TryGetValue(tool.Name, out var m) ? m : DefaultMode(tool);

        public void SetMode(McpTool tool, ToolMode mode)
        {
            if (mode == DefaultMode(tool)) ToolModes.Remove(tool.Name);
            else ToolModes[tool.Name] = mode;
        }

        public bool IsCommandBlocked(string identifier) =>
            BlockedCommands.Exists(c => string.Equals(c, identifier, StringComparison.OrdinalIgnoreCase));

        // ---- persistence ----

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cairo Desktop", "Mcp");
        private static string SettingsPath => Path.Combine(Folder, "settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        };

        public static McpSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var s = JsonSerializer.Deserialize<McpSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new McpSettings();
                    if (s.Port < 1024 || s.Port > 65535) s.Port = DefaultPort;
                    s.ToolModes ??= new Dictionary<string, ToolMode>();
                    if (s.DisabledTools != null)
                    {
                        foreach (var name in s.DisabledTools) s.ToolModes[name] = ToolMode.Off;
                        s.DisabledTools = null;
                    }
                    if (s.ConfirmTimeoutSeconds < 5) s.ConfirmTimeoutSeconds = 60;
                    s.BlockedCommands ??= new List<string>(DefaultBlockedCommands);
                    s.AllowedSensitiveSettings ??= new List<string>();
                    if (s.AllowAllSettings == true) s.AllowedSensitiveSettings = new List<string>(SensitiveSettings);
                    s.AllowAllSettings = null;
                    return s;
                }
            }
            catch { /* fall back to defaults */ }
            return new McpSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOptions));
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
