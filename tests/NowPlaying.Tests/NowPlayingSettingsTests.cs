using CairoDesktop.NowPlaying;
using System;
using System.IO;
using Xunit;

namespace NowPlaying.Tests
{
    public sealed class NowPlayingSettingsTests : IDisposable
    {
        private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
        private string File_ => Path.Combine(_dir, "sub", "settings.json");
        public void Dispose() => Directory.Delete(_dir, true);

        [Fact]
        public void Round_trips()
        {
            NowPlayingSettings s = NowPlayingSettings.Load(File_);
            s.Text = BarStyle.Cycle;
            s.Icon = BarIcon.Note;
            s.ShowProgress = false;
            s.HideWhenPaused = true;
            s.Save();
            s.Save(); // replaces the file
            NowPlayingSettings again = NowPlayingSettings.Load(File_);
            Assert.Equal((BarStyle.Cycle, BarIcon.Note, false, true), (again.Text, again.Icon, again.ShowProgress, again.HideWhenPaused));
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("null")]
        [InlineData("{\"Text\":99,\"Icon\":-1}")]
        public void Bad_files_fall_back_to_defaults(string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File_));
            File.WriteAllText(File_, content);
            NowPlayingSettings s = NowPlayingSettings.Load(File_);
            Assert.Equal((BarStyle.TitleAndArtist, BarIcon.AlbumArt, true, false), (s.Text, s.Icon, s.ShowProgress, s.HideWhenPaused));
        }
    }
}
