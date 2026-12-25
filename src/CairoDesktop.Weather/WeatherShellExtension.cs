using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using CairoDesktop.WidgetContract;
using System.Windows.Controls;

namespace CairoDesktop.Weather
{
    /// <summary>Adds the weather item to every menu bar and publishes a desktop widget. One <see cref="WeatherService"/> feeds all of them.</summary>
    public sealed class WeatherShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private WeatherService _service;
        private WeatherMenuBarExtension _menuBarExtension;
        private WeatherSettingsWindow _settingsWindow;
        private Widget _widget;

        public WeatherShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _service = new WeatherService(WeatherSettings.Load(WeatherSettings.DefaultPath));
            _menuBarExtension = new WeatherMenuBarExtension(_service, ShowSettings);
            _app.MenuBarExtensions.Add(_menuBarExtension);
            _widget = new Widget { Id = "Weather", Name = "Weather", Create = () => new WeatherWidget(_service), OpenSettings = ShowSettings, ShowByDefault = true };
            _widget.Publish();
            _service.Start();
        }

        public void Stop()
        {
            if (_menuBarExtension != null) _app.MenuBarExtensions.Remove(_menuBarExtension);
            _menuBarExtension = null;
            _widget?.Unpublish();
            _widget = null;
            _settingsWindow?.Close();
            _service?.Dispose();
            _service = null;
        }

        private void ShowSettings()
        {
            if (_service == null) return;
            if (_settingsWindow == null)
            {
                _settingsWindow = new WeatherSettingsWindow(_service);
                _settingsWindow.Closed += (s, e) => _settingsWindow = null;
                _settingsWindow.Show();
            }
            _settingsWindow.Activate();
        }
    }

    // Must derive from UserControlMenuBarExtension: Cairo's MenuBar only loads MenuBarExtensions.OfType<UserControlMenuBarExtension>().
    internal sealed class WeatherMenuBarExtension : UserControlMenuBarExtension
    {
        private readonly WeatherService _service;
        private readonly System.Action _showSettings;

        public WeatherMenuBarExtension(WeatherService service, System.Action showSettings)
        {
            _service = service;
            _showSettings = showSettings;
        }

        public override UserControl StartControl(IMenuBar host) => new WeatherMenu(_service, _showSettings);
    }
}
