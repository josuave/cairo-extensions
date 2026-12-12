using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using System;

namespace CairoDesktop.ThemeManager
{
    public sealed class ThemeManagerShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private readonly IThemeService _themeService;
        private readonly Settings _settings;
        private ThemesMenuItem _menuItem;

        public ThemeManagerShellExtension(ICairoApplication app, IThemeService themeService, Settings settings)
        {
            _app = app;
            _themeService = themeService;
            _settings = settings;
        }

        public void Start()
        {
            var service = new ThemeRepoService(ThemePaths.Default);
            _menuItem = new ThemesMenuItem(() => new ThemeManagerWindow(service, _themeService, _settings, _app));
            _app.CairoMenu.Add(_menuItem);
        }

        public void Stop()
        {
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
        private readonly Func<ThemeManagerWindow> _factory;
        private ThemeManagerWindow _window;

        public ThemesMenuItem(Func<ThemeManagerWindow> factory) => _factory = factory;

        public string Header => "Themes...";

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
