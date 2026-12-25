using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CairoDesktop.NowPlaying
{
    /// <summary>
    /// The menu bar item: the current track, with <see cref="NowPlayingCard"/>, the player list and the options in its dropdown.
    /// Middle-click plays or pauses. Hidden when nothing is playing.
    /// </summary>
    internal sealed class NowPlayingMenu : UserControl
    {
        private const double MaxBarText = 260, BarArtSize = 16;
        private static readonly TimeSpan CycleEvery = TimeSpan.FromSeconds(6);

        private readonly NowPlayingService _service;
        private readonly MenuItem _root = new MenuItem();
        private readonly TextBlock _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = MaxBarText };
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly Grid _header = new Grid();
        private readonly Path _note = NowPlayingCard.Icon(NowPlayingCard.NoteIcon, 13, outline: true);
        private readonly ImageBrush _barArtBrush = new ImageBrush { Stretch = Stretch.UniformToFill };
        private readonly Border _barArt = new Border { Width = BarArtSize, Height = BarArtSize, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
        private readonly ScaleTransform _progress = new ScaleTransform(0, 1);
        private readonly Rectangle _progressLine = new Rectangle { Height = 1.5, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.7, IsHitTestVisible = false };

        private readonly NowPlayingCard _card;
        private readonly MenuItem _options;
        private readonly Separator _playersSeparator = new Separator();
        private readonly List<MenuItem> _playerItems = new List<MenuItem>();
        private readonly List<KeyValuePair<MenuItem, Func<NowPlayingSettings, bool>>> _optionItems = new List<KeyValuePair<MenuItem, Func<NowPlayingSettings, bool>>>();
        private readonly Style _itemStyle;

        private readonly DispatcherTimer _progressTick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        private readonly DispatcherTimer _cycle = new DispatcherTimer(DispatcherPriority.Background) { Interval = CycleEvery };
        private List<string> _texts = new List<string>();
        private int _textIndex;
        private string _shown;
        private int _transition;
        private bool _subscribed;

        public NowPlayingMenu(NowPlayingService service)
        {
            _service = service;
            Visibility = Visibility.Collapsed;
            _itemStyle = TryFindResource(typeof(MenuItem)) as Style;

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;

            // The bar grows to the left, so an icon on the right stays put while the text changes width.
            _text.RenderTransform = _slide;
            _barArt.Background = _barArtBrush;
            RenderOptions.SetBitmapScalingMode(_barArt, BitmapScalingMode.HighQuality);
            _barArt.Margin = _note.Margin = new Thickness(6, 0, 0, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_text);
            row.Children.Add(_note);
            row.Children.Add(_barArt);
            _progressLine.RenderTransform = _progress;
            _progressLine.SetResourceReference(Shape.FillProperty, "MenuHeaderForeground");
            _header.Children.Add(row);
            _header.Children.Add(_progressLine);
            _root.Header = _header;
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            _card = new NowPlayingCard(service);
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            _root.Items.Add(new MenuItem
            {
                StaysOpenOnClick = true,
                Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = presenter },
                Header = _card,
            });
            _root.Items.Add(_playersSeparator);
            _root.Items.Add(new Separator());
            _options = BuildOptions();
            _root.Items.Add(_options);
            menu.Items.Add(_root);
            Content = menu;

            AutomationProperties.SetAutomationId(_root, "NowPlayingMenuItem");
            AutomationProperties.SetAutomationId(_options, "NowPlayingOptions");

            _root.PreviewMouseDown += (s, e) =>
            {
                // Only on the bar itself: the dropdown's events come through here too.
                if (e.ChangedButton != MouseButton.Middle || !_header.IsMouseOver) return;
                e.Handled = true;
                if (_service.Current?.CanPlayPause == true) _service.PlayPause();
            };
            // "Hide when paused" waits for the dropdown to close.
            _root.SubmenuClosed += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) Update(); };
            _progressTick.Tick += (s, e) => UpdateProgress();
            _cycle.Tick += (s, e) => NextText();

            Loaded += (s, e) => Subscribe(true);
            Unloaded += (s, e) => Subscribe(false);
            Subscribe(true);
        }

        private void Subscribe(bool on)
        {
            if (on == _subscribed) return;
            _subscribed = on;
            if (on) { _service.Changed += OnChanged; Update(); }
            else { _service.Changed -= OnChanged; _progressTick.Stop(); _cycle.Stop(); }
        }

        private void OnChanged(object sender, EventArgs e) => Update();

        private void Update()
        {
            if (!_subscribed) return;
            Track track = _service.Current;
            NowPlayingSettings settings = _service.Settings;
            if (track == null || (settings.HideWhenPaused && !track.IsPlaying && !_root.IsSubmenuOpen))
            {
                _progressTick.Stop();
                _cycle.Stop();
                _root.IsSubmenuOpen = false;
                Visibility = Visibility.Collapsed;
                _shown = null;
                return;
            }

            TrackDetails d = track.Details;
            string full = TrackText.Bar(d.Title, d.Artist, track.App);
            _header.Opacity = track.IsPlaying ? 1 : 0.6; // dimmed = paused
            _root.ToolTip = track.App.Length > 0 && track.App != full ? full + "\n" + track.App : full;
            AutomationProperties.SetName(_root, full);
            AutomationProperties.SetHelpText(_root, track.IsPlaying ? "Playing" : "Paused");

            List<string> texts = TrackText.BarTexts(settings.Text, d.Title, d.Artist, d.Album, track.App);
            if (!texts.SequenceEqual(_texts))
            {
                _texts = texts;
                _textIndex = 0;
                _cycle.Stop(); // the new track's title gets a full turn
            }
            Show(_texts[_textIndex]);
            _cycle.IsEnabled = _texts.Count > 1 && track.IsPlaying;

            bool art = settings.Icon == BarIcon.AlbumArt && d.Art != null;
            _barArtBrush.ImageSource = d.Art;
            _barArt.Visibility = art ? Visibility.Visible : Visibility.Collapsed;
            _note.Visibility = !art && settings.Icon != BarIcon.None ? Visibility.Visible : Visibility.Collapsed;

            bool progress = settings.ShowProgress && track.Timeline != null;
            _progressLine.Visibility = progress ? Visibility.Visible : Visibility.Collapsed;
            _progressTick.IsEnabled = progress && track.IsPlaying;
            UpdateProgress();
            Visibility = Visibility.Visible;

            _card.Update(track);
            UpdatePlayers();
            foreach (KeyValuePair<MenuItem, Func<NowPlayingSettings, bool>> option in _optionItems) option.Key.IsChecked = option.Value(settings);
        }

        private void UpdateProgress()
        {
            PlaybackTimeline timeline = _service.Current?.Timeline;
            if (timeline != null) _progress.ScaleX = timeline.PositionAt(DateTime.UtcNow).TotalSeconds / timeline.Duration.TotalSeconds;
        }

        // ---------- menu bar text ----------

        private void NextText()
        {
            // Hold still while the user is looking at it.
            if (_texts.Count < 2 || _root.IsSubmenuOpen || _root.IsMouseOver) return;
            _textIndex = (_textIndex + 1) % _texts.Count;
            Show(_texts[_textIndex]);
        }

        private void Show(string text)
        {
            if (text == _shown) return;
            bool animate = _shown != null && Visibility == Visibility.Visible;
            _shown = text;
            if (animate) DriftTo(text);
            else { StopDrift(); _text.Text = text; }
        }

        /// <summary>The old text drifts up and out, then the new one drifts in from below.</summary>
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

        // ---------- players ----------

        private string _playersKey;

        private void UpdatePlayers()
        {
            IReadOnlyList<Player> players = _service.Players;
            string picked = _service.PickedPlayer;
            // Rebuild only when players come or go: removing the item just clicked would close the dropdown.
            string key = string.Join("\n", players.Select(p => p.Id));
            if (key != _playersKey)
            {
                _playersKey = key;
                RebuildPlayers(players);
            }
            foreach (MenuItem item in _playerItems) item.IsChecked = (string)item.Tag == picked;
        }

        private void RebuildPlayers(IReadOnlyList<Player> players)
        {
            foreach (MenuItem item in _playerItems) _root.Items.Remove(item);
            _playerItems.Clear();
            // Only worth showing once there is something to switch to.
            _playersSeparator.Visibility = players.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (players.Count < 2) return;
            int at = _root.Items.IndexOf(_playersSeparator) + 1;
            AddPlayer(at++, "Automatic", null);
            foreach (Player player in players) AddPlayer(at++, player.Name, player.Id);
        }

        private void AddPlayer(int at, string name, string id)
        {
            var item = new MenuItem { Header = name, Tag = id, StaysOpenOnClick = true, Style = _itemStyle };
            if (id == null) item.ToolTip = "Follow whichever player Windows considers current";
            item.Click += (s, e) => _service.Pick(id);
            AutomationProperties.SetAutomationId(item, "NowPlayingPlayer");
            _playerItems.Add(item);
            _root.Items.Insert(at, item);
        }

        // ---------- options ----------

        private MenuItem BuildOptions()
        {
            var options = new MenuItem { Header = "Menu bar options", Style = _itemStyle };
            AddOption(options, "Title and artist", s => s.Text == BarStyle.TitleAndArtist, s => s.Text = BarStyle.TitleAndArtist);
            AddOption(options, "Title only", s => s.Text == BarStyle.Title, s => s.Text = BarStyle.Title);
            AddOption(options, "Artist only", s => s.Text == BarStyle.Artist, s => s.Text = BarStyle.Artist);
            AddOption(options, "Cycle title, artist and album", s => s.Text == BarStyle.Cycle, s => s.Text = BarStyle.Cycle);
            options.Items.Add(new Separator());
            AddOption(options, "Album art", s => s.Icon == BarIcon.AlbumArt, s => s.Icon = BarIcon.AlbumArt);
            AddOption(options, "Music note", s => s.Icon == BarIcon.Note, s => s.Icon = BarIcon.Note);
            AddOption(options, "No icon", s => s.Icon == BarIcon.None, s => s.Icon = BarIcon.None);
            options.Items.Add(new Separator());
            AddOption(options, "Progress line", s => s.ShowProgress, s => s.ShowProgress = !s.ShowProgress);
            AddOption(options, "Hide when paused", s => s.HideWhenPaused, s => s.HideWhenPaused = !s.HideWhenPaused);
            return options;
        }

        private void AddOption(MenuItem parent, string header, Func<NowPlayingSettings, bool> isOn, Action<NowPlayingSettings> change)
        {
            var item = new MenuItem { Header = header, StaysOpenOnClick = true, Style = _itemStyle };
            item.Click += (s, e) => _service.ChangeSettings(change);
            _optionItems.Add(new KeyValuePair<MenuItem, Func<NowPlayingSettings, bool>>(item, isOn));
            parent.Items.Add(item);
        }
    }
}
