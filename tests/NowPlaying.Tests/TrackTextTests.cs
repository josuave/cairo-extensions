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
    }
}
