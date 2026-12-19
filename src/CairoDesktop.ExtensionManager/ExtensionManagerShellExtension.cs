using CairoDesktop.Application.Interfaces;
using CairoDesktop.ManagerCommon;
using System;

namespace CairoDesktop.ExtensionManager
{
    public sealed class ExtensionManagerShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private ExtensionsMenuItem _menuItem;
        private BackgroundUpdateChecker<ExtensionPackage> _updates;

        public ExtensionManagerShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            var service = new ExtensionService(ExtensionPaths.Default);
            service.CleanUpReplacedFiles(); // leftovers from updates/removals before this restart
            _updates = new BackgroundUpdateChecker<ExtensionPackage>(service.CheckUpdatesAsync,
                UpdateCheckSettings.Load(service.Paths.CairoDataFolder));
            _menuItem = new ExtensionsMenuItem(() => new ExtensionManagerWindow(service, _app, _updates));
            _updates.Changed += () => _menuItem?.SetHeader(_updates.MenuHeader(ExtensionsMenuItem.BaseHeader));
            _app.CairoMenu.Add(_menuItem);
            _updates.Start();
        }

        public void Stop()
        {
            _updates?.Dispose();
            _updates = null;
            if (_menuItem == null) return;
            _app.CairoMenu.Remove(_menuItem);
            _menuItem.Close();
            _menuItem = null;
        }
    }

    internal sealed class ExtensionsMenuItem : IMenuItem
    {
        public const string BaseHeader = "Extensions...";

        private readonly Func<ExtensionManagerWindow> _factory;
        private ExtensionManagerWindow _window;

        public ExtensionsMenuItem(Func<ExtensionManagerWindow> factory) => _factory = factory;

        public string Header { get; private set; } = BaseHeader;

        /// <summary>Shows the update count in the Cairo menu, including a menu Cairo has already built.</summary>
        public void SetHeader(string header)
        {
            string old = Header;
            Header = header;
            CairoMenuHeaders.Retitle(old, header);
        }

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
