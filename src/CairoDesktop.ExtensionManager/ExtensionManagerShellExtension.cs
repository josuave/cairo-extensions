using CairoDesktop.Application.Interfaces;
using System;

namespace CairoDesktop.ExtensionManager
{
    public sealed class ExtensionManagerShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private ExtensionsMenuItem _menuItem;

        public ExtensionManagerShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            var service = new ExtensionService(ExtensionPaths.Default);
            service.CleanUpReplacedFiles(); // leftovers from updates/removals before this restart
            _menuItem = new ExtensionsMenuItem(() => new ExtensionManagerWindow(service, _app));
            _app.CairoMenu.Add(_menuItem);
        }

        public void Stop()
        {
            if (_menuItem == null) return;
            _app.CairoMenu.Remove(_menuItem);
            _menuItem.Close();
            _menuItem = null;
        }
    }

    internal sealed class ExtensionsMenuItem : IMenuItem
    {
        private readonly Func<ExtensionManagerWindow> _factory;
        private ExtensionManagerWindow _window;

        public ExtensionsMenuItem(Func<ExtensionManagerWindow> factory) => _factory = factory;

        public string Header => "Extensions...";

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
