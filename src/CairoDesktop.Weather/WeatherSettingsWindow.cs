using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        private readonly CheckBox _showConditions = new CheckBox { Content = "Show conditions next to the temperature" };
        private readonly Button _searchButton;

        public WeatherSettingsWindow(WeatherService service)
        {
            _service = service;

            Title = "Cairo Weather";
            Width = 560;
            Height = 560;
            MinWidth = 460;
            MinHeight = 440;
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

            // ---- options (units + menu bar) ----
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
            options.Children.Add(new TextBlock { Text = "MENU BAR", Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(2, 16, 0, 8) });
            _showConditions.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            _showConditions.IsChecked = _service.Settings.ShowConditions;
            _showConditions.Checked += (s, e) => SetShowConditions(true);
            _showConditions.Unchecked += (s, e) => SetShowConditions(false);
            options.Children.Add(_showConditions);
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
            location.Children.Add(locLabel);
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
            AutomationProperties.SetAutomationId(_showConditions, "ShowConditions");

            UpdateSubtitle();
            UpdateUnitButtons();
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
            _service.ApplySettings();
            UpdateSubtitle();
            _status.Text = "Using " + p.Name + ". The menu bar updates in a moment.";
        }

        private void SetUnits(UnitMode mode)
        {
            if (_service.Settings.Units == mode) return;
            _service.Settings.Units = mode;
            UpdateUnitButtons();
            _service.ApplySettings();
        }

        private void SetShowConditions(bool on)
        {
            _service.Settings.ShowConditions = on;
            _service.ApplyDisplaySettings();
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
