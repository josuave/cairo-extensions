using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using System.Windows.Controls;

namespace CairoDesktop.SystemStats
{
    /// <summary>Adds the stats item to every menu bar and the widget to the desktop. One <see cref="StatsService"/> feeds them all.</summary>
    public sealed class SystemStatsShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private StatsService _service;
        private SystemStatsMenuBarExtension _menuBarExtension;
        private WidgetHost _widget;

        public SystemStatsShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _service = new StatsService(new WindowsCounters(), StatsSettings.Load(StatsSettings.DefaultPath));
            _menuBarExtension = new SystemStatsMenuBarExtension(_service);
            _app.MenuBarExtensions.Add(_menuBarExtension);
            _widget = new WidgetHost(_service);
            _service.Start();
        }

        public void Stop()
        {
            if (_menuBarExtension != null) _app.MenuBarExtensions.Remove(_menuBarExtension);
            _menuBarExtension = null;
            _widget?.Dispose();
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
