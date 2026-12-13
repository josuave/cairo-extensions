using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CairoDesktop.WallpaperOfTheDay
{
    /// <summary>The menu bar item: a picture icon, with today's picture and its story in the dropdown.</summary>
    internal sealed class WallpaperMenu : UserControl
    {
        private const double CardWidth = 320;

        private readonly WallpaperService _service;
        private readonly Action _showSettings;
        private readonly MenuItem _root = new MenuItem();
        private readonly MenuItem _card = new MenuItem { StaysOpenOnClick = true };
        private readonly MenuItem _previous = new MenuItem { Header = "Previous day", StaysOpenOnClick = true };
        private readonly MenuItem _next = new MenuItem { Header = "Next day", StaysOpenOnClick = true };
        private readonly MenuItem _refresh = new MenuItem { Header = "Refresh", StaysOpenOnClick = true };
        private readonly MenuItem _about = new MenuItem { Header = "About this picture" };
        private readonly MenuItem _save = new MenuItem { Header = "Save a copy..." };
        private readonly MenuItem _settings = new MenuItem { Header = "Wallpaper settings..." };
        private string _thumbFor;
        private ImageSource _thumb;
        private bool _subscribed;

        public WallpaperMenu(WallpaperService service, Action showSettings)
        {
            _service = service;
            _showSettings = showSettings;

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;

            _root.Header = Icons.Picture(15);
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            var template = new ControlTemplate(typeof(MenuItem));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            template.VisualTree = presenter;
            _card.Template = template;

            Style itemStyle = TryFindResource(typeof(MenuItem)) as Style;
            foreach (MenuItem m in new[] { _previous, _next, _refresh, _about, _save, _settings }) m.Style = itemStyle;
            _previous.Click += async (s, e) => await _service.PreviousDayAsync();
            _next.Click += async (s, e) => await _service.NextDayAsync();
            _refresh.Click += async (s, e) => await _service.RefreshAsync();
            _about.Click += (s, e) => Open(_service.Current?.InfoUrl);
            _save.Click += (s, e) => SaveCopy();
            _settings.Click += (s, e) => _showSettings();

            _root.Items.Add(_card);
            _root.Items.Add(new Separator());
            _root.Items.Add(_previous);
            _root.Items.Add(_next);
            _root.Items.Add(_refresh);
            _root.Items.Add(new Separator());
            _root.Items.Add(_about);
            _root.Items.Add(_save);
            _root.Items.Add(_settings);
            _root.SubmenuOpened += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) Update(); };
            menu.Items.Add(_root);
            Content = menu;

            AutomationProperties.SetAutomationId(_root, "WallpaperMenuItem");
            AutomationProperties.SetAutomationId(_card, "WallpaperCard");
            AutomationProperties.SetAutomationId(_previous, "WallpaperPrevious");
            AutomationProperties.SetAutomationId(_next, "WallpaperNext");
            AutomationProperties.SetAutomationId(_settings, "WallpaperSettingsMenuItem");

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
            WallpaperInfo c = _service.Current;
            string tip;
            switch (_service.State)
            {
                case WallpaperState.Off: tip = "Wallpaper of the Day is off"; break;
                case WallpaperState.Loading: tip = c == null ? "Getting today's picture..." : c.Title + " (checking for a new picture...)"; break;
                case WallpaperState.Error: tip = c == null ? _service.Error : c.Title + " (" + _service.Error + ")"; break;
                default: tip = c?.Title ?? "Wallpaper of the Day"; break;
            }
            _root.ToolTip = tip;
            // Expose what the item shows to UI Automation (screen readers, tests).
            AutomationProperties.SetName(_root, c?.Title ?? "Wallpaper of the Day");
            AutomationProperties.SetHelpText(_root, tip ?? "");

            bool on = _service.Settings.Enabled;
            _previous.IsEnabled = _service.CanGoBack && _service.State != WallpaperState.Loading;
            _next.IsEnabled = _service.CanGoForward && _service.State != WallpaperState.Loading;
            _refresh.IsEnabled = on && _service.State != WallpaperState.Loading;
            _about.IsEnabled = !string.IsNullOrEmpty(c?.InfoUrl);
            _save.IsEnabled = c?.LocalPath != null && File.Exists(c.LocalPath);
            BuildCard();
        }

        private void BuildCard()
        {
            var card = new StackPanel { Width = CardWidth, Margin = new Thickness(14, 10, 14, 8) };
            card.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            WallpaperInfo c = _service.Current;

            if (!_service.Settings.Enabled)
            {
                card.Children.Add(Text("Wallpaper of the Day is off", 14, FontWeights.SemiBold));
                card.Children.Add(Faint("Turn it on in Wallpaper settings.", wrap: true, top: 4));
                _card.Header = card;
                return;
            }
            if (c == null)
            {
                card.Children.Add(Text(WallpaperInfo.SourceName(_service.Settings.Source), 14, FontWeights.SemiBold));
                card.Children.Add(Faint(_service.State == WallpaperState.Error ? _service.Error : "Getting today's picture...", wrap: true, top: 4));
                _card.Header = card;
                return;
            }

            ImageSource thumb = Thumbnail(c.LocalPath);
            if (thumb != null)
            {
                var image = new Image { Source = thumb, Stretch = Stretch.UniformToFill, Height = CardWidth * 9 / 16, Width = CardWidth };
                var frame = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 10), Child = image };
                frame.Clip = new RectangleGeometry(new Rect(0, 0, CardWidth, CardWidth * 9 / 16), 6, 6);
                card.Children.Add(frame);
            }

            var top = new DockPanel();
            string when = _service.DaysBack == 0 ? "Today" : c.Date.ToString("ddd, MMM d");
            var source = Faint(WallpaperInfo.SourceName(c.Source) + " · " + when);
            source.FontSize = 11;
            top.Children.Add(source);
            card.Children.Add(top);

            card.Children.Add(new TextBlock { Text = c.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (!string.IsNullOrEmpty(c.Description))
            {
                var desc = Faint(c.Description, wrap: true, top: 4);
                desc.MaxHeight = 4 * 17;
                desc.TextTrimming = TextTrimming.WordEllipsis;
                desc.ToolTip = new TextBlock { Text = c.Description, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
                card.Children.Add(desc);
            }
            if (!string.IsNullOrEmpty(c.Credit))
            {
                var credit = Faint(c.Credit, top: 6);
                credit.FontSize = 10.5;
                credit.TextTrimming = TextTrimming.CharacterEllipsis;
                credit.ToolTip = c.Credit;
                card.Children.Add(credit);
            }
            if (_service.State == WallpaperState.Error)
                card.Children.Add(Faint(_service.Error, wrap: true, top: 6));
            else if (_service.State == WallpaperState.Loading)
                card.Children.Add(Faint("Loading...", top: 6));

            _card.Header = card;
        }

        private ImageSource Thumbnail(string path)
        {
            if (path == _thumbFor) return _thumb;
            _thumbFor = path;
            _thumb = LoadImage(path, 640);
            return _thumb;
        }

        /// <summary>Loads a downscaled copy without locking the file.</summary>
        internal static ImageSource LoadImage(string path, int decodeWidth)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.DecodePixelWidth = decodeWidth;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private void SaveCopy()
        {
            WallpaperInfo c = _service.Current;
            if (c?.LocalPath == null || !File.Exists(c.LocalPath)) return;
            string ext = System.IO.Path.GetExtension(c.LocalPath);
            string name = string.Join("_", (c.Title ?? "Wallpaper").Split(System.IO.Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
            if (name.Length > 80) name = name.Substring(0, 80);
            var dlg = new SaveFileDialog
            {
                FileName = name + ext,
                Filter = "Image|*" + ext,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (dlg.ShowDialog() == true)
            {
                try { File.Copy(c.LocalPath, dlg.FileName, true); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Save picture", MessageBoxButton.OK, MessageBoxImage.Warning); }
            }
        }

        internal static void Open(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private static TextBlock Text(string s, double size, FontWeight weight) =>
            new TextBlock { Text = s, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

        private static TextBlock Faint(string s, bool wrap = false, double top = 0) =>
            new TextBlock
            {
                Text = s,
                Opacity = 0.65,
                Margin = new Thickness(0, top, 0, 0),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            };
    }

    /// <summary>Line icon drawn as a WPF path, stroked with the surrounding text color. Geometry from Lucide (https://lucide.dev, ISC license).</summary>
    internal static class Icons
    {
        private static Geometry _picture;

        public static FrameworkElement Picture(double size, double strokeWidth = 2)
        {
            if (_picture == null)
            {
                var g = new GeometryGroup();
                g.Children.Add(Geometry.Parse("M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2Z"));
                g.Children.Add(Geometry.Parse("M11 9a2 2 0 1 1-4 0a2 2 0 1 1 4 0Z"));
                g.Children.Add(Geometry.Parse("M21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21"));
                g.Freeze();
                _picture = g;
            }
            var path = new System.Windows.Shapes.Path
            {
                Data = _picture,
                StrokeThickness = strokeWidth,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 24,
                Height = 24,
                Stretch = Stretch.None,
                SnapsToDevicePixels = true,
            };
            var host = new ContentControl { Width = size, Height = size, Focusable = false, IsTabStop = false, VerticalAlignment = VerticalAlignment.Center };
            path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { Source = host });
            host.Content = new Viewbox { Child = path, Stretch = Stretch.Uniform };
            return host;
        }
    }
}
