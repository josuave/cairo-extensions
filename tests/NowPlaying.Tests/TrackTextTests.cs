using CairoDesktop.NowPlaying;
using Xunit;

namespace NowPlaying.Tests
{
    public class TrackTextTests
    {
        [Theory]
        [InlineData("Song", "Band", "Spotify", "Song · Band")]
        [InlineData("Song", "", "Spotify", "Song")]
        [InlineData("Song", null, "Spotify", "Song")]
        [InlineData("", "Band", "Spotify", "Band")]
        [InlineData(null, " ", "Spotify", "Spotify")]
        [InlineData("Two\r\nlines ", "  Big   Band", "", "Two lines · Big Band")]
        public void Bar_shows_what_is_known(string title, string artist, string app, string expected) =>
            Assert.Equal(expected, TrackText.Bar(title, artist, app));

        [Theory]
        [InlineData("Spotify.exe", "Spotify")]
        [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
        [InlineData("MSEdge", "Microsoft Edge")]
        [InlineData("Chrome", "Google Chrome")]
        [InlineData("Chrome.UserData.Profile1", "Google Chrome")]
        [InlineData("308046B0AF4A39CB", "Firefox")]
        [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player")]
        [InlineData("Contoso.TunePlayer_abc123!App", "TunePlayer")]
        [InlineData(@"C:\Apps\foobar2000.exe", "Foobar2000")]
        [InlineData("com.squirrel.TIDAL", "TIDAL")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void AppName_is_readable(string id, string expected) => Assert.Equal(expected, TrackText.AppName(id));

        [Theory]
        [InlineData(BarStyle.TitleAndArtist, "Song · Band")]
        [InlineData(BarStyle.Title, "Song")]
        [InlineData(BarStyle.Artist, "Band")]
        [InlineData(BarStyle.Cycle, "Song|Band|Album")]
        public void BarTexts_follow_the_style(BarStyle style, string expected) =>
            Assert.Equal(expected.Split('|'), TrackText.BarTexts(style, "Song", "Band", "Album", "App"));

        [Fact]
        public void BarTexts_never_come_back_empty()
        {
            Assert.Equal(new[] { "Song" }, TrackText.BarTexts(BarStyle.Artist, "Song", "", "", "App"));
            Assert.Equal(new[] { "App" }, TrackText.BarTexts(BarStyle.Cycle, "", "", "", "App"));
            Assert.Equal(new[] { "Same", "Band" }, TrackText.BarTexts(BarStyle.Cycle, "Same", "Band", "Same", "App"));
        }

        [Theory]
        [InlineData(0, "0:00")]
        [InlineData(187, "3:07")]
        [InlineData(3765, "1:02:45")]
        [InlineData(90000, "25:00:00")]
        [InlineData(-5, "0:00")]
        public void Time_is_short(int seconds, string expected) => Assert.Equal(expected, TrackText.Time(System.TimeSpan.FromSeconds(seconds)));
    }
}
