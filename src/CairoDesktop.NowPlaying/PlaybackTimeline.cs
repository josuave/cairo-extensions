using System;

namespace CairoDesktop.NowPlaying
{
    /// <summary>
    /// Where a track is. Players report their position only now and then, so the current one is worked out from the last report.
    /// </summary>
    public sealed class PlaybackTimeline
    {
        private readonly TimeSpan _position;
        private readonly DateTime _reportedUtc;
        private readonly double _rate;

        /// <summary>Added to a position before asking the player to seek; tracks don't have to start at zero.</summary>
        public TimeSpan Start { get; }
        public TimeSpan Duration { get; }

        private PlaybackTimeline(TimeSpan start, TimeSpan duration, TimeSpan position, DateTime reportedUtc, double rate)
        {
            Start = start;
            Duration = duration;
            _position = position;
            _reportedUtc = reportedUtc;
            _rate = rate;
        }

        /// <summary>Null when the player doesn't report a length (live streams, and players without a timeline).</summary>
        /// <param name="rate">Playback speed; 0 when paused.</param>
        public static PlaybackTimeline Create(long startTicks, long endTicks, long positionTicks, long reportedFileTime, double rate)
        {
            if (endTicks <= startTicks) return null;
            DateTime reported = DateTime.MinValue;
            try { if (reportedFileTime > 0) reported = DateTime.FromFileTimeUtc(reportedFileTime); }
            catch (ArgumentOutOfRangeException) { }
            return new PlaybackTimeline(new TimeSpan(startTicks), new TimeSpan(endTicks - startTicks), new TimeSpan(positionTicks - startTicks), reported, rate);
        }

        public TimeSpan PositionAt(DateTime utcNow)
        {
            TimeSpan position = _position;
            // Never reported: stay put rather than guess.
            if (_rate > 0 && _reportedUtc != DateTime.MinValue && utcNow > _reportedUtc)
            {
                double seconds = (utcNow - _reportedUtc).TotalSeconds * _rate;
                position = seconds >= Duration.TotalSeconds ? Duration : position + TimeSpan.FromSeconds(seconds);
            }
            return position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
        }
    }
}
