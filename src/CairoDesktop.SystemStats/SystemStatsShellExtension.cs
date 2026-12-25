using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using CairoDesktop.WidgetContract;
using System.Windows.Controls;

namespace CairoDesktop.SystemStats
{
    /// <summary>Adds the stats item to every menu bar and publishes a desktop widget. One <see cref="StatsService"/> feeds them all.</summary>
    public sealed class SystemStatsShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private StatsService _service;
        private SystemStatsMenuBarExtension _menuBarExtension;
        private Widget _widget;

        public SystemStatsShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _service = new StatsService(new WindowsCounters(), StatsSettings.Load(StatsSettings.DefaultPath));
            _menuBarExtension = new SystemStatsMenuBarExtension(_service);
            _app.MenuBarExtensions.Add(_menuBarExtension);
            _widget = new Widget { Id = "SystemStats", Name = "System Stats", Create = () => new StatsWidget(_service), ShowByDefault = true };
            _widget.Publish();
            _service.Start();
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
    internal sealed class SystemStatsMenuBarExtension : UserControlMenuBarExtension
    {
        private readonly StatsService _service;

        public SystemStatsMenuBarExtension(StatsService service) => _service = service;

        public override UserControl StartControl(IMenuBar host) => new StatsMenu(_service);
    }
}
