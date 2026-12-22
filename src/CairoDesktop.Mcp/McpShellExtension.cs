using CairoDesktop.AppGrabber;
using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using CairoDesktop.Infrastructure.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;

namespace CairoDesktop.Mcp
{
    /// <summary>Owns the MCP server's lifetime and adds "MCP Server..." to the Cairo menu.</summary>
    public sealed class McpShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private readonly ICommandService _commands;
        private readonly IThemeService _themes;
        private readonly Settings _settings;
        private readonly IAppGrabber _appGrabber;
        private readonly ShellManagerService _shellManager;
        private readonly SemaphoreSlim _confirmGate = new SemaphoreSlim(1, 1);
        private McpMenuItem _menuItem;

        internal McpSettings Config { get; private set; }
        internal McpHttpServer Server { get; private set; }
        internal List<McpTool> Tools { get; private set; }
        internal string Token { get; private set; }
        internal string LastError { get; private set; }
        internal readonly List<string> Activity = new List<string>();
        internal event Action StateChanged;

        /// <summary>Every command registered in Cairo, for the blocked-commands checklist.</summary>
        internal IReadOnlyCollection<ICairoCommandInfo> CommandInfos => _commands.Commands;

        public McpShellExtension(ICairoApplication app, ICommandService commands, IThemeService themes, Settings settings,
            IAppGrabber appGrabber, ShellManagerService shellManager)
        {
            _app = app;
            _commands = commands;
            _themes = themes;
            _settings = settings;
            _appGrabber = appGrabber;
            _shellManager = shellManager;
        }

        internal static string Version
        {
            get
            {
                string v = typeof(McpShellExtension).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
                int plus = v.IndexOf('+'); // drop the build's commit hash
                return plus > 0 ? v.Substring(0, plus) : v;
            }
        }

        public void Start()
        {
            Config = McpSettings.Load();
            Token = McpSettings.LoadOrCreateToken();
            Tools = CairoTools.Create(new CairoToolContext
            {
                App = _app,
                Commands = _commands,
                Themes = _themes,
                Settings = _settings,
                AppGrabber = _appGrabber,
                Tasks = () => _shellManager?.ShellManager?.Tasks,
                Config = () => Config,
                OnUiThread = OnUiThread,
            });

            var protocol = new McpProtocol(() => Tools, IsToolEnabled, Version, Approve);
            protocol.ToolCalled += (name, args, ok, result) =>
            {
                McpLog.Audit(name, args, ok, result);
                AddActivity($"{name} {(ok ? "ok" : "failed: " + McpLog.Clip(result))}", log: false);
            };
            Server = new McpHttpServer(protocol, () => Token);
            Server.Log += msg => AddActivity(msg);

            if (Config.Enabled) StartServer();

            _menuItem = new McpMenuItem(() => new McpWindow(this));
            _app.CairoMenu.Add(_menuItem);
        }

        public void Stop()
        {
            if (Server?.IsRunning == true) McpLog.Info("Server stopped (Cairo exiting)");
            Server?.Dispose();
            if (_menuItem == null) return;
            _app.CairoMenu.Remove(_menuItem);
            _menuItem.Close();
            _menuItem = null;
        }

        private bool IsToolEnabled(string name)
        {
            var tool = Tools.FirstOrDefault(t => t.Name == name);
            return tool != null && Config.GetMode(tool) != ToolMode.Off;
        }

        /// <summary>Tools set to Ask show a popup, one at a time. Runs on an HTTP worker thread and blocks it.</summary>
        private bool Approve(McpTool tool, JsonElement args)
        {
            if (Config.GetMode(tool) == ToolMode.Allow) return true;
            if (Config.GetMode(tool) == ToolMode.Off) return false;

            string argsText;
            try { argsText = JsonSerializer.Serialize(args, McpProtocol.JsonOptions); }
            catch { argsText = args.GetRawText(); }

            _confirmGate.Wait();
            try
            {
                return (bool)OnUiThread(() =>
                {
                    string summary = null;
                    try { summary = tool.Describe?.Invoke(args); } catch { }
                    var dialog = new ConfirmWindow(tool, summary, argsText, Config.ConfirmTimeoutSeconds);
                    dialog.ShowDialog();
                    if (dialog.Approved && dialog.AlwaysAllow)
                    {
                        Config.SetMode(tool, ToolMode.Allow);
                        SaveConfig();
                    }
                    AddActivity($"{tool.Name}: user {(dialog.Approved ? "allowed" : "denied")}");
                    return dialog.Approved;
                });
            }
            finally { _confirmGate.Release(); }
        }

        internal void SetEnabled(bool enabled)
        {
            Config.Enabled = enabled;
            Config.Save();
            if (enabled) StartServer();
            else
            {
                Server.Stop();
                LastError = null;
                AddActivity("Server turned off");
            }
            StateChanged?.Invoke();
        }

        internal void SetPort(int port)
        {
            if (port == Config.Port) return;
            Config.Port = port;
            Config.Save();
            if (Config.Enabled) StartServer();
            StateChanged?.Invoke();
        }

        internal void SaveConfig()
        {
            Config.Save();
            StateChanged?.Invoke();
        }

        internal void RegenerateToken()
        {
            Token = McpSettings.NewToken();
            AddActivity("New token created; the old one no longer works");
        }

        private void StartServer()
        {
            try
            {
                Server.Start(Config.Port);
                LastError = null;
                AddActivity($"Server listening on {Server.Url} (version {Version})");
            }
            catch (Exception ex)
            {
                LastError = $"Couldn't listen on port {Config.Port}: {ex.Message.TrimEnd('.')}. " +
                            "Another program may be using it; pick another port in the MCP Server window.";
                McpLog.Warning(LastError);
                AddActivity(LastError, log: false);
            }
        }

        private void AddActivity(string line, bool log = true)
        {
            if (log) McpLog.Info(line);
            lock (Activity)
            {
                Activity.Add($"{DateTime.Now:HH:mm:ss}  {line}");
                if (Activity.Count > 100) Activity.RemoveAt(0);
            }
            var d = System.Windows.Application.Current?.Dispatcher;
            if (d == null) StateChanged?.Invoke();
            else d.BeginInvoke(new Action(() => StateChanged?.Invoke()));
        }

        private static object OnUiThread(Func<object> f)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) return f();
            return dispatcher.Invoke(f);
        }
    }

    internal sealed class McpMenuItem : IMenuItem
    {
        private readonly Func<McpWindow> _factory;
        private McpWindow _window;

        public McpMenuItem(Func<McpWindow> factory) => _factory = factory;

        public string Header => "MCP Server...";

        public void MenuItem_Click<TEventArgs>(object sender, TEventArgs e) where TEventArgs : EventArgs
        {
            if (_window == null)
            {
                _window = _factory();
                _window.Closed += (s, a) => _window = null;
                _window.Show();
            }
            _window.Activate();
        }

        public void Close() => _window?.Close();
    }
}
