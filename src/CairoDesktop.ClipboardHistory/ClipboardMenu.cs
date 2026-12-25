using CairoDesktop.ManagerCommon;
using ManagedShell.Common.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>The menu bar item: a clipboard icon, with the searchable history in its dropdown.</summary>
    internal sealed class ClipboardMenu : UserControl
    {
        private const double CardWidth = 376;
        private const int DriftingRows = 8;

        private readonly ClipboardService _service;
        private readonly MenuItem _root = new MenuItem();
        private readonly TextBox _search = new TextBox();
        private readonly TextBlock _placeholder = new TextBlock { Text = "Search clipboard", Opacity = 0.55, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0) };
        private readonly ListBox _list = new ListBox();
        private readonly TextBlock _emptyText = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.65, Margin = new Thickness(0, 12, 0, 0) };
        private readonly StackPanel _empty = new StackPanel { Margin = new Thickness(20, 34, 20, 34) };
        private readonly TextBlock _count = new TextBlock { FontSize = 12, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _copied = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(7, 2, 9, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        private readonly Button _pause = new Button { Focusable = false };
        private readonly Button _clear = new Button { Focusable = false };
        private readonly Grid _icon = new Grid();
        private readonly FrameworkElement _iconCheck = ClipboardIcons.Create(ClipboardIcons.InnerCheck, 16);
        private readonly DispatcherTimer _closing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        private bool _subscribed;
        private Row _pressed; // the row a drag would take
        private Point _pressedAt;

        public ClipboardMenu(ClipboardService service)
        {
            _service = service;

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;
            _icon.Children.Add(ClipboardIcons.Create(ClipboardIcons.Clipboard, 16));
            _iconCheck.Opacity = 0;
            _icon.Children.Add(_iconCheck);
            _root.Header = _icon;
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            var template = new ControlTemplate(typeof(MenuItem));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            template.VisualTree = presenter;
            _root.Items.Add(new MenuItem { StaysOpenOnClick = true, Template = template, Header = BuildCard() });

            _root.SubmenuOpened += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) OnOpened(); };
            _root.SubmenuClosed += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) _closing.Stop(); };
            _closing.Tick += (s, e) => { _closing.Stop(); _root.IsSubmenuOpen = false; };
            menu.Items.Add(_root);
            Content = menu;

            AutomationProperties.SetAutomationId(_root, "ClipboardMenuItem");
            AutomationProperties.SetName(_root, "Clipboard history");

            Loaded += (s, e) => Subscribe(true);
            Unloaded += (s, e) => Subscribe(false);
            Subscribe(true);
        }

        private void Subscribe(bool on)
        {
            if (on == _subscribed) return;
            _subscribed = on;
            if (on)
            {
                _service.History.Changed += OnHistoryChanged;
                _service.History.Copied += OnCopied;
                _service.PausedChanged += OnPausedChanged;
                UpdatePaused();
            }
            else
            {
                _service.History.Changed -= OnHistoryChanged;
                _service.History.Copied -= OnCopied;
                _service.PausedChanged -= OnPausedChanged;
            }
        }

        private FrameworkElement BuildCard()
        {
            var card = new DockPanel { Width = CardWidth, Margin = new Thickness(12, 10, 12, 8) };
            card.Resources.MergedDictionaries.Add(ManagerStyles.Create());
            card.Resources.MergedDictionaries.Add(ClipboardStyles.Create());
            card.SetResourceReference(TextBlock.ForegroundProperty, "MenuItemForeground");

            var header = new DockPanel { Margin = new Thickness(4, 0, 4, 10) };
            var right = new Grid();
            right.Children.Add(_count);
            var copied = Labeled(ClipboardIcons.Check, "Copied", 13);
            ((TextBlock)copied.Children[1]).FontWeight = FontWeights.SemiBold;
            _copied.Child = copied;
            _copied.SetResourceReference(Border.BackgroundProperty, "MenuItemHoverGradient");
            right.Children.Add(_copied);
            DockPanel.SetDock(right, Dock.Right);
            header.Children.Add(right);
            header.Children.Add(new TextBlock { Text = "Clipboard", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            header.Height = 22;
            DockPanel.SetDock(header, Dock.Top);
            card.Children.Add(header);

            _search.Style = (Style)card.Resources["ChSearch"];
            _search.TextChanged += (s, e) => Refresh(keepSelection: false);
            _search.PreviewKeyDown += OnSearchKeyDown;
            // The menu gives focus to whatever the mouse is over; typing should keep going to the search box.
            _search.PreviewLostKeyboardFocus += (s, e) => { if (_root.IsSubmenuOpen && e.NewFocus != null && _root.IsKeyboardFocusWithin) e.Handled = true; };
            _placeholder.SetResourceReference(TextBlock.ForegroundProperty, "MenuItemForeground");
            AutomationProperties.SetAutomationId(_search, "ClipboardSearch");
            AutomationProperties.SetName(_search, "Search clipboard");
            var searchRow = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            searchRow.Children.Add(_search);
            searchRow.Children.Add(_placeholder);
            DockPanel.SetDock(searchRow, Dock.Top);
            card.Children.Add(searchRow);

            _pause.Style = _clear.Style = (Style)card.Resources["ChFooterButton"];
            _pause.Click += (s, e) => _service.Paused = !_service.Paused;
            _clear.Click += (s, e) => _service.History.ClearRecent();
            _clear.Content = Labeled(ClipboardIcons.Trash, "Clear unpinned", 13);
            AutomationProperties.SetName(_clear, "Clear unpinned");
            _clear.ToolTip = "Forget everything except pinned items";
            AutomationProperties.SetAutomationId(_pause, "ClipboardPause");
            AutomationProperties.SetAutomationId(_clear, "ClipboardClear");
            var footer = new DockPanel { Margin = new Thickness(0, 5, 0, 0), LastChildFill = false };
            DockPanel.SetDock(_clear, Dock.Right);
            footer.Children.Add(_pause);
            footer.Children.Add(_clear);
            DockPanel.SetDock(footer, Dock.Bottom);
            card.Children.Add(footer);
            var line = new Border { Height = 1, Margin = new Thickness(4, 6, 4, 0) };
            line.SetResourceReference(Border.BackgroundProperty, "MenuSeparator");
            DockPanel.SetDock(line, Dock.Bottom);
            card.Children.Add(line);

            _list.Background = Brushes.Transparent;
            _list.BorderThickness = new Thickness(0);
            _list.Padding = new Thickness(0);
            _list.Focusable = false;
            _list.MaxHeight = 540;
            _list.ItemContainerStyle = (Style)card.Resources["ChItem"];
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel);
            _list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnRowButton));
            _list.PreviewMouseLeftButtonDown += OnRowPressed;
            _list.PreviewMouseMove += OnMouseMoved;
            _list.PreviewMouseLeftButtonUp += OnRowClicked;
            AutomationProperties.SetAutomationId(_list, "ClipboardList");
            AutomationProperties.SetAutomationId(_emptyText, "ClipboardEmpty");
            FrameworkElement emptyIcon = ClipboardIcons.Create(ClipboardIcons.Clipboard, 40);
            emptyIcon.Opacity = 0.35;
            _empty.Children.Add(emptyIcon);
            _empty.Children.Add(_emptyText);
            var body = new Grid();
            body.Children.Add(_list);
            body.Children.Add(_empty);
            card.Children.Add(body);
            return card;
        }

        private static StackPanel Labeled(string icon, string text, double size)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            FrameworkElement image = ClipboardIcons.Create(icon, size);
            image.Margin = new Thickness(0, 1, 6, 0);
            image.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(image);
            panel.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            return panel;
        }

        private void OnOpened()
        {
            _closing.Stop();
            _copied.Visibility = Visibility.Collapsed;
            _count.Visibility = Visibility.Visible;
            _search.Clear();
            Refresh(keepSelection: false);
            // After the popup is on screen, like Cairo's search menu.
            Dispatcher.BeginInvoke(new Action(() => Keyboard.Focus(_search)), DispatcherPriority.Render);
            if (Motion.Enabled) DriftRows();
        }

        /// <summary>The first rows arrive one after the other.</summary>
        private void DriftRows()
        {
            _list.UpdateLayout();
            for (int i = 0; i < Math.Min(DriftingRows, _list.Items.Count); i++)
                if (_list.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem row) Motion.DriftIn(row, 40 + i * 35);
        }

        private void OnCopied(object sender, EventArgs e)
        {
            Motion.Pop(_icon, 1.3);
            Motion.Flash(_iconCheck, 900);
            if (!_closing.IsEnabled) return;
            _count.Visibility = Visibility.Collapsed;
            _copied.Visibility = Visibility.Visible;
            Motion.Pop(_copied, 1.12);
        }

        private void OnHistoryChanged(object sender, EventArgs e)
        {
            // Not while closing: the picked row would jump to the top under the mouse.
            if (_root.IsSubmenuOpen && !_closing.IsEnabled) Refresh(keepSelection: true);
        }

        private void OnPausedChanged(object sender, EventArgs e) => UpdatePaused();

        private void UpdatePaused()
        {
            bool paused = _service.Paused;
            _icon.Opacity = paused ? 0.4 : 1;
            string pause = paused ? "Resume recording" : "Pause recording";
            _pause.Content = Labeled(paused ? ClipboardIcons.Play : ClipboardIcons.Pause, pause, 13);
            AutomationProperties.SetName(_pause, pause);
            _root.ToolTip = paused ? "Clipboard history (paused)" : "Clipboard history";
            UpdateTexts();
        }

        private void UpdateTexts()
        {
            int total = _service.History.Pinned.Count + _service.History.Recent.Count;
            _count.Text = _service.Paused ? "Paused" : _search.Text.Length > 0 ? _list.Items.Count + " of " + total : total == 0 ? "" : total == 1 ? "1 item" : total + " items";
            _emptyText.Text = _search.Text.Length > 0 ? "No matches"
            : _service.Paused ? "Recording is paused" : "Things you copy show up here";
        }

        private void Refresh(bool keepSelection)
        {
            _placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ClipEntry selected = keepSelection ? (_list.SelectedItem as Row)?.Entry : null;
            DateTime now = DateTime.UtcNow;
            List<Row> rows = _search.Text.Length > 0 ? _service.History.Search(_search.Text).Select(e => new Row(e, now)).ToList() : Sections(now);
            _list.ItemsSource = rows;
            _list.SelectedIndex = Math.Max(rows.FindIndex(r => r.Entry == selected), rows.Count > 0 ? 0 : -1);
            _list.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _empty.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            _clear.IsEnabled = _service.History.Recent.Count > 0;
            UpdateTexts();
        }

        /// <summary>The newest copy, then the pins, then everything else by day.</summary>
        private List<Row> Sections(DateTime now)
        {
            var rows = new List<Row>();
            string section = null;
            void Add(ClipEntry entry, string name, bool hero = false)
            {
                rows.Add(new Row(entry, now, name == section ? null : name, hero));
                section = name;
            }
            DateTime today = now.ToLocalTime().Date;
            IReadOnlyList<ClipEntry> recent = _service.History.Recent;
            if (recent.Count > 0) Add(recent[0], "LATEST", hero: true);
            foreach (ClipEntry e in _service.History.Pinned) Add(e, "PINNED");
            foreach (ClipEntry e in recent.Skip(1)) Add(e, e.CopiedUtc.ToLocalTime().Date == today ? "TODAY" : "EARLIER");
            return rows;
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Down: Move(1); break;
                case Key.Up: Move(-1); break;
                case Key.PageDown: Move(5); break;
                case Key.PageUp: Move(-5); break;
                case Key.Enter:
                    if (_list.SelectedItem is Row row) Use(row);
                    break;
                default: return;
            }
            e.Handled = true;
        }

        private void Move(int by)
        {
            if (_list.Items.Count == 0) return;
            _list.SelectedIndex = Math.Max(0, Math.Min(_list.Items.Count - 1, _list.SelectedIndex + by));
            _list.ScrollIntoView(_list.SelectedItem);
        }

        private void OnRowButton(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is Button button) || !(button.DataContext is Row row)) return;
            e.Handled = true;
            if (AutomationProperties.GetAutomationId(button) == "ClipboardPin") _service.History.SetPinned(row.Entry, !row.IsPinned);
            else _service.History.Remove(row.Entry);
        }

        private void OnRowPressed(object sender, MouseButtonEventArgs e)
        {
            _pressed = RowAt(e);
            _pressedAt = e.GetPosition(_list);
        }

        private void OnMouseMoved(object sender, MouseEventArgs e)
        {
            if (_pressed == null) return;
            if (e.LeftButton != MouseButtonState.Pressed || _closing.IsEnabled)
            {
                _pressed = null;
                return;
            }
            Vector moved = e.GetPosition(_list) - _pressedAt;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            Row row = _pressed;
            _pressed = null;
            e.Handled = true;
            Drag(row);
        }

        private void OnRowClicked(object sender, MouseButtonEventArgs e)
        {
            _pressed = null;
            if (!(RowAt(e) is Row row)) return;
            e.Handled = true;
            Use(row);
        }

        /// <summary>The row under the mouse, unless it is on one of the row's buttons or the scroll bar.</summary>
        private Row RowAt(RoutedEventArgs e)
        {
            for (var d = e.OriginalSource as DependencyObject; d != null && d != _list; d = VisualTreeHelper.GetParent(d))
            {
                if (d is ButtonBase || d is ScrollBar) return null;
                if (d is ListBoxItem item) return item.DataContext as Row;
            }
            return null;
        }

        private void Drag(Row row)
        {
            bool plainText = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            try
            {
                // Out of the way of what is below it, and it can't stay open without the mouse anyway.
                _list.ReleaseMouseCapture();
                _root.IsSubmenuOpen = false;
                Mouse.Capture(null);
                ClipDrag.Run(this, row.Entry, plainText, GhostOf(row.Entry));
            }
            catch (Exception e)
            {
                // Such as an app that fails while taking the drop. Not worth the user's shell.
                ShellLogger.Warning($"ClipboardHistory: the drag failed: {e.GetType().Name}");
            }
        }

        /// <summary>What follows the pointer during a drag: the thumbnail, or the entry's tile with a line of text.</summary>
        private static FrameworkElement GhostOf(ClipEntry entry)
        {
            var row = new Row(entry, DateTime.UtcNow);
            FrameworkElement content;
            if (row.ThumbnailBrush is Brush thumbnail)
            {
                content = new Border { Width = row.ThumbnailWidth, Height = row.ThumbnailHeight, CornerRadius = new CornerRadius(6), Background = thumbnail };
            }
            else
            {
                FrameworkElement tile = row.IsColor ? new Border { Background = row.Swatch, CornerRadius = new CornerRadius(5) }
                    : row.ShellIcon != null ? new Image { Source = row.ShellIcon }
                    : ClipboardIcons.Create(row.Icon, 20);
                tile.Width = tile.Height = 20;
                tile.Margin = new Thickness(0, 0, 8, 0);
                var text = new TextBlock { Text = row.Title, FontSize = 12, MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                if (row.IsCode) text.FontFamily = new FontFamily("Consolas");
                var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 1, 4, 1) };
                panel.Children.Add(tile);
                panel.Children.Add(text);
                content = panel;
            }
            var card = new Border { Child = content, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(5) };
            card.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            card.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            card.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            return card;
        }

        private void Use(Row row)
        {
            if (_closing.IsEnabled) return; // already picked one
            // The dropdown stays a moment to say "Copied" (see OnCopied), and closes either way.
            if (Motion.Enabled) _closing.Start();
            _service.Copy(row.Entry, plainText: (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            if (!_closing.IsEnabled) _root.IsSubmenuOpen = false;
        }

        /// <summary>One line of the list (public properties: WPF binds to them).</summary>
        private sealed class Row
        {
            private const double MaxThumbnailWidth = 270;
            private static readonly Geometry Pin = Frozen(ClipboardIcons.Pin), Cross = Frozen(ClipboardIcons.Remove),
                TextIcon = Frozen(ClipboardIcons.Text), Globe = Frozen(ClipboardIcons.Globe), Mail = Frozen(ClipboardIcons.Mail),
                Code = Frozen(ClipboardIcons.Code), File = Frozen(ClipboardIcons.File);

            private readonly DateTime _now;

            public Row(ClipEntry entry, DateTime now, string section = null, bool hero = false)
            {
                Entry = entry;
                Section = section;
                IsHero = hero;
                _now = now;
            }

            public ClipEntry Entry { get; }
            /// <summary>The heading above this row, on the first row of each section.</summary>
            public string Section { get; }
            public bool IsHero { get; }
            public string Title => Entry.Preview();
            public string Detail => Entry.Detail(_now);
            public string Display => Type == ContentType.Link ? Entry.Content.Domain
                : IsCode && IsHero ? ClipContent.Snippet(Entry.Text, 5) : Title;
            public bool IsPinned => Entry.Pinned;
            public bool IsImage => Entry.Kind == ClipKind.Image;
            public bool IsCode => Type == ContentType.Code;
            public bool IsColor => Type == ContentType.Color;
            public string PinLabel => Entry.Pinned ? "Unpin" : "Pin";
            public Geometry PinIcon => Pin;
            public Geometry RemoveIcon => Cross;

            private ContentType Type => Entry.Content.Type;

            public ImageSource ShellIcon => Entry.Kind == ClipKind.Files ? FileIcons.For(Entry.Files[0]) : null;

            public Geometry Icon
            {
                get
                {
                    if (Entry.Kind == ClipKind.Files) return ShellIcon == null ? File : null;
                    switch (Type)
                    {
                        case ContentType.Link: return Globe;
                        case ContentType.Email: return Mail;
                        case ContentType.Code: return Code;
                        case ContentType.Color: return null;
                        default: return TextIcon;
                    }
                }
            }

            public Brush Swatch
            {
                get
                {
                    if (!IsColor) return null;
                    uint c = Entry.Content.Argb;
                    var brush = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c));
                    brush.Freeze();
                    return brush;
                }
            }

            /// <summary>A brush rather than an Image, so the corners can be round.</summary>
            public Brush ThumbnailBrush => Thumbnail is ImageSource image ? new ImageBrush(image) { Stretch = Stretch.UniformToFill } : null;
            public double ThumbnailWidth => IsImage ? Math.Max(8, Entry.Width * Scale) : 0;
            public double ThumbnailHeight => IsImage ? Math.Max(8, Entry.Height * Scale) : 0;
            private double Scale => Math.Min(1, Math.Min((IsHero ? 110.0 : 60.0) / Math.Max(1, Entry.Height), MaxThumbnailWidth / Math.Max(1, Entry.Width)));

            private object Thumbnail
            {
                get
                {
                    // Pins loaded from disk have none yet.
                    if (Entry.Thumbnail == null && IsImage)
                    {
                        try { Entry.Thumbnail = ClipboardWatcher.CreateThumbnail(Entry); }
                        catch (Exception) { return null; }
                    }
                    return Entry.Thumbnail;
                }
            }

            private static Geometry Frozen(string path)
            {
                Geometry g = Geometry.Parse(path);
                g.Freeze();
                return g;
            }
        }
    }
}
