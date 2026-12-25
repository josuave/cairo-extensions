using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace CairoDesktop.Weather
{
    public enum WeatherState { NoLocation, Loading, Ok, Error }

    /// <summary>Fetches the forecast on a timer and tells every menu bar when it changes. UI-thread only.</summary>
    public sealed class WeatherService : IDisposable
    {
        private readonly OpenMeteoClient _client = new OpenMeteoClient();
        private readonly DispatcherTimer _timer;
        private CancellationTokenSource _cts;
        private int _failures;

        public WeatherSettings Settings { get; }
        public Forecast Forecast { get; private set; }
        public WeatherState State { get; private set; }
        public string Error { get; private set; }

        public event EventHandler Changed;
        /// <summary>Asks every menu bar to play one cycle transition now (after picking a transition style).</summary>
        public event EventHandler TransitionPreview;

        public void PreviewTransition() => TransitionPreview?.Invoke(this, EventArgs.Empty);

        public WeatherService(WeatherSettings settings)
        {
            Settings = settings;
            State = settings.HasLocation ? WeatherState.Loading : WeatherState.NoLocation;
            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Tick += async (s, e) => await RefreshAsync();
        }

        public OpenMeteoClient Client => _client;

        public void Start()
        {
            if (Settings.HasLocation) _ = RefreshAsync();
        }

        /// <summary>Saves settings and refetches (location or units changed).</summary>
        public void ApplySettings()
        {
            try { Settings.Save(); } catch { /* still use them for this session */ }
            Forecast = null;
            if (!Settings.HasLocation)
            {
                _timer.Stop();
                SetState(WeatherState.NoLocation, null);
                return;
            }
            _ = RefreshAsync();
        }

        /// <summary>Just notify (display-only setting changed).</summary>
        public void ApplyDisplaySettings()
        {
            try { Settings.Save(); } catch { }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public async Task RefreshAsync()
        {
            if (!Settings.HasLocation) return;
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            _timer.Stop();
            if (Forecast == null) SetState(WeatherState.Loading, null);
            try
            {
                double lat = Settings.Latitude.Value, lon = Settings.Longitude.Value;
                Task<int?> air = SafeAirQuality(lat, lon, cts.Token);
                Forecast f = await _client.GetForecastAsync(lat, lon, Settings.UseFahrenheit, cts.Token);
                f.AirQuality = await air;
                if (cts.IsCancellationRequested) return;
                Forecast = f;
                _failures = 0;
                SetState(WeatherState.Ok, null);
            }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                _failures++;
                // Keep showing the last good forecast through short outages; mark it stale after that.
                SetState(Forecast != null && _failures < 3 ? WeatherState.Ok : WeatherState.Error, Friendly(ex));
            }
            finally
            {
                if (!cts.IsCancellationRequested)
                {
                    // Retry sooner after a failure (1, 2, 4... minutes, capped at the normal interval).
                    int minutes = _failures == 0 ? Settings.RefreshMinutes : Math.Min(Settings.RefreshMinutes, 1 << Math.Min(_failures - 1, 4));
                    _timer.Interval = TimeSpan.FromMinutes(minutes);
                    _timer.Start();
                }
            }
        }

        private async Task<int?> SafeAirQuality(double lat, double lon, CancellationToken ct)
        {
            try { return await _client.GetAirQualityAsync(lat, lon, ct); }
            catch { return null; } // optional extra: never fail the forecast over it
        }

        /// <summary>Switches to a saved place and refetches.</summary>
        public void Use(SavedPlace place)
        {
            if (place == null || Settings.IsCurrent(place)) return;
            Settings.Use(place);
            ApplySettings();
        }

        /// <summary>Saves settings and restarts the timer with the new interval.</summary>
        public void ApplyRefreshInterval()
        {
            try { Settings.Save(); } catch { }
            if (Settings.HasLocation && _failures == 0 && _timer.IsEnabled)
            {
                _timer.Stop();
                _timer.Interval = TimeSpan.FromMinutes(Settings.RefreshMinutes);
                _timer.Start();
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private static string Friendly(Exception ex)
        {
            if (ex is TaskCanceledException || ex is OperationCanceledException) return "Timed out reaching Open-Meteo";
            if (ex is System.Net.Http.HttpRequestException && ex.InnerException != null) return "Can't reach Open-Meteo (offline?)";
            return ex.Message;
        }

        private void SetState(WeatherState state, string error)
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
            TransitionPreview = null;
        }
    }
}
