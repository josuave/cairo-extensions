using CairoDesktop.Common;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace CairoDesktop.WallpaperOfTheDay
{
    public enum WallpaperState { Off, Loading, Ok, Error }

    /// <summary>Checks the source every hour, downloads a new picture when there is one, and puts it on the desktop. UI-thread only.</summary>
    public sealed class WallpaperService : IDisposable
    {
        private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

        private readonly Settings _cairoSettings;
        private readonly WallpaperClient _client = new WallpaperClient();
        private readonly DispatcherTimer _timer;
        private CancellationTokenSource _cts;
        private int _failures;
        private DateTime _browsedOn;

        public WallpaperSettings Settings { get; }
        public WallpaperState State { get; private set; }
        public string Error { get; private set; }
        /// <summary>0 = today; the menu's Previous/Next day move this.</summary>
        public int DaysBack { get; private set; }
        public WallpaperInfo Current => Settings.Current;

        public event EventHandler Changed;

        public WallpaperService(WallpaperSettings settings, Settings cairoSettings)
        {
            Settings = settings;
            _cairoSettings = cairoSettings;
            State = settings.Enabled ? WallpaperState.Loading : WallpaperState.Off;
            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Tick += async (s, e) => await RefreshAsync();
        }

        public bool CanGoBack => Settings.Enabled && DaysBack < WallpaperClient.MaxDaysBack(Settings.Source);
        public bool CanGoForward => Settings.Enabled && DaysBack > 0;

        public void Start()
        {
            if (Settings.Enabled) _ = RefreshAsync();
        }

        public Task PreviousDayAsync() => CanGoBack ? BrowseAsync(DaysBack + 1) : Task.CompletedTask;
        public Task NextDayAsync() => CanGoForward ? BrowseAsync(DaysBack - 1) : Task.CompletedTask;
        public Task TodayAsync() => BrowseAsync(0);

        private Task BrowseAsync(int daysBack)
        {
            DaysBack = daysBack;
            _browsedOn = DateTime.Today;
            return RefreshAsync();
        }

        /// <summary>Source or picture options changed: save, go back to today, fetch.</summary>
        public Task ApplySettingsAsync()
        {
            Save();
            DaysBack = 0;
            return Settings.Enabled ? RefreshAsync(force: true) : Task.CompletedTask;
        }

        /// <summary>Fit style changed: re-apply the picture we already have.</summary>
        public async Task ApplyStyleAsync()
        {
            Save();
            if (!Settings.Enabled || Current?.LocalPath == null || !File.Exists(Current.LocalPath)) return;
            try { await ApplyAsync(Current.LocalPath); SetState(WallpaperState.Ok, null); }
            catch (Exception ex) { SetState(WallpaperState.Error, Friendly(ex)); }
        }

        public async Task SetEnabledAsync(bool on)
        {
            if (Settings.Enabled == on) return;
            Settings.Enabled = on;
            if (on)
            {
                Save();
                DaysBack = 0;
                await RefreshAsync(force: true);
                return;
            }

            _cts?.Cancel();
            _timer.Stop();
            try
            {
                await DesktopWallpaper.RestoreAsync(_cairoSettings, Settings.Previous, Settings.SetWindowsWallpaper);
                Settings.Previous = null;
            }
            catch (Exception ex) { Error = Friendly(ex); }
            Save();
            SetState(WallpaperState.Off, null);
        }

        public async Task RefreshAsync(bool force = false)
        {
            if (!Settings.Enabled) return;
            // Browsing back stays put for the rest of the day, then follows today's picture again.
            if (DaysBack != 0 && _browsedOn != DateTime.Today) DaysBack = 0;

            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            _timer.Stop();
            SetState(WallpaperState.Loading, null);
            try
            {
                WallpaperInfo info = await _client.GetAsync(Settings.Source, DaysBack, Settings.Options, cts.Token);
                if (cts.IsCancellationRequested) return;

                string path = Path.Combine(Settings.ImagesDir, WallpaperClient.FileNameFor(info));
                if (!File.Exists(path)) await _client.DownloadAsync(info.ImageUrl, path, cts.Token);
                if (cts.IsCancellationRequested) return;
                info.LocalPath = path;

                // Only touch the desktop when the picture changes, so a background the user picks in Cairo
                // settings lasts until tomorrow's picture.
                bool changed = force || Current == null || Current.Id != info.Id;
                Settings.Current = info;
                if (changed) await ApplyAsync(path);
                Save();
                Cleanup(path);
                _failures = 0;
                SetState(WallpaperState.Ok, null);
            }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                _failures++;
                SetState(WallpaperState.Error, Friendly(ex));
            }
            finally
            {
                if (!cts.IsCancellationRequested && Settings.Enabled)
                {
                    // Retry sooner after a failure (2, 4, 8... minutes, capped at the normal interval).
                    _timer.Interval = _failures == 0 ? CheckInterval : TimeSpan.FromMinutes(Math.Min(CheckInterval.TotalMinutes, 1 << Math.Min(_failures, 5)));
                    _timer.Start();
                }
            }
        }

        private async Task ApplyAsync(string path)
        {
            if (Settings.Previous == null)
            {
                Settings.Previous = DesktopWallpaper.Capture(_cairoSettings);
                Save();
            }
            DesktopWallpaper.ApplyCairo(_cairoSettings, path, Settings.Style);
            if (Settings.SetWindowsWallpaper) await DesktopWallpaper.ApplyWindowsAsync(path, Settings.Style);
        }

        /// <summary>Keeps the newest few pictures (the current one always), so the folder doesn't grow forever.</summary>
        private void Cleanup(string keep)
        {
            try
            {
                var old = new DirectoryInfo(Settings.ImagesDir).GetFiles()
                    .Where(f => !PathsEqual(f.FullName, keep))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Skip(Math.Max(0, Settings.KeepDays - 1));
                foreach (FileInfo f in old)
                {
                    try { f.Delete(); } catch { /* in use (e.g. Windows still has it): next time */ }
                }
            }
            catch { }
        }

        private static bool PathsEqual(string a, string b) =>
            a != null && b != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        private void Save()
        {
            try { Settings.Save(); } catch { /* keep going for this session */ }
        }

        private static string Friendly(Exception ex)
        {
            if (ex is TaskCanceledException || ex is OperationCanceledException) return "Timed out downloading the picture";
            if (ex is System.Net.Http.HttpRequestException && ex.InnerException != null) return "Can't reach the picture source (offline?)";
            return ex.Message;
        }

        private void SetState(WallpaperState state, string error)
        {
            State = state;
            Error = error;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            _timer.Stop();
            _cts?.Cancel();
            _client.Dispose();
            Changed = null;
        }
    }
}
