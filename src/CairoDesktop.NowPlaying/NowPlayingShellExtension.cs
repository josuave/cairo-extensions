using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using CairoDesktop.WidgetContract;
using System.Windows.Controls;

namespace CairoDesktop.NowPlaying
{
    /// <summary>Adds the current track to every menu bar and publishes a desktop widget. One <see cref="NowPlayingService"/> feeds all of them.</summary>
    public sealed class NowPlayingShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private NowPlayingService _service;
        private NowPlayingMenuBarExtension _menuBarExtension;
        private Widget _widget;

        public NowPlayingShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _service = new NowPlayingService(System.Windows.Application.Current.Dispatcher, NowPlayingSettings.Load(NowPlayingSettings.DefaultPath));
            _menuBarExtension = new NowPlayingMenuBarExtension(_service);
            _app.MenuBarExtensions.Add(_menuBarExtension);
            _widget = new Widget { Id = "NowPlaying", Name = "Now Playing", Create = () => new NowPlayingWidget(_service), ShowByDefault = true };
            _widget.Publish();
            _service.Refresh();
        }

        public void Stop()
        {
            if (_menuBarExtension != null) _app.MenuBarExtensions.Remove(_menuBarExtension);
            _menuBarExtension = null;
            _widget?.Unpublish();
            _widget = null;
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
