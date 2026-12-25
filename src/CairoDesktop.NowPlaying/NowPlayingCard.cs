using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CairoDesktop.NowPlaying
{
    /// <summary>The dropdown: large art over a wash of its own colors, track details, a seek bar and the playback buttons.</summary>
    internal sealed class NowPlayingCard : UserControl
    {
        private const double ArtWidth = 280, MinArtHeight = 120;
        /// <summary>How long to trust a seek before showing the player's own position again.</summary>
        private static readonly TimeSpan SeekSettle = TimeSpan.FromSeconds(1.5);

        // 24x24 icons
        public const string NoteIcon = "M9 18V5l12-2v13 M9 18a3 3 0 1 1-6 0a3 3 0 1 1 6 0 M21 16a3 3 0 1 1-6 0a3 3 0 1 1 6 0";
        private const string PlayIcon = "M7 4L20 12L7 20Z";
        private const string PauseIcon = "M6 4H10V20H6Z M14 4H18V20H14Z";
        private const string NextIcon = "M5 4L15 12L5 20Z M17 4H20V20H17Z";
        private const string PreviousIcon = "M19 4L9 12L19 20Z M4 4H7V20H4Z";
        private const string ShuffleIcon = "M2 18H6L16 6H21 M18 3L21 6L18 9 M2 6H6L9 9.6 M13 14.4L16 18H21 M18 15L21 18L18 21";
        private const string RepeatIcon = "M17 2L21 6L17 10 M3 11V9A3 3 0 0 1 6 6H21 M7 22L3 18L7 14 M21 13V15A3 3 0 0 1 18 18H3";
        private const string RepeatOneIcon = RepeatIcon + " M11 11L12.5 10V14.5";

        private readonly NowPlayingService _service;
        private readonly DispatcherTimer _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly ImageBrush _tint = new ImageBrush { Stretch = Stretch.UniformToFill };
        private readonly Border _wash = new Border { CornerRadius = new CornerRadius(4), Opacity = 0.25 };
        private readonly ImageBrush _artBrush = new ImageBrush { Stretch = Stretch.UniformToFill };
        private readonly Border _art = new Border { Width = ArtWidth, CornerRadius = new CornerRadius(8) };
        private readonly FrameworkElement _noArt;
        private readonly TextBlock _title = Line(16, FontWeights.SemiBold, 1);
        private readonly TextBlock _artist = Line(13, FontWeights.Normal, 0.85);
        private readonly TextBlock _album = Line(12, FontWeights.Normal, 0.8);
        private readonly TextBlock _elapsed = Line(11, FontWeights.Normal, 0.8), _total = Line(11, FontWeights.Normal, 0.8);
        private readonly Slider _seek;
        private readonly StackPanel _timeline = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        private readonly Path _playPauseIcon = Icon(PlayIcon, 20), _repeatIcon = Icon(RepeatIcon, 16, outline: true);
        private readonly Button _shuffle, _previous, _playPause, _next, _repeat;

        private Track _track;
        private bool _settingSeek, _dragging;
        private DateTime _seekUntil;

        public NowPlayingCard(NowPlayingService service)
        {
            _service = service;
            _shuffle = ControlButton(Icon(ShuffleIcon, 16, outline: true), "Shuffle", "NowPlayingShuffle", 38, () => { if (_track != null) _service.SetShuffle(!_track.Shuffle); });
            _previous = ControlButton(Icon(PreviousIcon, 16), "Previous", "NowPlayingPrevious", 44, _service.Previous);
            _playPause = ControlButton(_playPauseIcon, "Play", "NowPlayingPlayPause", 52, _service.PlayPause);
            _next = ControlButton(Icon(NextIcon, 16), "Next", "NowPlayingNext", 44, _service.Next);
            _repeat = ControlButton(_repeatIcon, "Repeat", "NowPlayingRepeat", 38, () => { if (_track != null) _service.SetRepeat(NextRepeat(_track.Repeat)); });

            _noArt = Icon(NoteIcon, 56, outline: true);
            _noArt.Opacity = 0.5;
            var artBack = new Border { CornerRadius = new CornerRadius(8), Opacity = 0.1 };
            artBack.SetResourceReference(Border.BackgroundProperty, "MenuItemForeground");
            var art = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            art.Children.Add(artBack);
            art.Children.Add(_noArt);
            art.Children.Add(_art);

            _seek = (Slider)XamlReader.Parse(SeekBarXaml);
            AutomationProperties.SetName(_seek, "Position");
            AutomationProperties.SetAutomationId(_seek, "NowPlayingSeek");
            _seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => _dragging = true));
            _seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) =>
            {
                _dragging = false;
                if (e.Canceled) UpdatePosition(); else Seek();
            }));
            _seek.ValueChanged += (s, e) =>
            {
                if (_settingSeek) return;
                _elapsed.Text = TrackText.Time(TimeSpan.FromSeconds(_seek.Value));
                if (!_dragging) Seek(); // a click on the bar, or the keyboard
            };
            var times = new DockPanel();
            DockPanel.SetDock(_total, Dock.Right);
            times.Children.Add(_total);
            times.Children.Add(_elapsed);
            _timeline.Children.Add(_seek);
            _timeline.Children.Add(times);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            foreach (Button button in new[] { _shuffle, _previous, _playPause, _next, _repeat }) buttons.Children.Add(button);

            var content = new StackPanel { Width = ArtWidth, Margin = new Thickness(16, 16, 16, 10) };
            foreach (UIElement part in new UIElement[] { art, _title, _artist, _album, _timeline, buttons }) content.Children.Add(part);

            _wash.Background = _tint;
            RenderOptions.SetBitmapScalingMode(_wash, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_art, BitmapScalingMode.HighQuality);
            var card = new Grid();
            card.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            card.Children.Add(_wash);
            card.Children.Add(content);
            Content = card;

            // Only runs while the dropdown is open.
            _tick.Tick += (s, e) => UpdatePosition();
            IsVisibleChanged += (s, e) => { if (IsVisible) { UpdatePosition(); _tick.Start(); } else _tick.Stop(); };
        }

        public void Update(Track track)
        {
            // A different track cancels the wait for a seek on the old one.
            if (_track == null || _track.Details != track.Details) _seekUntil = DateTime.MinValue;
            _track = track;
            TrackDetails d = track.Details;

            _tint.ImageSource = d.Tint;
            _artBrush.ImageSource = d.Art;
            _art.Background = d.Art == null ? null : _artBrush;
            // Square covers and wide video stills both show whole; very tall or flat ones are cropped.
            _art.Height = d.Art == null ? MinArtHeight : Math.Max(MinArtHeight, Math.Min(ArtWidth, ArtWidth * d.Art.Height / d.Art.Width));
            _noArt.Visibility = d.Art == null ? Visibility.Visible : Visibility.Collapsed;

            SetLine(_title, d.Title.Length > 0 ? d.Title : track.App);
            SetLine(_artist, d.Artist);
            SetLine(_album, d.Album);

            _playPauseIcon.Data = Geometry.Parse(track.IsPlaying ? PauseIcon : PlayIcon);
            SetName(_playPause, track.IsPlaying ? "Pause" : "Play");
            _playPause.IsEnabled = track.CanPlayPause;
            _previous.IsEnabled = track.CanPrevious;
            _next.IsEnabled = track.CanNext;
            SetToggle(_shuffle, track.CanShuffle, track.Shuffle, track.Shuffle ? "Shuffle: on" : "Shuffle: off");
            SetToggle(_repeat, track.CanRepeat, track.Repeat != RepeatMode.None,
                track.Repeat == RepeatMode.Track ? "Repeat: this track" : track.Repeat == RepeatMode.List ? "Repeat: all" : "Repeat: off");
            _repeatIcon.Data = Geometry.Parse(track.Repeat == RepeatMode.Track ? RepeatOneIcon : RepeatIcon);

            _timeline.Visibility = track.Timeline == null ? Visibility.Collapsed : Visibility.Visible;
            _seek.IsEnabled = track.CanSeek;
            UpdatePosition();
        }

        private void UpdatePosition()
        {
            PlaybackTimeline timeline = _track?.Timeline;
            if (timeline == null || _dragging || DateTime.UtcNow < _seekUntil) return;
            TimeSpan position = timeline.PositionAt(DateTime.UtcNow);
            _settingSeek = true;
            _seek.Maximum = timeline.Duration.TotalSeconds;
            _seek.Value = position.TotalSeconds;
            _settingSeek = false;
            _elapsed.Text = TrackText.Time(position);
            _total.Text = TrackText.Time(timeline.Duration);
        }

        private void Seek()
        {
            if (_track?.Timeline == null) return;
            _seekUntil = DateTime.UtcNow + SeekSettle;
            _service.Seek(_track.Timeline.Start + TimeSpan.FromSeconds(_seek.Value));
        }

        private static RepeatMode NextRepeat(RepeatMode mode) =>
            mode == RepeatMode.None ? RepeatMode.List : mode == RepeatMode.List ? RepeatMode.Track : RepeatMode.None;

        // ---------- building blocks ----------

        private static void SetLine(TextBlock line, string text)
        {
            line.Text = text;
            line.ToolTip = text;
            line.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private static TextBlock Line(double size, FontWeight weight, double opacity) => new TextBlock
        {
            FontSize = size,
            FontWeight = weight,
            Opacity = opacity,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 2),
        };

        public static Path Icon(string data, double size, bool outline = false)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            // Same color as the text around it, in the bar and in the card.
            path.SetBinding(outline ? Shape.StrokeProperty : Shape.FillProperty,
                new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
            if (outline) path.StrokeThickness = Math.Max(1.2, size / 14);
            return path;
        }

        private static void SetName(Button button, string name)
        {
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
        }

        /// <summary>Shuffle and repeat are left out when the player has no such thing, and dimmed when off.</summary>
        private static void SetToggle(Button button, bool available, bool on, string name)
        {
            button.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            ((UIElement)button.Content).Opacity = on ? 1 : 0.45;
            SetName(button, name);
        }

        private static Button ControlButton(UIElement icon, string name, string automationId, double width, Action click)
        {
            var button = new Button { Content = icon, Width = width, Height = 40, Margin = new Thickness(3, 0, 3, 0), Template = ButtonTemplate };
            // The icon inherits from the button (its logical parent), not from the template's border.
            button.SetResourceReference(ForegroundProperty, "MenuItemForeground");
            SetName(button, name);
            AutomationProperties.SetAutomationId(button, automationId);
            button.Click += (s, e) => { e.Handled = true; click(); };
            return button;
        }

        private static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Border x:Name='b' Background='Transparent' CornerRadius='6'>
    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' />
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource MenuItemHoverGradient}' /></Trigger>
    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource MenuItemHoverGradient}' /></Trigger>
    <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7' /></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.3' /></Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        // A thin line with a filled part. The handle shows on hover, and not at all when the player can't seek.
        private const string SeekBarXaml = @"
