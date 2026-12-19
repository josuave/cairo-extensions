using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CairoDesktop.ManagerCommon
{
    /// <summary>
    /// Settings for the background update checks, shared by the managers:
    /// %LOCALAPPDATA%\Cairo Desktop\GitHub\update-checks.json. Missing or unreadable file = defaults.
    /// </summary>
    internal sealed class UpdateCheckSettings
    {
        public bool Enabled { get; set; } = true;
        public double IntervalHours { get; set; } = 12;
        public double FirstCheckDelaySeconds { get; set; } = 120;

        public static string PathFor(string cairoDataFolder) => Path.Combine(cairoDataFolder, "GitHub", "update-checks.json");

        public static UpdateCheckSettings Load(string cairoDataFolder)
        {
            try
            {
                string path = PathFor(cairoDataFolder);
                if (File.Exists(path))
                    return JsonSerializer.Deserialize<UpdateCheckSettings>(File.ReadAllText(path)) ?? new UpdateCheckSettings();
            }
            catch { /* fall back to defaults */ }
            return new UpdateCheckSettings();
        }
    }

    /// <summary>
    /// Runs a manager's update check shortly after Cairo starts and then every few hours, and keeps the latest
    /// result: what has an update, keyed by name. Only checks; installing stays a click in the manager.
    /// <see cref="Changed"/> is raised on the UI thread.
    /// </summary>
    internal sealed class BackgroundUpdateChecker<T> : IDisposable
    {
        private readonly Func<Task<Dictionary<string, T>>> _check;
        private readonly UpdateCheckSettings _settings;
        private readonly Dispatcher _dispatcher;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private Dictionary<string, T> _pending = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);

        public BackgroundUpdateChecker(Func<Task<Dictionary<string, T>>> check, UpdateCheckSettings settings)
        {
            _check = check;
            _settings = settings;
            _dispatcher = Dispatcher.CurrentDispatcher;
        }

        public event Action Changed;

        /// <summary>Latest known updates, keyed by repo or extension name.</summary>
        public IReadOnlyDictionary<string, T> Pending => _pending;

        /// <summary>A copy of <see cref="Pending"/> the caller may change.</summary>
        public Dictionary<string, T> Snapshot() => new Dictionary<string, T>(_pending, StringComparer.OrdinalIgnoreCase);

        public void Start()
        {
            if (_settings.Enabled) _ = LoopAsync(_stop.Token);
        }

        private async Task LoopAsync(CancellationToken stop)
        {
            TimeSpan delay = TimeSpan.FromSeconds(Math.Max(0, _settings.FirstCheckDelaySeconds));
            while (true)
            {
                try { await Task.Delay(delay, stop); }
                catch (OperationCanceledException) { return; }

                try { Set(await _check()); }
                catch { /* offline or rate limited: try again next time */ }

                delay = TimeSpan.FromHours(Math.Max(0.25, _settings.IntervalHours));
            }
        }

        /// <summary>Replaces the known updates, e.g. after the manager checked by hand.</summary>
        public void Set(IDictionary<string, T> pending) =>
            OnUi(() => { _pending = new Dictionary<string, T>(pending, StringComparer.OrdinalIgnoreCase); return true; });

        /// <summary>Forgets one update, e.g. after it was installed.</summary>
        public void Remove(string key)
        {
            if (key == null) return;
            OnUi(() =>
            {
                if (!_pending.ContainsKey(key)) return false;
                var copy = new Dictionary<string, T>(_pending, StringComparer.OrdinalIgnoreCase);
                copy.Remove(key);
                _pending = copy;
                return true;
            });
        }

        private void OnUi(Func<bool> change)
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke((Action)(() => OnUi(change)));
                return;
            }
            if (change()) Changed?.Invoke();
        }

        public void Dispose() => _stop.Cancel();

        /// <summary>"Themes..." or "Themes... (2 updates)".</summary>
        public string MenuHeader(string baseHeader) =>
            _pending.Count == 0 ? baseHeader : $"{baseHeader} ({_pending.Count} update{(_pending.Count == 1 ? "" : "s")})";
    }

    internal static class CairoMenuHeaders
    {
        /// <summary>
        /// Cairo copies an extension's Header into a WPF MenuItem the first time the Cairo menu opens and never reads it
        /// again, so change the copies directly: every MenuItem titled <paramref name="from"/> in Cairo's windows.
        /// </summary>
        public static void Retitle(string from, string to)
        {
            if (from == to || System.Windows.Application.Current == null) return;
            foreach (Window window in System.Windows.Application.Current.Windows)
                Retitle(window, from, to);
        }

        private static void Retitle(DependencyObject node, string from, string to)
        {
            if (node is MenuItem item && item.Header is string header && header == from)
                item.Header = to;
            foreach (object child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject d) Retitle(d, from, to);
        }
    }
}
