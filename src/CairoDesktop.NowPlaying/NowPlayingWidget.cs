using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CairoDesktop.NowPlaying
{
    /// <summary>The desktop widget's content: cover, title, artist and the main playback buttons.</summary>
    internal sealed class NowPlayingWidget : UserControl
    {
        private const double ArtSize = 72;

        private readonly NowPlayingService _service;
        private readonly ImageBrush _artBrush = new ImageBrush { Stretch = Stretch.UniformToFill };
        private readonly Border _art = new Border { CornerRadius = new CornerRadius(8) };
        private readonly FrameworkElement _noArt = NowPlayingCard.Icon(NowPlayingCard.NoteIcon, 28, outline: true);
        private readonly TextBlock _title = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _artist = new TextBlock { FontSize = 12, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly Path _playPauseIcon = NowPlayingCard.Icon(NowPlayingCard.PlayIcon, 16);
        private readonly Button _previous, _playPause, _next;

        public NowPlayingWidget(NowPlayingService service)
        {
            _service = service;
            Width = 220;

            var artBack = new Border { CornerRadius = new CornerRadius(8), Opacity = 0.1 };
            artBack.SetResourceReference(Border.BackgroundProperty, "MenuItemForeground");
            _noArt.Opacity = 0.5;
            RenderOptions.SetBitmapScalingMode(_art, BitmapScalingMode.HighQuality);
            var art = new Grid { Width = ArtSize, Height = ArtSize, Margin = new Thickness(0, 0, 12, 0) };
            art.Children.Add(artBack);
            art.Children.Add(_noArt);
            art.Children.Add(_art);

            _previous = NowPlayingCard.ControlButton(NowPlayingCard.Icon(NowPlayingCard.PreviousIcon, 13), "Previous", "NowPlayingWidgetPrevious", 34, _service.Previous);
            _playPause = NowPlayingCard.ControlButton(_playPauseIcon, "Play", "NowPlayingWidgetPlayPause", 34, _service.PlayPause);
            _next = NowPlayingCard.ControlButton(NowPlayingCard.Icon(NowPlayingCard.NextIcon, 13), "Next", "NowPlayingWidgetNext", 34, _service.Next);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 4, 0, 0) }; // lines the first icon up with the text
            foreach (Button button in new[] { _previous, _playPause, _next })
            {
                button.Height = 30;
                buttons.Children.Add(button);
            }

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(_title);
            text.Children.Add(_artist);
            text.Children.Add(buttons);

            var row = new DockPanel();
            DockPanel.SetDock(art, Dock.Left);
            row.Children.Add(art);
            row.Children.Add(text);
            Content = row;

            Loaded += (s, e) => { _service.Changed += OnChanged; Update(); };
            Unloaded += (s, e) => _service.Changed -= OnChanged;
            Update();
        }

        private void OnChanged(object sender, EventArgs e) => Update();

        private void Update()
        {
            Track track = _service.Current;
            ImageSource cover = track?.Details.Art;
            _artBrush.ImageSource = cover;
            _art.Background = cover == null ? null : _artBrush;
            _noArt.Visibility = cover == null ? Visibility.Visible : Visibility.Collapsed;
            _title.Text = track == null ? "Nothing playing" : track.Details.Title.Length > 0 ? track.Details.Title : track.App;
            // Always takes up its line, so the widget keeps its height.
            _artist.Text = string.IsNullOrEmpty(track?.Details.Artist) ? " " : track.Details.Artist;
            _playPauseIcon.Data = Geometry.Parse(track != null && track.IsPlaying ? NowPlayingCard.PauseIcon : NowPlayingCard.PlayIcon);
            NowPlayingCard.SetName(_playPause, track != null && track.IsPlaying ? "Pause" : "Play");
            _playPause.IsEnabled = track != null && track.CanPlayPause;
            _previous.IsEnabled = track != null && track.CanPrevious;
            _next.IsEnabled = track != null && track.CanNext;
        }
    }
}
