using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace CairoDesktop.SystemStats
{
    /// <summary>Samples the counters on a timer and tells every menu bar. Reads happen off the UI thread; everything else is on it.</summary>
    public sealed class StatsService : IDisposable
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

        private readonly ICounterSource _source;
        private readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Interval };
        private RawCounters _previous;
        private bool _reading;
        private bool _disposed;

        public StatsSettings Settings { get; }
        public StatsHistory History { get; } = new StatsHistory();

        /// <summary>A new sample arrived.</summary>
        public event EventHandler Sampled;
        /// <summary>The user changed what is shown.</summary>
        public event EventHandler SettingsChanged;

        public StatsService(ICounterSource source, StatsSettings settings)
        {
            _source = source;
            Settings = settings;
            _timer.Tick += async (s, e) => await SampleAsync();
        }

        public void Start()
        {
            _timer.Start();
            _ = SampleAsync(); // the baseline, so the first numbers show after one interval
        }

        public void SetShown(Stat stat, bool shown)
        {
            Change(s => s.TrySetShown(stat, shown));
        }

        public void Change(Action<StatsSettings> change)
        {
            change(Settings);
            try { Settings.Save(); } catch { /* still applies for this session */ }
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        private async Task SampleAsync()
        {
            if (_reading) return;
            _reading = true;
            try
            {
                RawCounters now = await Task.Run(() => _source.Read());
                if (_disposed) return;
                RawCounters before = _previous;
                _previous = now;
                if (before == null) return;
                History.Add(Sample.Between(before, now));
                Sampled?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                // Runs from a timer inside the shell: a failed read must not take Cairo down. The next tick tries again.
                System.Diagnostics.Debug.WriteLine("System Stats: " + ex);
            }
            finally { _reading = false; }
        }

        public void Dispose()
        {
            _disposed = true;
            _timer.Stop();
        }
    }
}
