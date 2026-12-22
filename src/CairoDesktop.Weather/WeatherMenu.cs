using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace CairoDesktop.Weather
{
    /// <summary>The menu bar item: icon + temperature, with a forecast card in its dropdown.</summary>
    internal sealed class WeatherMenu : UserControl
    {
        private const double CardWidth = 320;

        private readonly WeatherService _service;
        private readonly Action _showSettings;
        private readonly MenuItem _root = new MenuItem();
        private readonly ContentControl _headerIcon = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _headerText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        private readonly MenuItem _card = new MenuItem { StaysOpenOnClick = true };
        private readonly MenuItem _refresh = new MenuItem { Header = "Refresh" };
        private readonly MenuItem _settings = new MenuItem { Header = "Weather settings..." };
        private readonly Separator _placesSeparator = new Separator();
        private readonly List<MenuItem> _placeItems = new List<MenuItem>();
        private readonly DispatcherTimer _cycle = new DispatcherTimer(DispatcherPriority.Background);
        private List<string> _cycleTexts = new List<string>();
        private int _cycleIndex;
        private bool _subscribed;

        public WeatherMenu(WeatherService service, Action showSettings)
        {
            _service = service;
            _showSettings = showSettings;

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;

            var header = _header;
            _iconClip.Child = _headerIcon;
            header.Children.Add(_iconClip);
            var iconTransforms = new TransformGroup();
            iconTransforms.Children.Add(_iconScale);
            iconTransforms.Children.Add(_iconSlide);
            _headerIcon.RenderTransform = iconTransforms;
            _headerIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            // The clip box keeps Roll and Slide inside the bar; the other styles leave it open.
            _clip.Child = _headerText;
            header.Children.Add(_clip);
            var transforms = new TransformGroup();
            transforms.Children.Add(_scale);
            transforms.Children.Add(_slide);
            _headerText.RenderTransform = transforms;
            _headerText.RenderTransformOrigin = new Point(0.5, 0.5);
            _headerText.TextTrimming = TextTrimming.None;
            _root.Header = header;
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            var template = new ControlTemplate(typeof(MenuItem));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            template.VisualTree = presenter;
            _card.Template = template;

            Style itemStyle = TryFindResource(typeof(MenuItem)) as Style;
            _refresh.Style = itemStyle;
            _settings.Style = itemStyle;
            _refresh.StaysOpenOnClick = true;
            _refresh.Click += async (s, e) => await _service.RefreshAsync();
            _settings.Click += (s, e) => _showSettings();

            _root.Items.Add(_card);
            _root.Items.Add(_placesSeparator);
            _root.Items.Add(new Separator());
            _root.Items.Add(_refresh);
            _root.Items.Add(_settings);
            _root.SubmenuOpened += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) BuildCard(); };
            menu.Items.Add(_root);
            Content = menu;

            AutomationProperties.SetAutomationId(_root, "WeatherMenuItem");
            AutomationProperties.SetAutomationId(_card, "WeatherCard");
            AutomationProperties.SetAutomationId(_settings, "WeatherSettingsMenuItem");

            _cycle.Tick += (s, e) => NextCycle();
            _preview = (s, e) => NextCycle(force: true);

            Loaded += (s, e) => Subscribe(true);
            Unloaded += (s, e) => Subscribe(false);
            Subscribe(true);
        }

        private void Subscribe(bool on)
        {
            if (on == _subscribed) return;
            _subscribed = on;
            if (on) { _service.Changed += OnChanged; _service.TransitionPreview += _preview; UpdateHeader(); BuildCard(); BuildPlaces(); }
            else { _service.Changed -= OnChanged; _service.TransitionPreview -= _preview; _cycle.Stop(); }
        }

        private void OnChanged(object sender, EventArgs e)
        {
            UpdateHeader();
            BuildCard();
            BuildPlaces();
        }

        // ---------- saved places (switch from the dropdown) ----------

        private void BuildPlaces()
        {
            foreach (MenuItem item in _placeItems) _root.Items.Remove(item);
            _placeItems.Clear();
            List<SavedPlace> places = _service.Settings.Places;
            // Only worth showing once there is something to switch to.
            _placesSeparator.Visibility = places.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (places.Count < 2) return;
            Style itemStyle = TryFindResource(typeof(MenuItem)) as Style;
            int at = _root.Items.IndexOf(_placesSeparator) + 1;
            foreach (SavedPlace p in places.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new MenuItem
                {
                    Header = p.Name,
                    ToolTip = string.IsNullOrEmpty(p.Detail) ? null : p.Detail,
                    IsCheckable = false,
                    IsChecked = _service.Settings.IsCurrent(p),
                    Style = itemStyle,
                };
                SavedPlace place = p;
                item.Click += (s, e) => _service.Use(place);
                AutomationProperties.SetAutomationId(item, "WeatherPlace");
                _placeItems.Add(item);
                _root.Items.Insert(at++, item);
            }
        }

        // ---------- menu bar header ----------

        private void UpdateHeader()
        {
            UpdateHeaderCore();
            // Expose what the bar shows to UI Automation (screen readers, tests).
            AutomationProperties.SetName(_root, _headerText.Text);
            AutomationProperties.SetHelpText(_root, _root.ToolTip as string ?? "");
        }

        private void NextCycle(bool force = false)
        {
            // Hold still while the user is looking at it or the dropdown is open (a preview from settings always plays).
            if (_cycleTexts.Count < 2 || _root.IsSubmenuOpen || (!force && _root.IsMouseOver)) return;
            _cycleIndex = (_cycleIndex + 1) % _cycleTexts.Count;
            string next = _cycleTexts[_cycleIndex];
            AutomationProperties.SetName(_root, next);
            Transition(next);
            if (force && _cycle.IsEnabled) { _cycle.Stop(); _cycle.Start(); } // full interval before the next one
        }

        private readonly Border _clip = new Border();
        // The icon's own copies, used when "Animate the icon too" is on (it has its own clip box for Slide/Roll).
        private readonly Border _iconClip = new Border { VerticalAlignment = VerticalAlignment.Center };
        private readonly TranslateTransform _iconSlide = new TranslateTransform();
        private readonly ScaleTransform _iconScale = new ScaleTransform();
        private readonly BlurEffect _iconBlur = new BlurEffect { Radius = 0, KernelType = KernelType.Gaussian };
        private readonly StackPanel _header = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly ScaleTransform _scale = new ScaleTransform();
        private readonly BlurEffect _blur = new BlurEffect { Radius = 0, KernelType = KernelType.Gaussian };
        private readonly EventHandler _preview;
        private int _transition;

        /// <summary>Timing and motion for one transition style: the old text animates out, then the new text animates in.</summary>
        private sealed class Motion
        {
            public Duration Out, In;
            public double OutOpacity;              // how far the old text fades
            public double X, Y;                    // old text leaves by (-X, -Y); new text arrives from (X, Y)
            public double ScaleY = 1;              // squash to this (Flip)
            public double Blur;                    // blur radius at the midpoint
            public bool Clip;
            public IEasingFunction EaseIn, EaseOut;
        }

        private Motion MotionFor(CycleTransition t)
        {
            var cubicIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var cubicOut = new CubicEase { EasingMode = EasingMode.EaseOut };
            switch (t)
            {
                case CycleTransition.Fade:
                    return new Motion { Out = Ms(320), In = Ms(420), EaseIn = new SineEase { EasingMode = EasingMode.EaseInOut }, EaseOut = new SineEase { EasingMode = EasingMode.EaseInOut } };
                case CycleTransition.Slide:
                    return new Motion { Out = Ms(240), In = Ms(380), X = 12, Clip = true, EaseIn = cubicIn, EaseOut = cubicOut };
                case CycleTransition.Roll:
                    // A full text height, clipped: the old line rolls out the top as the new one rolls up from below.
                    return new Motion { Out = Ms(220), In = Ms(340), OutOpacity = 0.4, Y = Math.Max(12, _headerText.ActualHeight), Clip = true, EaseIn = cubicIn, EaseOut = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 } };
                case CycleTransition.Flip:
                    return new Motion { Out = Ms(170), In = Ms(260), OutOpacity = 0.5, ScaleY = 0, EaseIn = new QuadraticEase { EasingMode = EasingMode.EaseIn }, EaseOut = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                case CycleTransition.Blur:
                    return new Motion { Out = Ms(300), In = Ms(440), Blur = 6, EaseIn = new SineEase { EasingMode = EasingMode.EaseIn }, EaseOut = new SineEase { EasingMode = EasingMode.EaseOut } };
                default: // Drift
                    return new Motion { Out = Ms(260), In = Ms(420), Y = 4, EaseIn = cubicIn, EaseOut = cubicOut };
            }
        }

        private readonly Random _random = new Random();
        private CycleTransition _lastRandom = CycleTransition.None;

        private static Duration Ms(int ms) => TimeSpan.FromMilliseconds(ms);

        private void Transition(string next)
        {
            ResetTransition();
            CycleTransition style = _service.Settings.Transition;
            if (style == CycleTransition.Random) style = _lastRandom = WeatherSettings.PickRandom(_random, _lastRandom);
            if (style == CycleTransition.None) { _headerText.Text = next; return; }

            int id = ++_transition;
            Motion m = MotionFor(style);
            bool icon = _service.Settings.AnimateIcon && _iconClip.Visibility == Visibility.Visible;
            _clip.ClipToBounds = m.Clip;
            if (m.Blur > 0) _headerText.Effect = _blur;
            if (icon)
            {
                _iconClip.ClipToBounds = m.Clip;
                if (m.Blur > 0) _headerIcon.Effect = _iconBlur;
                // Icon motion is scaled to its own size so Roll moves it by one icon height, not one line.
                double ky = m.Y > 4 ? Math.Max(12, _headerIcon.ActualHeight) / m.Y : 1;
                AnimateIcon(m, ky, m.Out, m.In, 1); // the icon is never dimmed
            }
            var resize = new CubicEase { EasingMode = EasingMode.EaseInOut };

            // Resize only while the wider text is out of sight, so nothing visible is ever clipped:
            // growing happens during the out half (old text sits in a roomier box), shrinking during the in half.
            double from = _headerText.ActualWidth, to = MeasureText(next);
            bool grows = to > from;
            if (grows) _headerText.BeginAnimation(WidthProperty, new DoubleAnimation(from, to, m.Out) { EasingFunction = resize });

            // ---- out ----
            var fade = new DoubleAnimation(m.OutOpacity, m.Out) { EasingFunction = m.EaseIn };
            fade.Completed += (s, e) =>
            {
                if (id != _transition) return;
                _headerText.Text = next;
                if (!grows) _headerText.BeginAnimation(WidthProperty, new DoubleAnimation(from, to, m.In) { EasingFunction = resize });

                // ---- in ----
                var fadeIn = new DoubleAnimation(m.OutOpacity, TargetOpacity(), m.In) { EasingFunction = m.EaseOut };
                fadeIn.Completed += (s2, e2) => { if (id == _transition) ResetTransition(); };
                Animate(_slide, TranslateTransform.XProperty, m.X, 0, m.In, m.EaseOut, m.X != 0);
                Animate(_slide, TranslateTransform.YProperty, m.Y, 0, m.In, m.EaseOut, m.Y != 0);
                Animate(_scale, ScaleTransform.ScaleYProperty, m.ScaleY, 1, m.In, m.EaseOut, m.ScaleY != 1);
                Animate(_blur, BlurEffect.RadiusProperty, m.Blur, 0, m.In, m.EaseOut, m.Blur > 0);
                _headerText.BeginAnimation(OpacityProperty, fadeIn);
            };
            Animate(_slide, TranslateTransform.XProperty, 0, -m.X, m.Out, m.EaseIn, m.X != 0);
            Animate(_slide, TranslateTransform.YProperty, 0, -m.Y, m.Out, m.EaseIn, m.Y != 0);
            Animate(_scale, ScaleTransform.ScaleYProperty, 1, m.ScaleY, m.Out, m.EaseIn, m.ScaleY != 1);
            Animate(_blur, BlurEffect.RadiusProperty, 0, m.Blur, m.Out, m.EaseIn, m.Blur > 0);
            _headerText.BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>Plays the same motion on the icon (own animations, so the text's Completed handlers fire once).</summary>
        private void AnimateIcon(Motion m, double ky, Duration outTime, Duration inTime, double opacity)
        {
            int id = _transition;
            var fade = new DoubleAnimation(m.OutOpacity, outTime) { EasingFunction = m.EaseIn };
            fade.Completed += (s, e) =>
            {
                if (id != _transition) return;
                Animate(_iconSlide, TranslateTransform.XProperty, m.X, 0, inTime, m.EaseOut, m.X != 0);
                Animate(_iconSlide, TranslateTransform.YProperty, m.Y * ky, 0, inTime, m.EaseOut, m.Y != 0);
                Animate(_iconScale, ScaleTransform.ScaleYProperty, m.ScaleY, 1, inTime, m.EaseOut, m.ScaleY != 1);
                Animate(_iconBlur, BlurEffect.RadiusProperty, m.Blur, 0, inTime, m.EaseOut, m.Blur > 0);
                _headerIcon.BeginAnimation(OpacityProperty, new DoubleAnimation(m.OutOpacity, opacity, inTime) { EasingFunction = m.EaseOut });
            };
            Animate(_iconSlide, TranslateTransform.XProperty, 0, -m.X, outTime, m.EaseIn, m.X != 0);
            Animate(_iconSlide, TranslateTransform.YProperty, 0, -m.Y * ky, outTime, m.EaseIn, m.Y != 0);
            Animate(_iconScale, ScaleTransform.ScaleYProperty, 1, m.ScaleY, outTime, m.EaseIn, m.ScaleY != 1);
            Animate(_iconBlur, BlurEffect.RadiusProperty, 0, m.Blur, outTime, m.EaseIn, m.Blur > 0);
            _headerIcon.BeginAnimation(OpacityProperty, fade);
        }

        private static void Animate(Animatable target, DependencyProperty dp, double from, double to, Duration d, IEasingFunction ease, bool when)
        {
            if (when) target.BeginAnimation(dp, new DoubleAnimation(from, to, d) { EasingFunction = ease });
        }

        private double MeasureText(string s)
        {
            var probe = new TextBlock
            {
                Text = s,
                FontFamily = _headerText.FontFamily,
                FontSize = _headerText.FontSize,
                FontWeight = _headerText.FontWeight,
                FontStyle = _headerText.FontStyle,
                FontStretch = _headerText.FontStretch,
                Padding = _headerText.Padding,
            };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return probe.DesiredSize.Width;
        }

        /// <summary>Stops any transition and leaves the text at rest (natural width, in place).</summary>
        private void ResetTransition()
        {
            _transition++;
            _headerText.BeginAnimation(WidthProperty, null);
            _headerText.Width = double.NaN;
            _headerText.BeginAnimation(OpacityProperty, null);
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
            _slide.X = _slide.Y = 0;
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _scale.ScaleY = 1;
            _blur.BeginAnimation(BlurEffect.RadiusProperty, null);
            _blur.Radius = 0;
            _headerText.Effect = null;
            _clip.ClipToBounds = false;
            _headerIcon.BeginAnimation(OpacityProperty, null);
            _iconSlide.BeginAnimation(TranslateTransform.XProperty, null);
            _iconSlide.BeginAnimation(TranslateTransform.YProperty, null);
            _iconSlide.X = _iconSlide.Y = 0;
            _iconScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _iconScale.ScaleY = 1;
            _iconBlur.BeginAnimation(BlurEffect.RadiusProperty, null);
            _iconBlur.Radius = 0;
            _headerIcon.Effect = null;
            _iconClip.ClipToBounds = false;
        }

        private double TargetOpacity() => _service.State == WeatherState.Error ? 0.6 : 1;

        private void UpdateHeaderCore()
        {
            Forecast f = _service.Forecast;
            ResetTransition();
            ApplyLayout();
            _headerText.Opacity = 1;
            if (f == null || _service.State == WeatherState.NoLocation) _cycle.Stop();
            switch (_service.State)
            {
                case WeatherState.NoLocation:
                    _headerIcon.Content = WeatherIcons.Create(IconKind.PartlyDay, 15);
                    _headerText.Text = "Weather";
                    _root.ToolTip = "Choose a location in Weather settings";
                    return;
                case WeatherState.Loading when f == null:
                    _headerIcon.Content = WeatherIcons.Create(IconKind.Cloud, 15);
                    _headerText.Text = "--°";
                    _root.ToolTip = "Loading weather for " + _service.Settings.LocationName + "...";
                    return;
                case WeatherState.Error when f == null:
                    _headerIcon.Content = WeatherIcons.Create(IconKind.Cloud, 15);
                    _headerText.Text = "--°";
                    _root.ToolTip = _service.Error;
                    return;
            }
            string desc = WeatherCodes.Describe(f.Code);
            _headerIcon.Content = WeatherIcons.Create(WeatherCodes.Icon(f.Code, f.IsDay), 15);
            WeatherSettings settings = _service.Settings;
            if (settings.Bar == BarMode.Cycle)
            {
                List<string> texts = BarText.Cycle(settings.CycleStats, f);
                if (!texts.SequenceEqual(_cycleTexts)) { _cycleTexts = texts; if (_cycleIndex >= texts.Count) _cycleIndex = 0; }
                _headerText.Text = _cycleTexts[_cycleIndex];
                ApplyLayout();
                _cycle.Interval = TimeSpan.FromSeconds(settings.CycleSeconds);
                if (_cycleTexts.Count > 1) { if (!_cycle.IsEnabled) _cycle.Start(); }
                else _cycle.Stop();
            }
            else
            {
                _cycle.Stop();
                _headerText.Text = BarText.For(settings.Bar, f);
            }
            _headerText.Opacity = TargetOpacity(); // dimmed = stale
            _root.ToolTip = _service.Settings.LocationName + ": " + desc + ", " + Format.Temp(f.Temperature) + f.TempUnit.TrimStart('°');
        }

        /// <summary>Icon side. The item grows to the left, so with the icon on the right it stays pinned while the text changes width.</summary>
        private void ApplyLayout()
        {
            IconPosition pos = _service.Settings.Icon;
            _iconClip.Visibility = pos == IconPosition.Hidden ? Visibility.Collapsed : Visibility.Visible;
            bool right = pos == IconPosition.Right;
            if ((_header.Children.IndexOf(_iconClip) == 0) == right)
            {
                _header.Children.Remove(_iconClip);
                _header.Children.Insert(right ? 1 : 0, _iconClip);
            }
            _iconClip.Margin = right ? new Thickness(5, 0, 0, 0) : new Thickness(0, 0, 5, 0);
            // The text hugs the icon (centered when there is none).
            _headerText.HorizontalAlignment = pos == IconPosition.Hidden ? HorizontalAlignment.Center : right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            // Align the letters the same way, so the text doesn't slide while its box resizes mid-transition.
            HorizontalAlignment h = _headerText.HorizontalAlignment;
            _headerText.TextAlignment = h == HorizontalAlignment.Right ? TextAlignment.Right : h == HorizontalAlignment.Center ? TextAlignment.Center : TextAlignment.Left;
        }

        // ---------- dropdown card ----------

        private void BuildCard()
        {
            var card = new StackPanel { Width = CardWidth, Margin = new Thickness(14, 10, 14, 8) };
            card.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            Forecast f = _service.Forecast;

            if (_service.State == WeatherState.NoLocation)
            {
                card.Children.Add(Text("No location set", 15, FontWeights.SemiBold));
                card.Children.Add(Faint("Open Weather settings and search for your city.", 0, 4, 0, 6, wrap: true));
                _card.Header = card;
                _refresh.IsEnabled = false;
                return;
            }
            _refresh.IsEnabled = true;

            if (f == null)
            {
                card.Children.Add(Text(_service.Settings.LocationName, 15, FontWeights.SemiBold));
                card.Children.Add(Faint(_service.State == WeatherState.Error ? _service.Error : "Loading forecast...", 0, 4, 0, 6, wrap: true));
                _card.Header = card;
                return;
            }

            // Location + freshness
            var top = new DockPanel();
            var updated = Faint(_service.State == WeatherState.Error ? "Offline · " + Format.Ago(f.FetchedAt) : "Updated " + Format.Ago(f.FetchedAt));
            updated.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(updated, Dock.Right);
            top.Children.Add(updated);
            top.Children.Add(new TextBlock { Text = _service.Settings.LocationName, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            card.Children.Add(top);

            // Current conditions
            DayPoint today = BarText.Today(f);
            var now = new Grid { Margin = new Thickness(0, 10, 0, 6) };
            now.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            now.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            now.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bigIcon = WeatherIcons.Create(WeatherCodes.Icon(f.Code, f.IsDay), 46, 1.6);
            bigIcon.VerticalAlignment = VerticalAlignment.Center;
            now.Children.Add(bigIcon);
            var bigTemp = new TextBlock { Text = Format.Temp(f.Temperature), FontSize = 40, FontWeight = FontWeights.Light, Margin = new Thickness(10, -4, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(bigTemp, 1);
            now.Children.Add(bigTemp);
            var nowText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nowText.Children.Add(Text(WeatherCodes.Describe(f.Code), 13, FontWeights.SemiBold));
            nowText.Children.Add(Faint("Feels like " + Format.Temp(f.FeelsLike)));
            if (today != null) nowText.Children.Add(Faint("H " + Format.Temp(today.High) + "   L " + Format.Temp(today.Low)));
            Grid.SetColumn(nowText, 2);
            now.Children.Add(nowText);
            card.Children.Add(now);

            // Detail chips
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            chips.Children.Add(Chip("Humidity", Math.Round(f.Humidity) + "%"));
            chips.Children.Add(Chip("Wind", Format.Wind(f)));
            if (today?.PrecipChance != null) chips.Children.Add(Chip("Rain", today.PrecipChance + "%"));
            double? uv = f.IsDay ? f.UvIndex : today?.UvMax;
            if (uv != null) chips.Children.Add(Chip(f.IsDay ? "UV" : "UV max", BarText.Uv(uv.Value) + " " + BarText.UvLevel(uv.Value)));
            if (f.AirQuality != null) chips.Children.Add(Chip("AQI", f.AirQuality + " " + BarText.AqiLevel(f.AirQuality.Value)));
            if (BarText.Pressure(f) is string pressure) chips.Children.Add(Chip("Pressure", pressure));
            if (BarText.Visibility(f) is string vis) chips.Children.Add(Chip("Visibility", vis));
            card.Children.Add(chips);

            // Next hours (every 2 hours, 6 columns)
            DateTime from = new DateTime(f.Time.Year, f.Time.Month, f.Time.Day, f.Time.Hour, 0, 0);
            var hours = f.Hours.Where(h => h.Time > from).Where((h, i) => i % 2 == 0).Take(6).ToList();
            if (hours.Count > 0)
            {
                card.Children.Add(Section("NEXT HOURS"));
                var strip = new UniformGrid { Rows = 1, Columns = hours.Count };
                foreach (HourPoint h in hours)
                {
                    var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    col.Children.Add(Faint(Format.Hour(h.Time), center: true));
                    var icon = WeatherIcons.Create(WeatherCodes.Icon(h.Code, h.IsDay), 20, 1.8);
                    icon.Margin = new Thickness(0, 4, 0, 3);
                    col.Children.Add(icon);
                    col.Children.Add(new TextBlock { Text = Format.Temp(h.Temperature), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
                    var pop = Faint(h.PrecipChance >= 20 ? h.PrecipChance + "%" : " ", center: true);
                    pop.FontSize = 10;
                    col.Children.Add(pop);
                    strip.Children.Add(col);
                }
                card.Children.Add(strip);
            }

            // 7 days, with a temperature range bar scaled to the week
            if (f.Days.Count > 0)
            {
                card.Children.Add(Section("7 DAYS"));
                double min = f.Days.Min(d => d.Low), max = f.Days.Max(d => d.High), span = Math.Max(1, max - min);
                foreach (DayPoint d in f.Days.Take(7))
                {
                    var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                    row.ToolTip = WeatherCodes.Describe(d.Code);

                    var name = new TextBlock { Text = Format.Day(d.Date, f.Time), VerticalAlignment = VerticalAlignment.Center, FontWeight = d.Date == f.Time.Date ? FontWeights.SemiBold : FontWeights.Normal };
                    row.Children.Add(name);
                    var icon = WeatherIcons.Create(WeatherCodes.Icon(d.Code, true), 18, 1.8);
                    icon.HorizontalAlignment = HorizontalAlignment.Left;
                    Grid.SetColumn(icon, 1);
                    row.Children.Add(icon);
                    var pop = Faint(d.PrecipChance >= 20 ? d.PrecipChance + "%" : "");
                    pop.FontSize = 11;
                    pop.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(pop, 2);
                    row.Children.Add(pop);
                    var lo = Faint(Format.Temp(d.Low));
                    lo.TextAlignment = TextAlignment.Right;
                    lo.Margin = new Thickness(0, 0, 8, 0);
                    lo.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(lo, 3);
                    row.Children.Add(lo);
                    var bar = RangeBar((d.Low - min) / span, (d.High - min) / span);
                    Grid.SetColumn(bar, 4);
                    row.Children.Add(bar);
                    var hi = new TextBlock { Text = Format.Temp(d.High), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(hi, 5);
                    row.Children.Add(hi);
                    card.Children.Add(row);
                }
            }

            // Sun + attribution
            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var credit = Faint("Open-Meteo.com");
            credit.FontSize = 10;
            DockPanel.SetDock(credit, Dock.Right);
            foot.Children.Add(credit);
            if (today?.Sunrise != null && today.Sunset != null)
            {
                var sun = Faint("Sunrise " + Format.Time(today.Sunrise.Value) + "  ·  Sunset " + Format.Time(today.Sunset.Value));
                sun.FontSize = 11;
                foot.Children.Add(sun);
            }
            card.Children.Add(foot);

            _card.Header = card;
        }

        private static FrameworkElement RangeBar(double from, double to)
        {
            var grid = new Grid { Height = 5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var track = new Border { CornerRadius = new CornerRadius(2.5), Opacity = 0.18 };
            track.SetResourceReference(Border.BackgroundProperty, "MenuItemForeground");
            grid.Children.Add(track);
            var fill = new Border { CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.85 };
            fill.SetResourceReference(Border.BackgroundProperty, "MenuItemForeground");
            grid.Children.Add(fill);
            grid.SizeChanged += (s, e) =>
            {
                double w = e.NewSize.Width;
                fill.Margin = new Thickness(Math.Max(0, from) * w, 0, 0, 0);
                fill.Width = Math.Max(5, (to - from) * w);
            };
            return grid;
        }

        private static TextBlock Text(string s, double size, FontWeight weight) =>
            new TextBlock { Text = s, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

        private static TextBlock Faint(string s, double l = 0, double t = 0, double r = 0, double b = 0, bool wrap = false, bool center = false) =>
            new TextBlock
            {
                Text = s,
                Opacity = 0.65,
                Margin = new Thickness(l, t, r, b),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
            };

        private static TextBlock Section(string s) =>
            new TextBlock { Text = s, FontSize = 10, FontWeight = FontWeights.SemiBold, Opacity = 0.55, Margin = new Thickness(0, 12, 0, 6) };

        private static FrameworkElement Chip(string label, string value)
        {
            var text = new TextBlock { FontSize = 11 };
            text.Inlines.Add(new Run(label + " ") { });
            text.Inlines.Add(new Run(value) { FontWeight = FontWeights.SemiBold });
            var b = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 0, 6, 4), BorderThickness = new Thickness(1), Child = text };
            b.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            return b;
        }
    }
}
