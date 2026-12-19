using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace CairoDesktop.Mcp
{
    /// <summary>Owns the MCP server's lifetime and adds "MCP Server..." to the Cairo menu.</summary>
    public sealed class McpShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private readonly ICommandService _commands;
        private readonly IThemeService _themes;
        private readonly Settings _settings;
        private McpMenuItem _menuItem;

        internal McpSettings Config { get; private set; }
        internal McpHttpServer Server { get; private set; }
        internal List<McpTool> Tools { get; private set; }
        internal string Token { get; private set; }
        internal string LastError { get; private set; }
        internal readonly List<string> Activity = new List<string>();
        internal event Action StateChanged;

        public McpShellExtension(ICairoApplication app, ICommandService commands, IThemeService themes, Settings settings)
        {
            _app = app;
            _commands = commands;
            _themes = themes;
            _settings = settings;
        }

        public void Start()
        {
            Config = McpSettings.Load();
            Token = McpSettings.LoadOrCreateToken();
            Tools = CairoTools.Create(_app, _commands, _themes, _settings, () => Config, OnUiThread);

            string version = typeof(McpShellExtension).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.1.0";
            var protocol = new McpProtocol(() => Tools, name => Config.IsToolEnabled(name), version);
            protocol.ToolCalled += (name, ok) => AddActivity($"{name} {(ok ? "ok" : "failed")}");
            Server = new McpHttpServer(protocol, () => Token);
            Server.Log += AddActivity;

            if (Config.Enabled) StartServer();

            _menuItem = new McpMenuItem(() => new McpWindow(this));
            _app.CairoMenu.Add(_menuItem);
        }

        public void Stop()
        {
            Server?.Dispose();
            if (_menuItem == null) return;
            _app.CairoMenu.Remove(_menuItem);
            _menuItem.Close();
            _menuItem = null;
        }

        internal void SetEnabled(bool enabled)
        {
            Config.Enabled = enabled;
            Config.Save();
            if (enabled) StartServer();
            else { Server.Stop(); LastError = null; }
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
            AddActivity("New token created; old one no longer works");
        }

        private void StartServer()
        {
            try
            {
                Server.Start(Config.Port);
                LastError = null;
                AddActivity("Listening on " + Server.Url);
            }
            catch (Exception ex)
            {
                LastError = $"Couldn't listen on port {Config.Port}: {ex.Message}";
                AddActivity(LastError);
            }
        }

        private void AddActivity(string line)
        {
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
