using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using System.Windows.Controls;

namespace CairoDesktop.NowPlaying
{
    /// <summary>Adds the current track to every menu bar. One <see cref="NowPlayingService"/> feeds all of them.</summary>
    public sealed class NowPlayingShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private NowPlayingService _service;
        private NowPlayingMenuBarExtension _menuBarExtension;

        public NowPlayingShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _service = new NowPlayingService(System.Windows.Application.Current.Dispatcher, NowPlayingSettings.Load(NowPlayingSettings.DefaultPath));
            _menuBarExtension = new NowPlayingMenuBarExtension(_service);
            _app.MenuBarExtensions.Add(_menuBarExtension);
            _service.Refresh();
        }

        public void Stop()
        {
            if (_menuBarExtension != null) _app.MenuBarExtensions.Remove(_menuBarExtension);
            _menuBarExtension = null;
            _service?.Dispose();
            _service = null;
        }
    }

    // Must derive from UserControlMenuBarExtension: Cairo's MenuBar only loads MenuBarExtensions.OfType<UserControlMenuBarExtension>().
    internal sealed class NowPlayingMenuBarExtension : UserControlMenuBarExtension
    {
        private readonly NowPlayingService _service;

        public NowPlayingMenuBarExtension(NowPlayingService service) => _service = service;

        public override UserControl StartControl(IMenuBar host) => new NowPlayingMenu(_service);
    }
}
