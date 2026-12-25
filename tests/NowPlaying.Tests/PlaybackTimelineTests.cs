using CairoDesktop.NowPlaying;
using System;
using Xunit;

namespace NowPlaying.Tests
{
    public class PlaybackTimelineTests
    {
        private static readonly DateTime Reported = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        private static long Ticks(double seconds) => TimeSpan.FromSeconds(seconds).Ticks;
        private static PlaybackTimeline Make(double start, double end, double position, double rate) =>
            PlaybackTimeline.Create(Ticks(start), Ticks(end), Ticks(position), Reported.ToFileTimeUtc(), rate);

        [Theory]
        [InlineData(1, 10, 40)]
        [InlineData(2, 10, 50)]
        [InlineData(0, 10, 30)]    // paused
        [InlineData(1, 9999, 200)] // stops at the end
        [InlineData(1, -10, 30)]   // clock moved back
        public void Position_moves_on_from_the_last_report(double rate, double secondsLater, double expected) =>
            Assert.Equal(expected, Make(0, 200, 30, rate).PositionAt(Reported.AddSeconds(secondsLater)).TotalSeconds, 3);

        [Fact]
        public void Position_counts_from_the_start_of_the_track()
        {
            PlaybackTimeline t = Make(100, 300, 130, 0);
            Assert.Equal(200, t.Duration.TotalSeconds);
            Assert.Equal(100, t.Start.TotalSeconds);
            Assert.Equal(30, t.PositionAt(Reported).TotalSeconds);
        }

        [Fact]
        public void No_length_means_no_timeline() => Assert.Null(Make(0, 0, 0, 1));

        [Theory]
        [InlineData(0)]
        [InlineData(long.MaxValue)]
        public void A_missing_report_time_does_not_run_away(long fileTime) =>
            Assert.Equal(30, PlaybackTimeline.Create(0, Ticks(200), Ticks(30), fileTime, 1).PositionAt(Reported).TotalSeconds);
    }
}
