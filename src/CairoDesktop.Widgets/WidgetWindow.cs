using CairoDesktop.WidgetContract;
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

namespace CairoDesktop.Widgets
{
    /// <summary>
    /// One widget on the desktop: a themed panel around the extension's content. It sits just above the desktop, under every other window.
    /// Drag it anywhere; right-click for its options.
    /// </summary>
    internal sealed class WidgetWindow : Window
    {
        // In WPF units; scaled to pixels for the monitor.
        private const double EdgeMargin = 24, Gap = 12, SnapReach = 14;

        private readonly WidgetHost _host;
        private readonly Widget _widget;
        private readonly ScaleTransform _scale = new ScaleTransform();
        private PixelRect _last;
        private IntPtr _desktop;
        private bool _closing;

        public WidgetWindow(WidgetHost host, Widget widget)
        {
            _host = host;
            _widget = widget;

            Title = widget.Name;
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
            AutomationProperties.SetAutomationId(this, "Widget" + widget.Id);

            // Cairo's menu colors, so it follows the theme and stays readable on any wallpaper.
            var panel = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(18), Child = CreateContent() };
            panel.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            panel.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            panel.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            Content = panel;

            // Filled again each time it opens, so the check marks are current.
            ContextMenu = new ContextMenu();
            ContextMenuOpening += (s, e) => FillMenu(ContextMenu.Items);
            FillMenu(ContextMenu.Items);
            MouseLeftButtonDown += OnDrag;
            Closing += (s, e) => e.Cancel = !_closing; // Alt+F4 while it has focus; hide it from its menu instead
            Loaded += (s, e) => PlaceSoon();
            SizeChanged += (s, e) => { if (IsLoaded) Dispatcher.BeginInvoke(new Action(Resized), DispatcherPriority.Loaded); };
            ApplySettings();
        }

        /// <summary>False once Windows destroyed it, or when the desktop it belongs to was replaced (Explorer restarted).</summary>
        public bool IsAlive => IsWindow(Handle) && _desktop == GetShellWindow();

        /// <summary>False until its first position is decided.</summary>
        public bool IsPlaced { get; set; }

        public PixelRect Bounds => GetWindowRect(Handle, out PixelRect r) ? r : default;

        private IntPtr Handle => new WindowInteropHelper(this).Handle;

        private WidgetState State => _host.Settings.For(_widget.Id);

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

        public void ApplySettings() => _scale.ScaleX = _scale.ScaleY = State.Scale;

        /// <summary>The extension's content. If it fails, say so in the widget rather than taking Cairo down.</summary>
        private FrameworkElement CreateContent()
        {
            FrameworkElement content = null;
            string problem = "it has no content";
            try { content = _widget.Create() as FrameworkElement; }
            catch (Exception ex) { problem = ex.Message; }
            content = content ?? new TextBlock { Text = _widget.Name + " couldn't start: " + problem, TextWrapping = TextWrapping.Wrap, MaxWidth = 220 };
            return new Border { Child = content, LayoutTransform = _scale };
        }

        // ---------- options ----------

        private void FillMenu(ItemCollection items)
        {
            items.Clear();
            foreach (WidgetSize size in (WidgetSize[])Enum.GetValues(typeof(WidgetSize)))
                items.Add(Option(size.ToString(), State.Size == size, () => _host.Change(s => State.Size = size)));
            items.Add(new Separator());
            if (_widget.OpenSettings != null) items.Add(Option("Settings...", false, _widget.OpenSettings));
            items.Add(Option("Lock all widgets", _host.Settings.Locked, () => _host.Change(s => s.Locked = !s.Locked)));
            items.Add(Option("Hide", false, () => _host.SetShown(_widget.Id, false)));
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
            if (_host.Settings.Locked || e.ButtonState != MouseButtonState.Pressed) return;
            PixelRect before = Bounds;
            DragMove(); // returns when the button is released
            PixelRect dropped = Bounds;
            if (dropped.Left == before.Left && dropped.Top == before.Top) return;

            PixelRect area = WorkArea(MonitorFromWindow(Handle, MonitorDefaultToNearest));
            PixelRect spot = WidgetPlacement.Clamp(
                WidgetPlacement.Snap(dropped, area, _host.Others(this), Pixels(EdgeMargin), Pixels(Gap), Pixels(SnapReach)), area);
            MoveTo(spot);
            _host.SaveLayout();
        }

        private void Resized()
        {
            PixelRect now = Bounds;
            if (!IsPlaced || State.Left == null || now.Left != _last.Left || now.Top != _last.Top)
            {
                PlaceSoon(); // not arranged by the user, or it is also moving (dragged to a monitor with another scale)
                return;
            }
            if (now.Width == _last.Width && now.Height == _last.Height) return;
            PixelRect area = WorkArea(MonitorFromWindow(Handle, MonitorDefaultToNearest));
            MoveTo(WidgetPlacement.Resize(_last, now.Width, now.Height, area));
            _host.MakeRoomFor(this, area, Pixels(Gap));
        }

        private void PlaceSoon() => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (State.Left == null) _host.Restack();
            else Place();
        }), DispatcherPriority.Loaded);

        /// <summary>First time: where the user left it, or the next free spot. After that: only makes sure it is still fully on screen.</summary>
        public void Place()
        {
            if (Handle == IntPtr.Zero) return;
            PixelRect now = Bounds;
            if (!IsPlaced)
            {
                WidgetState state = State;
                now = state.Left != null && state.Top != null
                    ? new PixelRect(state.Left.Value, state.Top.Value, now.Width, now.Height)
                    : WidgetPlacement.FirstFree(now.Width, now.Height, WorkArea(MonitorFromPoint(0, MonitorDefaultToPrimary)), _host.Others(this), Pixels(EdgeMargin), Pixels(Gap));
                IsPlaced = true;
            }
            MoveTo(WidgetPlacement.Clamp(now, WorkArea(MonitorFromRect(ref now, MonitorDefaultToNearest))));
        }

        public void MoveTo(PixelRect spot)
        {
            PixelRect now = Bounds;
            if (spot.Left != now.Left || spot.Top != now.Top)
                SetWindowPos(Handle, IntPtr.Zero, spot.Left, spot.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
            _last = Bounds;
        }

        private int Pixels(double units) =>
            (int)Math.Round(units * (PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1));

        private static PixelRect WorkArea(IntPtr monitor)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            GetMonitorInfo(monitor, ref info);
            return info.Work;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            SetWindowLong(Handle, GwlExStyle, GetWindowLong(Handle, GwlExStyle) | WsExToolWindow); // keep it out of Alt+Tab
            HwndSource.FromHwnd(Handle).AddHook(WndProc);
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
            else if (msg == WmDisplayChange)
            {
                // Back to where the user left it, in case its monitor returned.
                if (State.Left != null) IsPlaced = false;
                PlaceSoon();
            }
            else if (msg == WmSettingChange && wParam.ToInt64() == SpiSetWorkArea)
            {
                PlaceSoon();
            }
            return IntPtr.Zero;
        }

        // ---------- Win32 ----------

        private const int WmWindowPosChanging = 0x0046, WmDisplayChange = 0x007E, WmSettingChange = 0x001A;
        private const int SpiSetWorkArea = 0x002F;
        private const int GwlExStyle = -20, WsExToolWindow = 0x80;
        private const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpNoOwnerZOrder = 0x0200;
        private const uint GwHwndPrev = 3, MonitorDefaultToPrimary = 1, MonitorDefaultToNearest = 2;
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
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref PixelRect rect, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(long point, uint flags); // POINT by value: two ints, here (0, 0)
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
