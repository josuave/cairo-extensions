using ManagedShell.Common.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CairoDesktop.NowPlaying
{
    /// <summary>The slow part of a track: read again only when the player says it changed.</summary>
    internal sealed class TrackDetails
    {
        public string Title, Artist, Album;
        public ImageSource Art, Tint;
    }

    /// <summary>What is playing right now. Never changed once published, so it can cross threads.</summary>
    internal sealed class Track
    {
        public TrackDetails Details;
        public string App;
        public PlaybackTimeline Timeline; // null when the player has none
        public bool IsPlaying, CanPlayPause, CanNext, CanPrevious, CanSeek, CanShuffle, CanRepeat;
        public bool Shuffle;
        public RepeatMode Repeat;
    }

    internal sealed class Player
    {
        public string Id, Name;
    }

    /// <summary>
    /// Follows the media session Windows considers current (the one the media keys control), or a player picked by the user.
    /// One instance feeds every menu bar. Media calls go to another process and can block, so they all run on the thread pool;
    /// <see cref="Changed"/> is raised on the UI thread.
    /// </summary>
    internal sealed class NowPlayingService : IDisposable
    {
        private const int ArtPixels = 600; // the dropdown's art at 200% scaling
        private const int TintPixels = 8;  // stretched back up, this is a soft wash of the cover's colors
        private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1), MaxNotReadyRetry = TimeSpan.FromSeconds(30), MaxRetry = TimeSpan.FromMinutes(5);
        private const int NotReady = unchecked((int)0x80070015); // ERROR_NOT_READY
        /// <summary>Some players report a seek only seconds later. Until then, or this long at most, show where the user went.</summary>
        private static readonly TimeSpan SeekSettle = TimeSpan.FromSeconds(6);

        private readonly Dispatcher _dispatcher;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly Timer _retry;
        private readonly MediaEventHandler _onSessionsChanged, _onDetailsChanged, _onStateChanged;
        private int _queued;
        private volatile bool _disposed;
        private volatile bool _sessionStale = true, _detailsStale = true;
        private volatile string _pickedId;
        private TimeSpan _retryDelay = FirstRetry;

        // Touched only while holding _gate.
        private ISessionManager _manager;
        private EventToken _currentToken, _sessionsToken;
        private ISession _session;
        private EventToken _playbackToken, _propertiesToken, _timelineToken;
        private TrackDetails _details;
        private string _app;
        private TimeSpan _seekTo;
        private DateTime _seekUtc; // when the player accepted a seek it has not reported yet; default when there is none
        private List<Player> _players = new List<Player>();

        /// <summary>Null when nothing is playing or paused.</summary>
        public Track Current { get; private set; }
        /// <summary>Every app offering media controls.</summary>
        public IReadOnlyList<Player> Players { get; private set; } = new List<Player>();
        /// <summary>The player the user picked; null follows Windows.</summary>
        public string PickedPlayer => _pickedId;
        public NowPlayingSettings Settings { get; }
        public event EventHandler Changed;

        public NowPlayingService(Dispatcher dispatcher, NowPlayingSettings settings)
        {
            _dispatcher = dispatcher;
            Settings = settings;
            _onSessionsChanged = new MediaEventHandler(() => { _sessionStale = true; Refresh(); });
            _onDetailsChanged = new MediaEventHandler(() => { _detailsStale = true; Refresh(); });
            _onStateChanged = new MediaEventHandler(Refresh);
            _retry = new Timer(_ => Refresh());
        }

        /// <summary>Applies a settings change to every menu bar and saves it. UI thread only.</summary>
        public void ChangeSettings(Action<NowPlayingSettings> change)
        {
            change(Settings);
            try { Settings.Save(); }
            catch (Exception ex) { ShellLogger.Warning($"NowPlaying: could not save settings: {ex.Message}"); }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Follows one player until it closes; null goes back to following Windows.</summary>
        public void Pick(string playerId)
        {
            _pickedId = playerId;
            _sessionStale = true;
            Refresh();
        }

        /// <summary>Reads the current state soon. Calls made while one is already waiting are merged.</summary>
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
            catch (Exception ex) when (ex.HResult == NotReady)
            {
                // The player has announced itself but has no track details yet. Stay connected, so its next event is heard,
                // keep showing what we had from it, and look again shortly.
                Interlocked.Exchange(ref _queued, 0);
                if (_disposed) return;
                if (_retryDelay == FirstRetry) ShellLogger.Debug("NowPlaying: the player is not ready yet");
                _detailsStale = true;
                if (_details == null) Publish(null);
                RetryLater(MaxNotReadyRetry);
            }
            catch (Exception ex)
            {
                // Not supported (before Windows 10 1809), the player quit mid-read, or the media service restarted. Start over later.
                Interlocked.Exchange(ref _queued, 0);
                if (_disposed) return;
                ShellLogger.Warning($"NowPlaying: {ex.GetType().Name}: {ex.Message}");
                Disconnect();
                Publish(null);
                RetryLater(MaxRetry);
            }
            finally
            {
                if (_disposed) Disconnect();
                _gate.Release();
            }
        }

        private void RetryLater(TimeSpan max)
        {
            if (_retryDelay > max) _retryDelay = max;
            try { _retry.Change(_retryDelay, Timeout.InfiniteTimeSpan); }
            catch (ObjectDisposedException) { return; }
            _retryDelay = TimeSpan.FromTicks(Math.Min(_retryDelay.Ticks * 2, max.Ticks));
        }

        private async Task<Track> ReadAsync()
        {
            if (_manager == null)
            {
                ISessionManager manager = await MediaInterop.RequestManagerAsync().ConfigureAwait(false);
                _currentToken = manager.AddCurrentSessionChanged(_onSessionsChanged);
                _sessionsToken = manager.AddSessionsChanged(_onSessionsChanged);
                _manager = manager;
                _sessionStale = true;
            }
            // Flags are cleared before reading, so a change during the read is not lost.
            if (_sessionStale)
            {
                _sessionStale = false;
                LeaveSession();
                try { JoinSession(ChooseSession()); }
                catch { _sessionStale = true; throw; } // half joined: choose again next time
            }
            if (_session == null) return null;

            IPlaybackInfo info = _session.GetPlaybackInfo();
            PlaybackStatus status = info.GetPlaybackStatus();
            if (status == PlaybackStatus.Closed || status == PlaybackStatus.Stopped) return null;
            if (_detailsStale || _details == null)
            {
                _detailsStale = false;
                string oldTitle = _details?.Title;
                _details = await ReadDetailsAsync(_session).ConfigureAwait(false);
                if (_details == null) return null;
                if (_details.Title != oldTitle) _seekUtc = default;
            }

            IPlaybackControls controls = info.GetControls();
            bool playing = status == PlaybackStatus.Playing;
            return new Track
            {
                Details = _details,
                App = _app,
                Timeline = ReadTimeline(playing ? MediaInterop.TakeDouble(info.GetPlaybackRate()) ?? 1 : 0),
                IsPlaying = playing,
                CanPlayPause = controls.IsPlayPauseToggleEnabled() != 0 || (playing ? controls.IsPauseEnabled() : controls.IsPlayEnabled()) != 0,
                CanNext = controls.IsNextEnabled() != 0,
                CanPrevious = controls.IsPreviousEnabled() != 0,
                CanSeek = controls.IsPlaybackPositionEnabled() != 0,
                CanShuffle = controls.IsShuffleEnabled() != 0,
                CanRepeat = controls.IsRepeatEnabled() != 0,
                Shuffle = MediaInterop.TakeBoolean(info.IsShuffleActive()) ?? false,
                Repeat = MediaInterop.TakeRepeatMode(info.GetAutoRepeatMode()) ?? RepeatMode.None,
            };
        }

        private PlaybackTimeline ReadTimeline(double rate)
        {
            ITimelineProperties timeline = _session.GetTimelineProperties();
            if (timeline == null) return null;
            long position = timeline.GetPosition(), reported = timeline.GetLastUpdatedTime();
            if (_seekUtc != default)
            {
                TimeSpan left = SeekSettle - (DateTime.UtcNow - _seekUtc);
                if (left <= TimeSpan.Zero || reported > _seekUtc.ToFileTimeUtc()) _seekUtc = default;
                else
                {
                    position = _seekTo.Ticks;
                    reported = _seekUtc.ToFileTimeUtc();
                    _retry.Change(left + TimeSpan.FromMilliseconds(50), Timeout.InfiniteTimeSpan); // in case the player never reports it
                }
            }
            return PlaybackTimeline.Create(timeline.GetStartTime(), timeline.GetEndTime(), position, reported, rate);
        }

        /// <summary>Lists the players and returns the picked one, or the one Windows suggests.</summary>
        private ISession ChooseSession()
        {
            var players = new List<Player>();
            ISession picked = null;
            string pickedId = _pickedId;
            ISessionList sessions = _manager.GetSessions();
            uint count = sessions.GetSize();
            for (uint i = 0; i < count; i++)
            {
                ISession session = sessions.GetAt(i);
                string id = MediaInterop.TakeString(session.GetSourceAppUserModelId());
                if (players.Any(p => p.Id == id)) continue; // several tabs or windows of one app
                players.Add(new Player { Id = id, Name = TrackText.AppName(id) });
                if (id == pickedId) picked = session;
            }
            _players = players;
            if (picked != null) return picked;
            if (pickedId != null && _pickedId == pickedId) _pickedId = null; // it closed
            return _manager.GetCurrentSession();
        }

        private void JoinSession(ISession session)
        {
            if (session == null) return;
            _session = session;
            _detailsStale = true;
            _app = TrackText.AppName(MediaInterop.TakeString(session.GetSourceAppUserModelId()));
            _playbackToken = session.AddPlaybackInfoChanged(_onStateChanged);
            _propertiesToken = session.AddMediaPropertiesChanged(_onDetailsChanged);
            _timelineToken = session.AddTimelinePropertiesChanged(_onStateChanged);
        }

        private static async Task<TrackDetails> ReadDetailsAsync(ISession session)
        {
            IMediaProperties properties = await MediaInterop.GetPropertiesAsync(session).ConfigureAwait(false);
            if (properties == null) return null;
            var details = new TrackDetails
            {
                Title = TrackText.Clean(MediaInterop.TakeString(properties.GetTitle())),
                Artist = TrackText.Clean(MediaInterop.TakeString(properties.GetArtist())),
                Album = TrackText.Clean(MediaInterop.TakeString(properties.GetAlbumTitle())),
            };
            try
            {
                byte[] bytes = await MediaInterop.ReadThumbnailAsync(properties).ConfigureAwait(false);
                if (bytes != null)
                {
                    details.Art = Decode(bytes, ArtPixels);
                    details.Tint = Decode(bytes, TintPixels);
                }
            }
            catch (Exception ex)
            {
                // The track is still worth showing without its picture.
                ShellLogger.Debug($"NowPlaying: no album art: {ex.Message}");
            }
            return details;
        }

        private static ImageSource Decode(byte[] bytes, int width)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }

        // ---------- commands ----------

        public void PlayPause() => Send(session =>
        {
            IPlaybackInfo info = session.GetPlaybackInfo();
            return info.GetControls().IsPlayPauseToggleEnabled() != 0 ? session.TryTogglePlayPauseAsync()
                : info.GetPlaybackStatus() == PlaybackStatus.Playing ? session.TryPauseAsync()
                : session.TryPlayAsync();
        });

        public void Next() => Send(session => session.TrySkipNextAsync());

        public void Previous() => Send(session => session.TrySkipPreviousAsync());

        public void Seek(TimeSpan position) => Send(session => session.TryChangePlaybackPositionAsync(position.Ticks), () =>
        {
            _seekTo = position;
            _seekUtc = DateTime.UtcNow;
        });

        public void SetShuffle(bool on) => Send(session => session.TryChangeShuffleActiveAsync(on ? (byte)1 : (byte)0));

        public void SetRepeat(RepeatMode mode) => Send(session => session.TryChangeAutoRepeatModeAsync(mode));

        private void Send(Func<ISession, object> command, Action accepted = null) => Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!_disposed && _session != null && await MediaInterop.RunAsync(command(_session)).ConfigureAwait(false)) accepted?.Invoke();
            }
            catch (Exception ex) { ShellLogger.Warning($"NowPlaying: command failed: {ex.Message}"); }
            finally { _gate.Release(); }
            Refresh();
        });

        // ---------- lifetime ----------

        private void Publish(Track track)
        {
            List<Player> players = _players;
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;
                Current = track;
                Players = players;
                Changed?.Invoke(this, EventArgs.Empty);
            }));
        }

        private void LeaveSession()
        {
            ISession session = _session;
            _session = null;
            _details = null;
            _seekUtc = default;
            if (session == null) return;
            // The player may be gone already.
            try { session.RemovePlaybackInfoChanged(_playbackToken); } catch { }
            try { session.RemoveMediaPropertiesChanged(_propertiesToken); } catch { }
            try { session.RemoveTimelinePropertiesChanged(_timelineToken); } catch { }
        }

        private void Disconnect()
        {
            LeaveSession();
            _players = new List<Player>();
            ISessionManager manager = _manager;
            _manager = null;
            if (manager == null) return;
            try { manager.RemoveCurrentSessionChanged(_currentToken); } catch { }
            try { manager.RemoveSessionsChanged(_sessionsToken); } catch { }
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
