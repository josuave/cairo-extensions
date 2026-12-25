using CairoDesktop.ManagerCommon;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>The menu bar item: a clipboard icon, with the searchable history in its dropdown.</summary>
    internal sealed class ClipboardMenu : UserControl
    {
        private const double CardWidth = 360;

        private readonly ClipboardService _service;
        private readonly MenuItem _root = new MenuItem();
        private readonly TextBox _search = new TextBox();
        private readonly TextBlock _placeholder = new TextBlock { Text = "Search clipboard", Opacity = 0.5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        private readonly ListBox _list = new ListBox();
        private readonly TextBlock _empty = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.65, Margin = new Thickness(20, 28, 20, 28) };
        private readonly Button _pause = new Button { Focusable = false };
        private readonly Button _clear = new Button { Content = "Clear unpinned", Focusable = false };
        private readonly FrameworkElement _icon = ClipboardIcons.Create(ClipboardIcons.Clipboard, 16);
        private bool _subscribed;

        public ClipboardMenu(ClipboardService service)
        {
            _service = service;

            var menu = new Menu();
            if (TryFindResource("CairoMenuBarMainContainerStyle") is Style menuStyle) menu.Style = menuStyle;
            if (TryFindResource("CairoMenuItemContainerStyle") is Style containerStyle) _root.ItemContainerStyle = containerStyle;
            _root.Header = _icon;
            ToolTipService.SetPlacement(_root, PlacementMode.Bottom);

            // The card is a plain presenter (no hover highlight), like Cairo's clock calendar.
            var template = new ControlTemplate(typeof(MenuItem));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            template.VisualTree = presenter;
            _root.Items.Add(new MenuItem { StaysOpenOnClick = true, Template = template, Header = BuildCard() });

            _root.SubmenuOpened += (s, e) => { if (ReferenceEquals(e.OriginalSource, _root)) OnOpened(); };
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
                _service.PausedChanged += OnPausedChanged;
                UpdatePaused();
            }
            else
            {
                _service.History.Changed -= OnHistoryChanged;
                _service.PausedChanged -= OnPausedChanged;
            }
        }

        private FrameworkElement BuildCard()
        {
            var card = new DockPanel { Width = CardWidth, Margin = new Thickness(10) };
            card.Resources.MergedDictionaries.Add(ManagerStyles.Create());
            card.Resources.MergedDictionaries.Add(ClipboardStyles.Create());
            card.SetResourceReference(TextBlock.ForegroundProperty, "MenuItemForeground");

            _search.Style = (Style)card.Resources["TmTextBox"];
            _search.TextChanged += (s, e) => Refresh(keepSelection: false);
            _search.PreviewKeyDown += OnSearchKeyDown;
            // The menu gives focus to whatever the mouse is over; typing should keep going to the search box.
            _search.PreviewLostKeyboardFocus += (s, e) => { if (_root.IsSubmenuOpen && e.NewFocus != null && _root.IsKeyboardFocusWithin) e.Handled = true; };
            _placeholder.SetResourceReference(TextBlock.ForegroundProperty, "SearchResultText");
            AutomationProperties.SetAutomationId(_search, "ClipboardSearch");
            AutomationProperties.SetName(_search, "Search clipboard");
            var searchRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            searchRow.Children.Add(_search);
            searchRow.Children.Add(_placeholder);
            DockPanel.SetDock(searchRow, Dock.Top);
            card.Children.Add(searchRow);

            _pause.Style = _clear.Style = (Style)card.Resources["TmLinkButton"];
            _pause.Click += (s, e) => _service.Paused = !_service.Paused;
            _clear.Click += (s, e) => _service.History.ClearRecent();
            _clear.ToolTip = "Forget everything except pinned items";
            AutomationProperties.SetAutomationId(_pause, "ClipboardPause");
            AutomationProperties.SetAutomationId(_clear, "ClipboardClear");
            var footer = new DockPanel { Margin = new Thickness(0, 6, 0, 0), LastChildFill = false };
            DockPanel.SetDock(_clear, Dock.Right);
            footer.Children.Add(_pause);
            footer.Children.Add(_clear);
            DockPanel.SetDock(footer, Dock.Bottom);
            card.Children.Add(footer);

            _list.Background = Brushes.Transparent;
            _list.BorderThickness = new Thickness(0);
            _list.Padding = new Thickness(0);
            _list.Focusable = false;
            _list.MaxHeight = 440;
            _list.ItemContainerStyle = (Style)card.Resources["ChItem"];
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel);
            _list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnRowButton));
            _list.PreviewMouseLeftButtonUp += OnRowClicked;
            AutomationProperties.SetAutomationId(_list, "ClipboardList");
            AutomationProperties.SetAutomationId(_empty, "ClipboardEmpty");
            var body = new Grid();
            body.Children.Add(_list);
            body.Children.Add(_empty);
            card.Children.Add(body);
            return card;
        }

        private void OnOpened()
        {
            _search.Clear();
            Refresh(keepSelection: false);
            // After the popup is on screen, like Cairo's search menu.
            Dispatcher.BeginInvoke(new Action(() => Keyboard.Focus(_search)), DispatcherPriority.Render);
        }

        private void OnHistoryChanged(object sender, EventArgs e)
        {
            if (_root.IsSubmenuOpen) Refresh(keepSelection: true);
        }

        private void OnPausedChanged(object sender, EventArgs e) => UpdatePaused();

        private void UpdatePaused()
        {
            bool paused = _service.Paused;
            _icon.Opacity = paused ? 0.4 : 1;
            _pause.Content = paused ? "Resume recording" : "Pause recording";
            _root.ToolTip = paused ? "Clipboard history (paused)" : "Clipboard history";
            UpdateEmptyText();
        }

        private void UpdateEmptyText() => _empty.Text = _search.Text.Length > 0 ? "No matches"
            : _service.Paused ? "Recording is paused" : "Things you copy show up here";

        private void Refresh(bool keepSelection)
        {
            _placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ClipEntry selected = keepSelection ? (_list.SelectedItem as Row)?.Entry : null;
            DateTime now = DateTime.UtcNow;
            List<Row> rows = _service.History.Search(_search.Text).Select(e => new Row(e, now)).ToList();
            _list.ItemsSource = rows;
            _list.SelectedIndex = Math.Max(rows.FindIndex(r => r.Entry == selected), rows.Count > 0 ? 0 : -1);
            _list.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _empty.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            _clear.IsEnabled = _service.History.Recent.Count > 0;
            UpdateEmptyText();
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

        private void OnRowClicked(object sender, MouseButtonEventArgs e)
        {
            // The row under the mouse, unless the click was on one of its buttons or the scroll bar.
            for (var d = e.OriginalSource as DependencyObject; d != null && d != _list; d = VisualTreeHelper.GetParent(d))
            {
                if (d is ButtonBase || d is ScrollBar) return;
                if (d is ListBoxItem item && item.DataContext is Row row)
                {
                    e.Handled = true;
                    Use(row);
                    return;
                }
            }
        }

        private void Use(Row row)
        {
            _service.Copy(row.Entry, plainText: (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            _root.IsSubmenuOpen = false;
        }

        /// <summary>One line of the list (public properties: WPF binds to them).</summary>
        private sealed class Row
        {
            private static readonly Geometry Pin = Frozen(ClipboardIcons.Pin), Cross = Frozen(ClipboardIcons.Remove);

            public Row(ClipEntry entry, DateTime now)
            {
                Entry = entry;
                Title = entry.Preview();
                Detail = entry.Detail(now);
            }

            public ClipEntry Entry { get; }
            public string Title { get; }
            public string Detail { get; }
            public bool IsPinned => Entry.Pinned;
            public bool IsImage => Entry.Kind == ClipKind.Image;
            public string PinLabel => Entry.Pinned ? "Unpin" : "Pin";
            public Geometry PinIcon => Pin;
            public Geometry RemoveIcon => Cross;

            public object Thumbnail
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
