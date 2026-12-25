using CairoDesktop.WidgetContract;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace CairoDesktop.Widgets
{
    /// <summary>Keeps one window open for each published widget the user wants to see.</summary>
    internal sealed class WidgetHost : IDisposable
    {
        private readonly Dictionary<string, WidgetWindow> _windows = new Dictionary<string, WidgetWindow>();
        private readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        private bool _ready;

        public WidgetsSettings Settings { get; }

        /// <summary>The widgets, or what the user chose for them, changed.</summary>
        public event EventHandler Changed;

        public WidgetHost(WidgetsSettings settings) => Settings = settings;

        public void Start()
        {
            Widget.Published.CollectionChanged += OnPublished;
            // The first tick is after startup, when Cairo's theme and desktop are ready for windows. The later ones
            // bring widgets back after an Explorer restart, when Windows destroys them along with the desktop.
            _timer.Tick += (s, e) => { _ready = true; Sync(); };
            _timer.Start();
        }

        public bool IsShown(Widget widget) => Settings.For(widget.Id).Shown ?? widget.ShowByDefault;

        public void SetShown(string id, bool shown) => Change(s => s.For(id).Shown = shown);

        public void Change(Action<WidgetsSettings> change)
        {
            change(Settings);
            try { Settings.Save(); } catch { /* still applies for this session */ }
            Sync();
            foreach (WidgetWindow window in _windows.Values) window.ApplySettings();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Where the other widgets are, for placing and snapping.</summary>
        public List<PixelRect> Others(WidgetWindow window) =>
            _windows.Values.Where(w => w != window && w.IsPlaced).Select(w => w.Bounds).ToList();

        /// <summary>
        /// Saves where every widget is. Once the user has arranged one, the others stay where they see them too,
        /// rather than closing the gap it left.
        /// </summary>
        public void SaveLayout() => Change(s =>
        {
            foreach (KeyValuePair<string, WidgetWindow> w in _windows.Where(w => w.Value.IsPlaced)) Remember(s.For(w.Key), w.Value.Bounds);
        });

        /// <summary>One widget in an arranged layout changed size: move the ones below it out of the way.</summary>
        public void MakeRoomFor(WidgetWindow grown, PixelRect area, int gap)
        {
            List<WidgetWindow> others = _windows.Values.Where(w => w != grown && w.IsPlaced).ToList();
            PixelRect[] spots = WidgetPlacement.MakeRoom(grown.Bounds, others.Select(w => w.Bounds).ToList(), area, gap);
            for (int i = 0; i < spots.Length; i++) others[i].MoveTo(spots[i]);
            SaveLayout();
        }

        private static void Remember(WidgetState state, PixelRect spot)
        {
            state.Left = spot.Left;
            state.Top = spot.Top;
        }

        /// <summary>Stacks the widgets again if the user hasn't arranged them, after one of them changed size or the screen changed.</summary>
        public void Restack()
        {
            List<WidgetWindow> stack = Widget.Read().Where(w => Settings.For(w.Id).Left == null && _windows.ContainsKey(w.Id)).Select(w => _windows[w.Id]).ToList();
            foreach (WidgetWindow window in stack) window.IsPlaced = false; // so they don't block each other's spots
            foreach (WidgetWindow window in stack) window.Place();
        }

        private void OnPublished(object sender, EventArgs e)
        {
            Sync();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Sync()
        {
            if (!_ready) return;
            List<Widget> wanted = Widget.Read().Where(IsShown).ToList();
            bool removed = false;
            foreach (string id in _windows.Keys.ToList())
            {
                if (_windows[id].IsAlive && wanted.Any(w => w.Id == id)) continue;
                WidgetWindow old = _windows[id];
                _windows.Remove(id);
                old.CloseForGood();
                removed = true;
            }
            // Those with a saved position first, so the rest are placed around them.
            foreach (Widget widget in wanted.Where(w => !_windows.ContainsKey(w.Id)).OrderBy(w => Settings.For(w.Id).Left == null))
            {
                var window = new WidgetWindow(this, widget);
                _windows[widget.Id] = window;
                window.ShowOnDesktop();
            }
            if (removed) Restack();
        }

        public void Dispose()
        {
            _timer.Stop();
            Widget.Published.CollectionChanged -= OnPublished;
            // Cairo may stop extensions from another thread while exiting; its windows are closing by then anyway.
            if (!_timer.Dispatcher.CheckAccess()) return;
            foreach (WidgetWindow window in _windows.Values) window.CloseForGood();
            _windows.Clear();
        }
    }
}
