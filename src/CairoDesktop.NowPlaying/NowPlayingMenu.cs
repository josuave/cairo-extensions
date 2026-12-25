using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CairoDesktop.NowPlaying
{
    /// <summary>The menu bar item: the current track, with album art and playback buttons in its dropdown. Hidden when nothing is playing.</summary>
    internal sealed class NowPlayingMenu : UserControl
    {
        private const double MaxBarText = 260, CardWidth = 300, ArtSize = 96;

        // 24x24 icons
        private const string NoteIcon = "M9 18V5l12-2v13 M9 18a3 3 0 1 1-6 0a3 3 0 1 1 6 0 M21 16a3 3 0 1 1-6 0a3 3 0 1 1 6 0";
        private const string PlayIcon = "M7 4L20 12L7 20Z";
        private const string PauseIcon = "M6 4H10V20H6Z M14 4H18V20H14Z";
        private const string NextIcon = "M5 4L15 12L5 20Z M17 4H20V20H17Z";
        private const string PreviousIcon = "M19 4L9 12L19 20Z M4 4H7V20H4Z";

        private readonly NowPlayingService _service;
        private readonly MenuItem _root = new MenuItem();
        private readonly TextBlock _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = MaxBarText };
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly StackPanel _header = new StackPanel { Orientation = Orientation.Horizontal };

        private readonly Image _art = new Image { Stretch = Stretch.UniformToFill };
        private readonly UIElement _noArt = Icon(NoteIcon, 32, outline: true);
        private readonly TextBlock _title = Line(14, FontWeights.SemiBold, 1);
        private readonly TextBlock _artist = Line(12, FontWeights.Normal, 0.85);
        private readonly TextBlock _album = Line(12, FontWeights.Normal, 0.65);
        private readonly TextBlock _app = Line(11, FontWeights.Normal, 0.55);
        private readonly Path _playPauseIcon = Icon(PlayIcon, 18);
        private readonly Button _previous, _playPause, _next;

        private string _shown;
        private int _transition;
        private bool _subscribed;

        public NowPlayingMenu(NowPlayingService service)
        {
            _service = service;
            Visibility = Visibility.Collapsed;

            _previous = ControlButton(Icon(PreviousIcon, 16), "Previous", "NowPlayingPrevious", _service.Previous);
            _playPause = ControlButton(_playPauseIcon, "Play", "NowPlayingPlayPause", _service.PlayPause);
            _next = ControlButton(Icon(NextIcon, 16), "Next", "NowPlayingNext", _service.Next);

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;

            // The bar grows to the left, so an icon on the right stays put while the text changes width.
            _text.RenderTransform = _slide;
            Path note = Icon(NoteIcon, 13, outline: true);
            note.Margin = new Thickness(6, 0, 0, 0);
            _header.Children.Add(_text);
            _header.Children.Add(note);
            _root.Header = _header;
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            _root.Items.Add(new MenuItem
            {
                StaysOpenOnClick = true,
                Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = presenter },
                Header = BuildCard(),
            });
            menu.Items.Add(_root);
            Content = menu;

            AutomationProperties.SetAutomationId(_root, "NowPlayingMenuItem");

            Loaded += (s, e) => Subscribe(true);
            Unloaded += (s, e) => Subscribe(false);
            Subscribe(true);
        }

        private void Subscribe(bool on)
        {
            if (on == _subscribed) return;
            _subscribed = on;
            if (on) { _service.Changed += OnChanged; Update(); }
            else _service.Changed -= OnChanged;
        }

        private void OnChanged(object sender, EventArgs e) => Update();

        private void Update()
        {
            Track track = _service.Current;
            if (track == null)
            {
                _root.IsSubmenuOpen = false;
                Visibility = Visibility.Collapsed;
                _shown = null;
                return;
            }

            string text = TrackText.Bar(track.Title, track.Artist, track.App);
            _header.Opacity = track.IsPlaying ? 1 : 0.6; // dimmed = paused
            // Only trimmed text needs the tooltip, but there is no cheap way to tell; it also names the player.
            _root.ToolTip = track.App.Length > 0 && track.App != text ? text + "\n" + track.App : text;
            AutomationProperties.SetName(_root, text);
            AutomationProperties.SetHelpText(_root, track.IsPlaying ? "Playing" : "Paused");
            if (text != _shown)
            {
                bool animate = _shown != null && Visibility == Visibility.Visible;
                _shown = text;
                if (animate) DriftTo(text);
                else { StopDrift(); _text.Text = text; }
            }
            Visibility = Visibility.Visible;

            _art.Source = track.Art;
            _noArt.Visibility = track.Art == null ? Visibility.Visible : Visibility.Collapsed;
            SetLine(_title, track.Title.Length > 0 ? track.Title : text);
            SetLine(_artist, track.Artist);
            SetLine(_album, track.Album);
            SetLine(_app, track.App);
            _playPauseIcon.Data = Geometry.Parse(track.IsPlaying ? PauseIcon : PlayIcon);
            SetName(_playPause, track.IsPlaying ? "Pause" : "Play");
            _playPause.IsEnabled = track.CanPlayPause;
            _previous.IsEnabled = track.CanPrevious;
            _next.IsEnabled = track.CanNext;
        }

        // ---------- track change: the old text drifts up and out, the new one drifts in from below ----------

        private void DriftTo(string next)
        {
            StopDrift();
            int id = _transition;
            Duration leave = TimeSpan.FromMilliseconds(260), arrive = TimeSpan.FromMilliseconds(420);
            var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

            var fadeOut = new DoubleAnimation(0, leave) { EasingFunction = easeIn };
            fadeOut.Completed += (s, e) =>
            {
                if (id != _transition) return;
                _text.Text = next;
                var fadeIn = new DoubleAnimation(0, 1, arrive) { EasingFunction = easeOut };
                fadeIn.Completed += (s2, e2) => { if (id == _transition) StopDrift(); };
                _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, arrive) { EasingFunction = easeOut });
                _text.BeginAnimation(OpacityProperty, fadeIn);
            };
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -4, leave) { EasingFunction = easeIn });
            _text.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void StopDrift()
        {
            _transition++;
            _text.BeginAnimation(OpacityProperty, null);
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
        }

        // ---------- dropdown card ----------

        private FrameworkElement BuildCard()
        {
            var art = new Grid { Width = ArtSize, Height = ArtSize, Clip = new RectangleGeometry(new Rect(0, 0, ArtSize, ArtSize), 6, 6) };
            var back = new Border { Opacity = 0.1 };
            back.SetResourceReference(Border.BackgroundProperty, "MenuItemForeground");
            art.Children.Add(back);
            art.Children.Add(_noArt);
            art.Children.Add(_art);

            var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            foreach (TextBlock line in new[] { _title, _artist, _album, _app }) text.Children.Add(line);

            var top = new DockPanel();
            DockPanel.SetDock(art, Dock.Left);
            top.Children.Add(art);
            top.Children.Add(text);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            foreach (Button button in new[] { _previous, _playPause, _next }) buttons.Children.Add(button);

            var card = new StackPanel { Width = CardWidth, Margin = new Thickness(14, 12, 14, 8) };
            card.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            card.Children.Add(top);
            card.Children.Add(buttons);
            return card;
        }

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

        private static Path Icon(string data, double size, bool outline = false)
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
            var foreground = new System.Windows.Data.Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = System.Windows.Data.RelativeSource.Self };
            path.SetBinding(outline ? Shape.StrokeProperty : Shape.FillProperty, foreground);
            if (outline) path.StrokeThickness = size / 11;
            return path;
        }

        private static void SetName(Button button, string name)
        {
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
        }

        private static Button ControlButton(UIElement icon, string name, string automationId, Action click)
        {
            var button = new Button { Content = icon, Width = 44, Height = 36, Margin = new Thickness(4, 0, 4, 0), Template = ButtonTemplate };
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
    }
}
