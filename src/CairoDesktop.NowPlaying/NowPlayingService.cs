using ManagedShell.Common.Logging;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CairoDesktop.NowPlaying
{
    /// <summary>What is playing right now. Immutable, so it can cross threads.</summary>
    internal sealed class Track
    {
        public string Title, Artist, Album, App;
        public ImageSource Art;
        public bool IsPlaying, CanPlayPause, CanNext, CanPrevious;
    }

    /// <summary>
    /// Follows the media session Windows considers current (the one the media keys control). One instance feeds every menu bar.
    /// Media calls go to another process and can block, so they all run on the thread pool; <see cref="Changed"/> is raised on the UI thread.
    /// </summary>
    internal sealed class NowPlayingService : IDisposable
    {
        private const int ArtPixels = 288; // the dropdown's art at 300% scaling
        private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5), MaxRetry = TimeSpan.FromMinutes(5);

        private readonly Dispatcher _dispatcher;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly Timer _retry;
        private readonly MediaEventHandler _onSessionChanged, _onTrackChanged;
        private int _queued;
        private volatile bool _disposed;
        private volatile bool _sessionStale = true;
        private TimeSpan _retryDelay = FirstRetry;

        // Touched only while holding _gate.
        private ISessionManager _manager;
        private EventToken _managerToken;
        private ISession _session;
        private EventToken _playbackToken, _propertiesToken;

        /// <summary>Null when nothing is playing or paused.</summary>
        public Track Current { get; private set; }
        public event EventHandler Changed;

        public NowPlayingService(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            _onSessionChanged = new MediaEventHandler(() => { _sessionStale = true; Refresh(); });
            _onTrackChanged = new MediaEventHandler(Refresh);
            _retry = new Timer(_ => Refresh());
        }

        /// <summary>Reads the current track soon. Calls made while one is already waiting are merged.</summary>
        public void Refresh()
        {
            if (_disposed || Interlocked.Exchange(ref _queued, 1) == 1) return;
            Task.Run(RefreshAsync);
        }

        private async Task RefreshAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                // Players raise several events per track change; let them settle.
                await Task.Delay(50).ConfigureAwait(false);
                Interlocked.Exchange(ref _queued, 0);
                if (_disposed) return;
                Track track = await ReadAsync().ConfigureAwait(false);
                _retryDelay = FirstRetry;
                Publish(track);
            }
            catch (Exception ex)
            {
                // Not supported (before Windows 10 1809), the player quit mid-read, or the media service restarted. Start over later.
                Interlocked.Exchange(ref _queued, 0);
                if (_disposed) return;
                ShellLogger.Warning($"NowPlaying: {ex.GetType().Name}: {ex.Message}");
                Disconnect();
                Publish(null);
                _retry.Change(_retryDelay, Timeout.InfiniteTimeSpan);
                _retryDelay = TimeSpan.FromTicks(Math.Min(_retryDelay.Ticks * 2, MaxRetry.Ticks));
            }
            finally
            {
                if (_disposed) Disconnect();
                _gate.Release();
            }
        }

        private async Task<Track> ReadAsync()
        {
            if (_manager == null)
            {
                _manager = await MediaInterop.RequestManagerAsync().ConfigureAwait(false);
                _managerToken = _manager.AddCurrentSessionChanged(_onSessionChanged);
                _sessionStale = true;
            }
            if (_sessionStale)
            {
                _sessionStale = false; // before reading, so a change during the read is not lost
                LeaveSession();
                ISession session = _manager.GetCurrentSession();
                if (session != null)
                {
                    _playbackToken = session.AddPlaybackInfoChanged(_onTrackChanged);
                    _propertiesToken = session.AddMediaPropertiesChanged(_onTrackChanged);
                    _session = session;
                }
            }
            if (_session == null) return null;

            IPlaybackInfo info = _session.GetPlaybackInfo();
            PlaybackStatus status = info.GetPlaybackStatus();
            if (status == PlaybackStatus.Closed || status == PlaybackStatus.Stopped) return null;
            IPlaybackControls controls = info.GetControls();
            bool playing = status == PlaybackStatus.Playing;

            IMediaProperties properties = await MediaInterop.GetPropertiesAsync(_session).ConfigureAwait(false);
            if (properties == null) return null;
            return new Track
            {
                Title = TrackText.Clean(MediaInterop.TakeString(properties.GetTitle())),
                Artist = TrackText.Clean(MediaInterop.TakeString(properties.GetArtist())),
                Album = TrackText.Clean(MediaInterop.TakeString(properties.GetAlbumTitle())),
                App = TrackText.AppName(MediaInterop.TakeString(_session.GetSourceAppUserModelId())),
                Art = await ReadArtAsync(properties).ConfigureAwait(false),
                IsPlaying = playing,
                CanPlayPause = controls.IsPlayPauseToggleEnabled() != 0 || (playing ? controls.IsPauseEnabled() : controls.IsPlayEnabled()) != 0,
                CanNext = controls.IsNextEnabled() != 0,
                CanPrevious = controls.IsPreviousEnabled() != 0,
            };
        }

        private static async Task<ImageSource> ReadArtAsync(IMediaProperties properties)
        {
            try
            {
                byte[] bytes = await MediaInterop.ReadThumbnailAsync(properties).ConfigureAwait(false);
                if (bytes == null) return null;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = ArtPixels;
                image.StreamSource = new MemoryStream(bytes);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception ex)
            {
                // The track is still worth showing without its picture.
                ShellLogger.Debug($"NowPlaying: no album art: {ex.Message}");
                return null;
            }
        }

        // ---------- commands ----------

        public void PlayPause() => Send(async session =>
        {
            IPlaybackInfo info = session.GetPlaybackInfo();
            IPlaybackControls controls = info.GetControls();
            object op = controls.IsPlayPauseToggleEnabled() != 0 ? session.TryTogglePlayPauseAsync()
                : info.GetPlaybackStatus() == PlaybackStatus.Playing ? session.TryPauseAsync()
                : session.TryPlayAsync();
            await MediaInterop.RunAsync(op).ConfigureAwait(false);
        });

        public void Next() => Send(session => MediaInterop.RunAsync(session.TrySkipNextAsync()));

        public void Previous() => Send(session => MediaInterop.RunAsync(session.TrySkipPreviousAsync()));

        private void Send(Func<ISession, Task> command) => Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!_disposed && _session != null) await command(_session).ConfigureAwait(false);
            }
            catch (Exception ex) { ShellLogger.Warning($"NowPlaying: command failed: {ex.Message}"); }
            finally { _gate.Release(); }
            Refresh();
        });

        // ---------- lifetime ----------

        private void Publish(Track track) => _dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed) return;
            Current = track;
            Changed?.Invoke(this, EventArgs.Empty);
        }));

        private void LeaveSession()
        {
            ISession session = _session;
            _session = null;
            if (session == null) return;
            // The player may be gone already.
            try { session.RemovePlaybackInfoChanged(_playbackToken); } catch { }
            try { session.RemoveMediaPropertiesChanged(_propertiesToken); } catch { }
        }

        private void Disconnect()
        {
            LeaveSession();
            ISessionManager manager = _manager;
            _manager = null;
            if (manager == null) return;
            try { manager.RemoveCurrentSessionChanged(_managerToken); } catch { }
        }

        public void Dispose()
        {
            _disposed = true;
            _retry.Dispose();
            Task.Run(async () =>
            {
                await _gate.WaitAsync().ConfigureAwait(false);
                try { Disconnect(); } finally { _gate.Release(); }
            });
        }
    }
}
