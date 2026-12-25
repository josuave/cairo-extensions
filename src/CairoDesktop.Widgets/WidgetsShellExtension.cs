using CairoDesktop.Application.Interfaces;
using CairoDesktop.WidgetContract;
using System;

namespace CairoDesktop.Widgets
{
    /// <summary>Shows the widgets that extensions publish, and adds "Widgets..." to the Cairo menu to pick them.</summary>
    public sealed class WidgetsShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private WidgetHost _host;
        private WidgetsMenuItem _menuItem;
        private Widget _clock;

        public WidgetsShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _clock = new Widget { Id = "Clock", Name = "Clock", Create = () => new ClockWidget(), ShowByDefault = true };
            _clock.Publish();
            _host = new WidgetHost(WidgetsSettings.Load(WidgetsSettings.DefaultPath));
            _menuItem = new WidgetsMenuItem(() => new WidgetsWindow(_host));
            _app.CairoMenu.Add(_menuItem);
            _host.Start();
        }

        public void Stop()
        {
            if (_menuItem != null)
            {
                _app.CairoMenu.Remove(_menuItem);
                _menuItem.Close();
                _menuItem = null;
            }
            _host?.Dispose();
            _host = null;
            _clock?.Unpublish();
            _clock = null;
        }
    }

    internal sealed class WidgetsMenuItem : IMenuItem
    {
        private readonly Func<WidgetsWindow> _factory;
        private WidgetsWindow _window;

        public WidgetsMenuItem(Func<WidgetsWindow> factory) => _factory = factory;

        public string Header => "Widgets...";

        public void MenuItem_Click<TEventArgs>(object sender, TEventArgs e) where TEventArgs : EventArgs
        {
            if (_window == null)
            {
                _window = _factory();
                _window.Closed += (s, a) => _window = null;
                _window.Show();
            }
            _window.Activate();
        }

        public void Close() => _window?.Close();
    }
}
