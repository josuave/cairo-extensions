using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace CairoDesktop.SystemStats
{
    /// <summary>
    /// The desktop widget: CPU and memory rings over a network graph. It sits just above the desktop, under every other window.
    /// Drag it anywhere; right-click for its options.
    /// </summary>
    internal sealed class StatsWidget : Window
    {
        private const double DefaultMargin = 24;

        private static readonly Brush CpuBrush = Frozen(0x3F, 0xA7, 0xF5);
        private static readonly Brush MemoryBrush = Frozen(0xA0, 0x6B, 0xF0);
        private static readonly Brush DownBrush = Frozen(0x2F, 0xB9, 0x8A);
        private static readonly Brush UpBrush = Frozen(0xF0, 0x9A, 0x3E);

        private readonly StatsService _service;
        private readonly Gauge _cpu = new Gauge("CPU", CpuBrush), _memory = new Gauge("RAM", MemoryBrush);
        private readonly TextBlock _memoryDetail = new TextBlock { FontSize = 11, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        private readonly TextBlock _down = new TextBlock { Text = "--" }, _up = new TextBlock { Text = "--" };
        private readonly Sparkline _network = new Sparkline { Height = 44, Stroke = DownBrush, SecondStroke = UpBrush, Margin = new Thickness(0, 6, 0, 0) };
        private readonly ScaleTransform _scale = new ScaleTransform();
        private IntPtr _desktop;
        private bool _closing;

        public StatsWidget(StatsService service)
        {
            _service = service;

            Title = "System Stats";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SetResourceReference(FontFamilyProperty, "GlobalFontFamily");
            AutomationProperties.SetAutomationId(this, "SystemStatsWidget");

            var gauges = new Grid();
            gauges.ColumnDefinitions.Add(new ColumnDefinition());
            gauges.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(_memory.Root, 1);
            gauges.Children.Add(_cpu.Root);
            gauges.Children.Add(_memory.Root);

            var rates = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            FrameworkElement up = Rate("↑ ", _up, UpBrush);
            DockPanel.SetDock(up, Dock.Right);
            rates.Children.Add(up);
            rates.Children.Add(Rate("↓ ", _down, DownBrush));

            var body = new StackPanel { Width = 220, LayoutTransform = _scale };
            body.Children.Add(gauges);
            body.Children.Add(_memoryDetail);
            body.Children.Add(rates);
            body.Children.Add(_network);

            // Cairo's menu colors, so it follows the theme and stays readable on any wallpaper.
            var panel = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(18), Child = body };
            panel.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            panel.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            panel.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            Content = panel;

            // Built when opened, so the check marks are always current.
            ContextMenu = new ContextMenu();
            ContextMenuOpening += (s, e) => FillMenu(ContextMenu.Items);
            FillMenu(ContextMenu.Items);
            MouseLeftButtonDown += OnDrag;
            Closing += (s, e) => e.Cancel = !_closing; // Alt+F4 while it has focus; hide it from its menu instead
            Loaded += (s, e) => PlaceSoon();
            SizeChanged += (s, e) => { if (IsLoaded) PlaceSoon(); };

            ApplySettings();
            ShowLatest();
        }

        /// <summary>False once Windows destroyed it, or when the desktop it belongs to was replaced (Explorer restarted).</summary>
        public bool IsAlive => IsWindow(new WindowInteropHelper(this).Handle) && _desktop == GetShellWindow();

        public void ShowOnDesktop()
        {
            // Owned by the desktop: stays visible when Show Desktop (Win+D) hides everything else.
            _desktop = GetShellWindow();
            new WindowInteropHelper(this).Owner = _desktop;
            Show();
        }

        public void CloseForGood()
        {
            _closing = true;
            Close();
        }

        public void ApplySettings() => _scale.ScaleX = _scale.ScaleY = _service.Settings.WidgetScale;

        public void ShowLatest()
        {
            Sample s = _service.History.Latest;
            if (s == null) return;
            _cpu.Show(s.CpuPercent);
            _memory.Show(s.MemoryPercent);
            _memoryDetail.Text = Format.Gigabytes(s.MemoryUsed) + " of " + Format.Gigabytes(s.MemoryTotal) + " in use";
            _down.Text = Format.Rate(s.DownPerSecond);
            _up.Text = Format.Rate(s.UpPerSecond);
            _network.Show(_service.History.Down(), _service.History.NetworkScale(), _service.History.Up());
        }

        // ---------- options ----------

        private void FillMenu(ItemCollection items)
        {
            StatsSettings settings = _service.Settings;
            items.Clear();
            foreach (WidgetSize size in (WidgetSize[])Enum.GetValues(typeof(WidgetSize)))
                items.Add(Option(size.ToString(), settings.WidgetSize == size, () => _service.Change(s => s.WidgetSize = size)));
            items.Add(new Separator());
            items.Add(Option("Lock position", settings.WidgetLocked, () => _service.Change(s => s.WidgetLocked = !s.WidgetLocked)));
            items.Add(Option("Hide widget", false, () => _service.Change(s => s.ShowWidget = false)));
        }

        private static MenuItem Option(string text, bool on, Action choose)
        {
            var item = new MenuItem { Header = text, IsChecked = on };
            item.Click += (s, e) => choose();
            return item;
        }

        // ---------- position ----------

        private void OnDrag(object sender, MouseButtonEventArgs e)
        {
            if (_service.Settings.WidgetLocked || e.ButtonState != MouseButtonState.Pressed) return;
            double left = Left, top = Top;
            DragMove(); // returns when the button is released
            if (Left == left && Top == top) return;
            _service.Change(s => { s.WidgetLeft = Left; s.WidgetTop = Top; });
            PlaceSoon();
        }

        private void PlaceSoon() => Dispatcher.BeginInvoke(new Action(Place), DispatcherPriority.Loaded);

        /// <summary>Puts it where the user left it (top right by default), pulled back on screen if that monitor is gone.</summary>
        private void Place()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            StatsSettings settings = _service.Settings;
            Rect area = SystemParameters.WorkArea;
            Left = settings.WidgetLeft ?? area.Right - ActualWidth - DefaultMargin;
            Top = settings.WidgetTop ?? area.Top + DefaultMargin;

            var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetWindowRect(handle, out PixelRect now) || !GetMonitorInfo(MonitorFromWindow(handle, MonitorDefaultToNearest), ref monitor)) return;
            PixelRect fixedUp = WidgetPlacement.Clamp(now, monitor.Work);
            if (fixedUp.Left != now.Left || fixedUp.Top != now.Top)
                SetWindowPos(handle, IntPtr.Zero, fixedUp.Left, fixedUp.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | WsExToolWindow); // keep it out of Alt+Tab
            HwndSource.FromHwnd(handle).AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmWindowPosChanging)
            {
                // Whatever tries to raise it (a click, a drag), it goes right above the desktop, like Cairo's desktop toolbar.
                var pos = (WindowPos)Marshal.PtrToStructure(lParam, typeof(WindowPos));
                if ((pos.Flags & SwpNoZOrder) == 0)
                {
                    IntPtr above = _desktop == IntPtr.Zero ? HwndBottom : GetWindow(_desktop, GwHwndPrev);
                    if (above == hwnd) pos.Flags |= SwpNoZOrder; // already there
                    else pos.InsertAfter = above == IntPtr.Zero ? HwndBottom : above;
                    pos.Flags |= SwpNoOwnerZOrder;
                    Marshal.StructureToPtr(pos, lParam, false);
                }
            }
            else if (msg == WmDisplayChange || (msg == WmSettingChange && wParam.ToInt64() == SpiSetWorkArea))
            {
                PlaceSoon();
            }
            return IntPtr.Zero;
        }

        // ---------- pieces ----------

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static FrameworkElement Rate(string arrow, TextBlock value, Brush brush)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = arrow, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = brush });
            value.FontSize = 13;
            row.Children.Add(value);
            return row;
        }

        /// <summary>A ring with its number and name in the middle.</summary>
        private sealed class Gauge
        {
            private readonly RingGauge _ring;
            private readonly TextBlock _value = new TextBlock { Text = "--", FontSize = 22, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Center };

            public Gauge(string name, Brush brush)
            {
                _ring = new RingGauge(brush);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(_value);
                text.Children.Add(new TextBlock { Text = name, FontSize = 10, FontWeight = FontWeights.SemiBold, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center });
                Root.Children.Add(_ring);
                Root.Children.Add(text);
            }

            public Grid Root { get; } = new Grid { Width = 96, Height = 96 };

            public void Show(double percent)
            {
                _value.Text = Format.Percent(percent);
                _ring.GlideTo(percent);
            }
        }

        // ---------- Win32 ----------

        private const int WmWindowPosChanging = 0x0046, WmDisplayChange = 0x007E, WmSettingChange = 0x001A;
        private const int SpiSetWorkArea = 0x002F;
        private const int GwlExStyle = -20, WsExToolWindow = 0x80;
        private const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpNoOwnerZOrder = 0x0200;
        private const uint GwHwndPrev = 3, MonitorDefaultToNearest = 2;
        private static readonly IntPtr HwndBottom = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPos
        {
            public IntPtr Window, InsertAfter;
            public int X, Y, Width, Height;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public PixelRect Monitor, Work;
            public uint Flags;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint relation);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr window, out PixelRect rect);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
