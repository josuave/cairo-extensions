using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using CairoDesktop.ManagerCommon;
using System;
using System.IO;

namespace CairoDesktop.ThemeManager
{
    public sealed class ThemeManagerShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private readonly IThemeService _themeService;
        private readonly Settings _settings;
        private ThemesMenuItem _menuItem;
        private BackgroundUpdateChecker<string> _updates;

        public ThemeManagerShellExtension(ICairoApplication app, IThemeService themeService, Settings settings)
        {
            _app = app;
            _themeService = themeService;
            _settings = settings;
        }

        public void Start()
        {
            var service = new ThemeRepoService(ThemePaths.Default);
            _updates = new BackgroundUpdateChecker<string>(service.CheckUpdatesAsync,
                UpdateCheckSettings.Load(Path.GetDirectoryName(service.Paths.ThemesFolder)));
            _menuItem = new ThemesMenuItem(() => new ThemeManagerWindow(service, _themeService, _settings, _app, _updates));
            _updates.Changed += () => _menuItem?.SetHeader(_updates.MenuHeader(ThemesMenuItem.BaseHeader));
            _app.CairoMenu.Add(_menuItem);
            _updates.Start();
        }

        public void Stop()
        {
            _updates?.Dispose();
            _updates = null;
            if (_menuItem != null)
            {
                _app.CairoMenu.Remove(_menuItem);
                _menuItem.Close();
                _menuItem = null;
            }
        }
    }

    internal sealed class ThemesMenuItem : IMenuItem
    {
        public const string BaseHeader = "Themes...";

        private readonly Func<ThemeManagerWindow> _factory;
        private ThemeManagerWindow _window;

        public ThemesMenuItem(Func<ThemeManagerWindow> factory) => _factory = factory;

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
