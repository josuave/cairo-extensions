using ManagedShell.Common.Logging;
using System;
using System.IO;
using System.Text;

namespace CairoDesktop.Mcp
{
    /// <summary>
    /// Writes server events to Cairo's log and every tool call to %LOCALAPPDATA%\Cairo Desktop\Mcp\audit.log
    /// (rolled to audit.old.log at 1 MB). Never logs the token.
    /// </summary>
    internal static class McpLog
    {
        private const long MaxAuditBytes = 1 << 20;
        private const int MaxFieldChars = 400;
        private static readonly object Gate = new object();

        public static string AuditPath => Path.Combine(McpSettings.Folder, "audit.log");

        public static void Info(string message)
        {
            try { ShellLogger.Info("MCP: " + message); } catch { }
        }

        public static void Warning(string message)
        {
            try { ShellLogger.Warning("MCP: " + message); } catch { }
        }

        public static void Audit(string tool, string argsJson, bool ok, string result)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{tool}\t{(ok ? "ok" : "error")}\t{Clip(argsJson)}\t{Clip(result)}{Environment.NewLine}";
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(McpSettings.Folder);
                    var info = new FileInfo(AuditPath);
                    if (info.Exists && info.Length > MaxAuditBytes)
                    {
                        string old = Path.Combine(McpSettings.Folder, "audit.old.log");
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(AuditPath, old);
                    }
                    File.AppendAllText(AuditPath, line, Encoding.UTF8);
                }
            }
            catch (Exception ex) { Warning("Couldn't write audit log: " + ex.Message); }
        }

        internal static string Clip(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            return s.Length <= MaxFieldChars ? s : s.Substring(0, MaxFieldChars) + "...";
        }
    }
}
