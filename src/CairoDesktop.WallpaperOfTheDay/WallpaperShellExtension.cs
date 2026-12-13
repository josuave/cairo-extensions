using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using CairoDesktop.Infrastructure.ObjectModel;
using System.ComponentModel.Composition;
using System.Windows.Controls;

namespace CairoDesktop.WallpaperOfTheDay
{
    /// <summary>Entry point discovered by Cairo's MEF DirectoryCatalog in the Extensions folder.</summary>
    [Export(typeof(IDependencyRegistrant))]
    public sealed class WallpaperRegistrant : IDependencyRegistrant
    {
        public void Register(IDependencyRegistrar registrar)
        {
            registrar.AddSingleton<IShellExtension, WallpaperShellExtension>();
        }
    }

    /// <summary>Adds the wallpaper item to every menu bar. One <see cref="WallpaperService"/> feeds all of them.</summary>
    public sealed class WallpaperShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private readonly Settings _cairoSettings;
        private WallpaperService _service;
        private WallpaperMenuBarExtension _menuBarExtension;
        private WallpaperSettingsWindow _settingsWindow;

        public WallpaperShellExtension(ICairoApplication app, Settings cairoSettings)
        {
            _app = app;
            _cairoSettings = cairoSettings;
        }

        public void Start()
        {
            _service = new WallpaperService(WallpaperSettings.Load(WallpaperSettings.DefaultPath), _cairoSettings);
            _menuBarExtension = new WallpaperMenuBarExtension(_service, ShowSettings);
            _app.MenuBarExtensions.Add(_menuBarExtension);
            _service.Start();
        }

        public void Stop()
        {
            if (_menuBarExtension != null) _app.MenuBarExtensions.Remove(_menuBarExtension);
            _menuBarExtension = null;
            _settingsWindow?.Close();
            _service?.Dispose();
            _service = null;
        }

        private void ShowSettings()
        {
            if (_service == null) return;
            if (_settingsWindow == null)
            {
                _settingsWindow = new WallpaperSettingsWindow(_service);
                _settingsWindow.Closed += (s, e) => _settingsWindow = null;
                _settingsWindow.Show();
            }
            _settingsWindow.Activate();
        }
    }

    // Must derive from UserControlMenuBarExtension: Cairo's MenuBar only loads MenuBarExtensions.OfType<UserControlMenuBarExtension>().
    internal sealed class WallpaperMenuBarExtension : UserControlMenuBarExtension
    {
        private readonly WallpaperService _service;
        private readonly System.Action _showSettings;

        public WallpaperMenuBarExtension(WallpaperService service, System.Action showSettings)
        {
            _service = service;
            _showSettings = showSettings;
        }

        public override UserControl StartControl(IMenuBar host) => new WallpaperMenu(_service, _showSettings);
    }
}
