using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CairoDesktop.WallpaperOfTheDay
{
    /// <summary>Same look as the Theme and Extension managers: drawn with the current Cairo theme's brushes.</summary>
    internal sealed class WallpaperSettingsWindow : Window
    {
        private readonly WallpaperService _service;
        private readonly TextBlock _subtitle = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Image _preview = new Image { Stretch = Stretch.UniformToFill };
        private readonly Dictionary<WallpaperSource, Button> _sourceButtons = new Dictionary<WallpaperSource, Button>();
        private readonly Dictionary<FitStyle, Button> _styleButtons = new Dictionary<FitStyle, Button>();
        private readonly CheckBox _enabled = new CheckBox { Content = "Change my wallpaper every day" };
        private readonly CheckBox _windows = new CheckBox { Content = "Also set it as the Windows wallpaper (shows when Cairo isn't your shell)" };
        private readonly CheckBox _uhd = new CheckBox { Content = "Bing: download Ultra HD (4K) pictures" };
        private readonly Button _credit;

        public WallpaperSettingsWindow(WallpaperService service)
        {
            _service = service;

            Title = "Wallpaper of the Day";
            Width = 580;
            Height = 640;
            MinWidth = 480;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            bool dark = !(TryFindResource("EnableDarkMode") is bool b) || b;
            var baseBorder = new Border { Background = dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)) };

            // ---- header ----
            var title = new TextBlock { Text = "Wallpaper of the Day", FontSize = 22, FontWeight = FontWeights.SemiBold };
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
            _credit = new Button { Style = (Style)Resources["TmLinkButton"] };
            _credit.Click += (s, e) => WallpaperMenu.Open(_service.Current?.InfoUrl);
            var close = new Button { Content = "Done", Style = (Style)Resources["TmAccentButton"], Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            close.Click += (s, e) => Close();
            var footerGrid = new DockPanel();
            DockPanel.SetDock(close, Dock.Right);
            footerGrid.Children.Add(close);
            DockPanel.SetDock(_credit, Dock.Left);
            footerGrid.Children.Add(_credit);
            footerGrid.Children.Add(new Border());
            var footer = new Border { Padding = new Thickness(22, 12, 22, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = footerGrid };
            footer.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            DockPanel.SetDock(footer, Dock.Bottom);

            // ---- body ----
            var body = new StackPanel { Margin = new Thickness(22, 14, 22, 8) };

            var frame = new Border { CornerRadius = new CornerRadius(8), Height = 200, ClipToBounds = true, Child = _preview, BorderThickness = new Thickness(1) };
            frame.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            frame.SizeChanged += (s, e) => frame.Clip = new RectangleGeometry(new Rect(e.NewSize), 8, 8);
            body.Children.Add(frame);
            _status.Opacity = 0.8;
            _status.Margin = new Thickness(2, 8, 0, 4);
            body.Children.Add(_status);

            body.Children.Add(Section("SOURCE"));
            var sources = new WrapPanel();
            foreach (WallpaperSource src in new[] { WallpaperSource.Bing, WallpaperSource.Wikimedia, WallpaperSource.NasaApod })
            {
                var button = new Button { Content = WallpaperInfo.SourceName(src) };
                button.Click += async (s, e) => await SetSource(src);
                AutomationProperties.SetAutomationId(button, "Source" + src);
                _sourceButtons[src] = button;
                sources.Children.Add(button);
            }
            body.Children.Add(sources);

            body.Children.Add(Section("FIT"));
            var styles = new WrapPanel();
            foreach (FitStyle st in new[] { FitStyle.Fill, FitStyle.Fit, FitStyle.Stretch, FitStyle.Center, FitStyle.Span })
            {
                var button = new Button { Content = st.ToString() };
                button.Click += async (s, e) => await SetStyle(st);
                AutomationProperties.SetAutomationId(button, "Style" + st);
                _styleButtons[st] = button;
                styles.Children.Add(button);
            }
            body.Children.Add(styles);

            body.Children.Add(Section("OPTIONS"));
            foreach (CheckBox cb in new[] { _enabled, _windows, _uhd })
            {
                cb.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
                cb.Margin = new Thickness(0, 0, 0, 6);
                body.Children.Add(cb);
            }
            _enabled.IsChecked = _service.Settings.Enabled;
            _windows.IsChecked = _service.Settings.SetWindowsWallpaper;
            _uhd.IsChecked = _service.Settings.BingUhd;
            _enabled.Checked += async (s, e) => await _service.SetEnabledAsync(true);
            _enabled.Unchecked += async (s, e) => await _service.SetEnabledAsync(false);
            _windows.Checked += async (s, e) => await SetWindows(true);
            _windows.Unchecked += async (s, e) => await SetWindows(false);
            _uhd.Checked += async (s, e) => await SetUhd(true);
            _uhd.Unchecked += async (s, e) => await SetUhd(false);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };

            var dock = new DockPanel();
            dock.Children.Add(header);
            dock.Children.Add(footer);
            dock.Children.Add(scroll);
            var surface = new Border { Child = dock };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            baseBorder.Child = surface;
            Content = baseBorder;

            AutomationProperties.SetAutomationId(this, "WallpaperSettingsWindow");
            AutomationProperties.SetAutomationId(_status, "StatusText");
            AutomationProperties.SetAutomationId(_subtitle, "SubtitleText");
            AutomationProperties.SetAutomationId(_enabled, "EnabledCheckBox");
            AutomationProperties.SetAutomationId(_windows, "WindowsWallpaperCheckBox");
            AutomationProperties.SetAutomationId(_uhd, "UhdCheckBox");

            _service.Changed += OnChanged;
            Closed += (s, e) => _service.Changed -= OnChanged;
            Refresh();
        }

        private TextBlock Section(string text) =>
            new TextBlock { Text = text, Style = (Style)Resources["TmSectionLabel"], Margin = new Thickness(2, 16, 0, 8) };

        private void OnChanged(object sender, EventArgs e) => Refresh();

        private void Refresh()
        {
            WallpaperSettings s = _service.Settings;
            WallpaperInfo c = _service.Current;
            foreach (var kv in _sourceButtons) kv.Value.Style = (Style)Resources[kv.Key == s.Source ? "TmAccentButton" : "TmButton"];
            foreach (var kv in _styleButtons) kv.Value.Style = (Style)Resources[kv.Key == s.Style ? "TmAccentButton" : "TmButton"];
            _uhd.IsEnabled = s.Source == WallpaperSource.Bing;

            _subtitle.Text = !s.Enabled ? "Off" : c != null ? c.Title : WallpaperInfo.SourceName(s.Source);
            _preview.Source = WallpaperMenu.LoadImage(c?.LocalPath, 1000);
            _credit.Content = c == null ? "Picture of the day by " + WallpaperInfo.SourceName(s.Source) : WallpaperInfo.SourceName(c.Source) + (string.IsNullOrEmpty(c.Credit) ? "" : " · " + Trim(c.Credit, 60));

            switch (_service.State)
            {
                case WallpaperState.Off: _status.Text = "Off. Your previous wallpaper is back."; break;
                case WallpaperState.Loading: _status.Text = "Getting the picture from " + WallpaperInfo.SourceName(s.Source) + "..."; break;
                case WallpaperState.Error: _status.Text = "Couldn't update: " + _service.Error; break;
                default: _status.Text = c == null ? "" : "Showing the picture of the day from " + WallpaperInfo.SourceName(c.Source) + " for " + c.Date.ToString("D") + "."; break;
            }
        }

        private static string Trim(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        private async System.Threading.Tasks.Task SetSource(WallpaperSource src)
        {
            if (_service.Settings.Source == src) return;
            _service.Settings.Source = src;
            await _service.ApplySettingsAsync();
        }

        private async System.Threading.Tasks.Task SetStyle(FitStyle st)
        {
            if (_service.Settings.Style == st) return;
            _service.Settings.Style = st;
            Refresh();
            await _service.ApplyStyleAsync();
        }

        private async System.Threading.Tasks.Task SetWindows(bool on)
        {
            _service.Settings.SetWindowsWallpaper = on;
            if (on) await _service.ApplyStyleAsync(); // puts the current picture on Windows right away
            else { try { _service.Settings.Save(); } catch { } }
        }

        private async System.Threading.Tasks.Task SetUhd(bool on)
        {
            if (_service.Settings.BingUhd == on) return;
            _service.Settings.BingUhd = on;
            if (_service.Settings.Source == WallpaperSource.Bing) await _service.ApplySettingsAsync();
            else { try { _service.Settings.Save(); } catch { } }
        }
    }
}
