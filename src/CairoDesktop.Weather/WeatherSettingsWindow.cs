using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CairoDesktop.Weather
{
    /// <summary>Same look as the Theme and Extension managers: drawn with the current Cairo theme's brushes.</summary>
    internal sealed class WeatherSettingsWindow : Window
    {
        private readonly WeatherService _service;
        private readonly TextBox _search = new TextBox();
        private readonly TextBlock _searchHint = new TextBlock { Text = "Search for a city or town", IsHitTestVisible = false };
        private readonly ListBox _results = new ListBox();
        private readonly TextBlock _subtitle = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Dictionary<UnitMode, Button> _unitButtons = new Dictionary<UnitMode, Button>();
        private readonly Dictionary<BarMode, Button> _barButtons = new Dictionary<BarMode, Button>();
        private ComboBox _speed, _transition, _refresh, _icon, _justify;
        private bool _syncing;
        private readonly StackPanel _cyclePanel = new StackPanel();
        private readonly WrapPanel _places = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        private readonly Button _searchButton;

        public WeatherSettingsWindow(WeatherService service)
        {
            _service = service;

            Title = "Cairo Weather";
            Width = 560;
            Height = 740;
            MinWidth = 460;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            bool dark = !(TryFindResource("EnableDarkMode") is bool b) || b;
            var baseBorder = new Border { Background = dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)) };

            // ---- header ----
            var title = new TextBlock { Text = "Weather", FontSize = 22, FontWeight = FontWeights.SemiBold };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            _subtitle.Opacity = 0.75;
            _subtitle.Margin = new Thickness(0, 2, 0, 0);
            _subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            var headerText = new StackPanel();
            headerText.Children.Add(title);
            headerText.Children.Add(_subtitle);
            var header = new Border { Padding = new Thickness(22, 16, 22, 14), BorderThickness = new Thickness(0, 0, 0, 2), Child = headerText };
            header.SetResourceReference(Border.BackgroundProperty, "MenuBarBackground");
            header.SetResourceReference(Border.BorderBrushProperty, "MenuTopBorderBrush");
            DockPanel.SetDock(header, Dock.Top);

            // ---- footer ----
            var credit = new Button { Content = "Weather data by Open-Meteo.com", Style = (Style)Resources["TmLinkButton"] };
            credit.Click += (s, e) => Open("https://open-meteo.com/");
            var close = new Button { Content = "Done", Style = (Style)Resources["TmAccentButton"], Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            close.Click += (s, e) => Close();
            var footerGrid = new DockPanel();
            DockPanel.SetDock(close, Dock.Right);
            footerGrid.Children.Add(close);
            DockPanel.SetDock(credit, Dock.Left);
            footerGrid.Children.Add(credit);
            footerGrid.Children.Add(new Border());
            var footer = new Border { Padding = new Thickness(22, 12, 22, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = footerGrid };
            footer.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            DockPanel.SetDock(footer, Dock.Bottom);

            // ---- options (units, menu bar, refresh) ----
            var options = new StackPanel { Margin = new Thickness(22, 4, 22, 8) };
            options.Children.Add(new TextBlock { Text = "UNITS", Style = (Style)Resources["TmSectionLabel"] });
            var units = new WrapPanel();
            foreach (var (mode, label) in new[] { (UnitMode.Auto, "Automatic"), (UnitMode.Fahrenheit, "°F, mph"), (UnitMode.Celsius, "°C, km/h") })
            {
                var button = new Button { Content = label };
                button.Click += (s, e) => SetUnits(mode);
                AutomationProperties.SetAutomationId(button, "Units" + mode);
                _unitButtons[mode] = button;
                units.Children.Add(button);
            }
            options.Children.Add(units);

            options.Children.Add(Label("MENU BAR"));
            var bar = new WrapPanel();
            foreach (var (mode, label) in new[] { (BarMode.Temperature, "Temperature"), (BarMode.Conditions, "Conditions"), (BarMode.FeelsLike, "Feels like"), (BarMode.HighLow, "High / low"), (BarMode.Cycle, "Cycle") })
            {
                var button = new Button { Content = label, Margin = new Thickness(0, 0, 6, 6) };
                button.Click += (s, e) => SetBar(mode);
                AutomationProperties.SetAutomationId(button, "Bar" + mode);
                _barButtons[mode] = button;
                bar.Children.Add(button);
            }
            options.Children.Add(bar);
            _icon = Dropdown("IconPosition", new[] { Item("Left of the text", IconPosition.Left), Item("Right of the text", IconPosition.Right), Item("Hidden", IconPosition.Hidden) },
                v => { _service.Settings.Icon = (IconPosition)v; _service.ApplyDisplaySettings(); });
            var iconRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            iconRow.Children.Add(Inline("Icon"));
            iconRow.Children.Add(_icon);
            options.Children.Add(iconRow);

            // Shown only for Cycle: what to rotate through, and how fast.
            var stats = new WrapPanel { Margin = new Thickness(2, 4, 0, 4) };
            foreach (BarStat stat in (BarStat[])Enum.GetValues(typeof(BarStat)))
            {
                if (stat == BarStat.Conditions) continue; // the temperature stat already has the icon
                var check = new CheckBox { Content = BarText.Label(stat), Margin = new Thickness(0, 0, 14, 6), IsChecked = _service.Settings.CycleStats.Contains(stat) };
                check.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
                BarStat st = stat;
                check.Checked += (s, e) => SetCycleStat(st, true);
                check.Unchecked += (s, e) => SetCycleStat(st, false);
                AutomationProperties.SetAutomationId(check, "Cycle" + stat);
                stats.Children.Add(check);
            }
            // Speed and transition: dropdowns (too many choices for a button row).
            _speed = Dropdown("CycleSeconds", new[] { 3, 6, 10, 20 }.Select(sec => Item(sec + " seconds", sec)), v => SetCycleSeconds((int)v));
            _transition = Dropdown("Transition", WeatherSettings.TransitionOrder.Select(t => Item(t == CycleTransition.Drift ? "Drift (default)" : t.ToString(), t, TransitionHint(t))), v => SetTransition((CycleTransition)v));
            var cycleRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            cycleRow.Children.Add(Inline("Every"));
            cycleRow.Children.Add(_speed);
            cycleRow.Children.Add(Inline("Transition"));
            cycleRow.Children.Add(_transition);
            _cyclePanel.Children.Add(stats);
            _cyclePanel.Children.Add(cycleRow);
            var steady = new CheckBox { Content = "Steady width (room for the widest stat, so nothing shifts)", IsChecked = _service.Settings.SteadyWidth, Margin = new Thickness(2, 2, 0, 0) };
            steady.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            steady.Checked += (s, e) => { _service.Settings.SteadyWidth = true; _justify.IsEnabled = true; _service.ApplyDisplaySettings(); };
            steady.Unchecked += (s, e) => { _service.Settings.SteadyWidth = false; _justify.IsEnabled = false; _service.ApplyDisplaySettings(); };
            AutomationProperties.SetAutomationId(steady, "SteadyWidth");
            _cyclePanel.Children.Add(steady);
            _justify = Dropdown("Justify", new[] { Item("Next to the icon", TextJustify.NextToIcon), Item("Left", TextJustify.Left), Item("Center", TextJustify.Center), Item("Right", TextJustify.Right) },
                v => { _service.Settings.Justify = (TextJustify)v; _service.ApplyDisplaySettings(); });
            _justify.IsEnabled = _service.Settings.SteadyWidth;
            var justifyRow = new WrapPanel { Margin = new Thickness(22, 4, 0, 0) };
            justifyRow.Children.Add(Inline("Justify text"));
            justifyRow.Children.Add(_justify);
            _cyclePanel.Children.Add(justifyRow);
            options.Children.Add(_cyclePanel);

            options.Children.Add(Label("REFRESH"));
            _refresh = Dropdown("Refresh", WeatherSettings.RefreshChoices.Select(min => Item(min < 60 ? "Every " + min + " minutes" : "Every hour", min)), v => SetRefresh((int)v));
            _refresh.HorizontalAlignment = HorizontalAlignment.Left;
            _refresh.MinWidth = 180;
            options.Children.Add(_refresh);
            DockPanel.SetDock(options, Dock.Bottom);

            // ---- location search ----
            _search.Style = (Style)Resources["TmTextBox"];
            _searchHint.Margin = new Thickness(11, 0, 0, 0);
            _searchHint.VerticalAlignment = VerticalAlignment.Center;
            _searchHint.Opacity = 0.5;
            _searchHint.SetResourceReference(TextBlock.ForegroundProperty, "SearchResultText");
            _search.TextChanged += (s, e) => _searchHint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var searchHost = new Grid();
            searchHost.Children.Add(_search);
            searchHost.Children.Add(_searchHint);
            _searchButton = new Button { Content = "Search", Style = (Style)Resources["TmAccentButton"], Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
            _searchButton.Click += async (s, e) => await Search();
            var searchRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(_searchButton, Dock.Right);
            searchRow.Children.Add(_searchButton);
            searchRow.Children.Add(searchHost);

            _results.Style = (Style)Resources["TmList"];
            _results.ItemTemplate = (DataTemplate)Resources["RepoTemplate"];
            // handledEventsToo: ListBoxItem marks the click handled, and clicking the already-selected item must still choose it.
            _results.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => Choose(_results.SelectedItem as Place)), true);
            _results.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Choose(_results.SelectedItem as Place); e.Handled = true; } };

            _status.Opacity = 0.8;
            _status.Margin = new Thickness(2, 0, 0, 6);
            var location = new DockPanel { Margin = new Thickness(22, 16, 22, 6) };
            var locLabel = new TextBlock { Text = "LOCATION", Style = (Style)Resources["TmSectionLabel"] };
            DockPanel.SetDock(locLabel, Dock.Top);
            DockPanel.SetDock(searchRow, Dock.Top);
            DockPanel.SetDock(_status, Dock.Top);
            DockPanel.SetDock(_places, Dock.Top);
            location.Children.Add(locLabel);
            location.Children.Add(_places);
            location.Children.Add(searchRow);
            location.Children.Add(_status);
            location.Children.Add(_results);

            var dock = new DockPanel();
            dock.Children.Add(header);
            dock.Children.Add(footer);
            dock.Children.Add(options);
            dock.Children.Add(location);
            var surface = new Border { Child = dock };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            baseBorder.Child = surface;
            Content = baseBorder;

            AutomationProperties.SetAutomationId(this, "WeatherSettingsWindow");
            AutomationProperties.SetAutomationId(_search, "LocationSearch");
            AutomationProperties.SetAutomationId(_searchButton, "SearchButton");
            AutomationProperties.SetAutomationId(_results, "LocationResults");
            AutomationProperties.SetAutomationId(_status, "StatusText");
            AutomationProperties.SetAutomationId(_subtitle, "SubtitleText");
            AutomationProperties.SetAutomationId(_places, "SavedPlaces");

            UpdateSubtitle();
            UpdateUnitButtons();
            UpdateOptionButtons();
            UpdatePlaces();
            _status.Text = _service.Settings.HasLocation ? "Search to change the location." : "Search for your city, then click it.";
            Loaded += (s, e) => _search.Focus();
        }

        private async System.Threading.Tasks.Task Search()
        {
            string q = _search.Text.Trim();
            if (q.Length < 2) { _status.Text = "Type at least 2 letters."; return; }
            _searchButton.IsEnabled = false;
            _status.Text = "Searching...";
            try
            {
                List<Place> places = await _service.Client.SearchAsync(q);
                _results.ItemsSource = places;
                _status.Text = places.Count == 0 ? "No places found for \"" + q + "\"." : "Click a place to use it.";
                if (places.Count > 0) { _results.SelectedIndex = 0; }
            }
            catch (Exception ex)
            {
                _status.Text = "Search failed: " + ex.Message;
            }
            finally { _searchButton.IsEnabled = true; }
        }

        private void Choose(Place p)
        {
            if (p == null) return;
            WeatherSettings s = _service.Settings;
            s.LocationName = p.Name;
            s.LocationDetail = p.Detail;
            s.Latitude = p.Latitude;
            s.Longitude = p.Longitude;
            s.Remember();
            _service.ApplySettings();
            UpdateSubtitle();
            UpdatePlaces();
            _status.Text = "Using " + p.Name + ". The menu bar updates in a moment.";
        }

        private void SetUnits(UnitMode mode)
        {
            if (_service.Settings.Units == mode) return;
            _service.Settings.Units = mode;
            UpdateUnitButtons();
            _service.ApplySettings();
        }

        private void SetBar(BarMode mode)
        {
            _service.Settings.Bar = mode;
            UpdateOptionButtons();
            _service.ApplyDisplaySettings();
        }

        private void SetCycleStat(BarStat stat, bool on)
        {
            List<BarStat> list = _service.Settings.CycleStats;
            list.Remove(stat);
            if (on)
            {
                // Keep the on-screen order no matter the click order.
                list.Add(stat);
                list.Sort();
            }
            _service.ApplyDisplaySettings();
        }

        private void SetCycleSeconds(int seconds)
        {
            _service.Settings.CycleSeconds = seconds;
            UpdateOptionButtons();
            _service.ApplyDisplaySettings();
        }

        private void SetTransition(CycleTransition t)
        {
            _service.Settings.Transition = t;
            UpdateOptionButtons();
            _service.ApplyDisplaySettings();
            _service.PreviewTransition(); // play it once in the menu bar right away
        }

        private static string TransitionHint(CycleTransition t)
        {
            switch (t)
            {
                case CycleTransition.Drift: return "Default: fades out drifting up, fades in rising into place";
                case CycleTransition.Fade: return "A plain crossfade";
                case CycleTransition.Slide: return "Slides out to the left, in from the right";
                case CycleTransition.Roll: return "Rolls up like a ticker";
                case CycleTransition.Flip: return "Flips over like a card";
                case CycleTransition.Blur: return "Blurs out and sharpens back in";
                default: return "Switches instantly";
            }
        }

        private void SetRefresh(int minutes)
        {
            _service.Settings.RefreshMinutes = minutes;
            UpdateOptionButtons();
            _service.ApplyRefreshInterval();
        }

        private void UpdateOptionButtons()
        {
            WeatherSettings s = _service.Settings;
            foreach (var kv in _barButtons) kv.Value.Style = Pick(kv.Key == s.Bar);
            _syncing = true;
            Select(_speed, s.CycleSeconds);
            Select(_transition, s.Transition);
            Select(_refresh, s.RefreshMinutes);
            Select(_icon, s.Icon);
            Select(_justify, s.Justify);
            _syncing = false;
            _cyclePanel.Visibility = s.Bar == BarMode.Cycle ? Visibility.Visible : Visibility.Collapsed;
        }

        private ComboBox Dropdown(string id, IEnumerable<ComboBoxItem> items, Action<object> changed)
        {
            var box = new ComboBox { Style = (Style)Resources["TmComboBox"], Margin = new Thickness(0, 0, 14, 6), VerticalAlignment = VerticalAlignment.Center };
            foreach (ComboBoxItem item in items) box.Items.Add(item);
            box.SelectionChanged += (s, e) =>
            {
                if (!_syncing && box.SelectedItem is ComboBoxItem item) changed(item.Tag);
            };
            AutomationProperties.SetAutomationId(box, id);
            return box;
        }

        private static ComboBoxItem Item(string text, object value, string hint = null)
        {
            var item = new ComboBoxItem { Content = text, Tag = value, ToolTip = hint };
            AutomationProperties.SetName(item, text);
            return item;
        }

        private static void Select(ComboBox box, object value)
        {
            ComboBoxItem match = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, value));
            // A hand-edited value that isn't in the list: show nothing selected rather than lie.
            box.SelectedItem = match;
        }

        private static TextBlock Inline(string text) =>
            new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 6), Opacity = 0.8 };

        private Style Pick(bool selected) => (Style)Resources[selected ? "TmAccentButton" : "TmButton"];

        private TextBlock Label(string text) =>
            new TextBlock { Text = text, Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(2, 14, 0, 8) };

        /// <summary>Saved places as buttons: click to switch, × to forget.</summary>
        private void UpdatePlaces()
        {
            _places.Children.Clear();
            WeatherSettings s = _service.Settings;
            _places.Visibility = s.Places.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (s.Places.Count < 2) return;
            foreach (SavedPlace p in s.Places.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                SavedPlace place = p;
                bool current = s.IsCurrent(p);
                var use = new Button { Content = p.Name, Style = Pick(current), Margin = new Thickness(0, 0, 0, 6), ToolTip = p.Detail };
                use.Click += (sender, e) => { _service.Use(place); UpdateSubtitle(); UpdatePlaces(); _status.Text = "Using " + place.Name + "."; };
                AutomationProperties.SetAutomationId(use, "Place");
                var forget = new Button { Content = "×", Style = (Style)Resources["TmLinkButton"], Margin = new Thickness(0, 0, 8, 6), ToolTip = "Forget " + p.Name, IsEnabled = !current };
                forget.Click += (sender, e) => { s.Places.Remove(place); _service.ApplyDisplaySettings(); UpdatePlaces(); };
                var pair = new StackPanel { Orientation = Orientation.Horizontal };
                pair.Children.Add(use);
                pair.Children.Add(forget);
                _places.Children.Add(pair);
            }
        }

        private void UpdateUnitButtons()
        {
            foreach (var kv in _unitButtons)
                kv.Value.Style = (Style)Resources[kv.Key == _service.Settings.Units ? "TmAccentButton" : "TmButton"];
            string auto = _service.Settings.Units == UnitMode.Auto ? (_service.Settings.UseFahrenheit ? "Automatic (°F)" : "Automatic (°C)") : "Automatic";
            _unitButtons[UnitMode.Auto].Content = auto;
        }

        private void UpdateSubtitle()
        {
            WeatherSettings s = _service.Settings;
            _subtitle.Text = s.HasLocation
                ? s.LocationName + (string.IsNullOrEmpty(s.LocationDetail) ? "" : ", " + s.LocationDetail)
                : "No location set";
        }

        private static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