<Slider xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        IsMoveToPointEnabled='True' SmallChange='5' LargeChange='15' Height='18' Cursor='Hand'>
  <Slider.Template>
    <ControlTemplate TargetType='Slider'>
      <Grid Background='Transparent'>
        <Border Height='4' CornerRadius='2' Opacity='0.2' Background='{DynamicResource MenuItemForeground}' />
        <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton>
            <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
              <RepeatButton.Template>
                <ControlTemplate TargetType='RepeatButton'>
                  <Grid Background='Transparent'>
                    <Border Height='4' CornerRadius='2' Margin='0,0,-6,0' Background='{DynamicResource MenuItemForeground}' />
                  </Grid>
                </ControlTemplate>
              </RepeatButton.Template>
            </RepeatButton>
          </Track.DecreaseRepeatButton>
          <Track.Thumb>
            <Thumb x:Name='thumb' Width='12' Height='12' Opacity='0'>
              <Thumb.Template>
                <ControlTemplate TargetType='Thumb'>
                  <Ellipse Fill='{DynamicResource MenuItemForeground}' />
                </ControlTemplate>
              </Thumb.Template>
            </Thumb>
          </Track.Thumb>
          <Track.IncreaseRepeatButton>
            <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
              <RepeatButton.Template>
                <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent' /></ControlTemplate>
              </RepeatButton.Template>
            </RepeatButton>
          </Track.IncreaseRepeatButton>
        </Track>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Opacity' Value='1' /></Trigger>
        <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='thumb' Property='Opacity' Value='1' /></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='thumb' Property='Opacity' Value='0' /></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Slider.Template>
</Slider>";
    }
}
