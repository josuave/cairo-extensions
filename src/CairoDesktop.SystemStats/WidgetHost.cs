using System;

namespace CairoDesktop.SystemStats
{
    /// <summary>Shows, hides and updates the desktop widget as the settings say.</summary>
    internal sealed class WidgetHost : IDisposable
    {
        private readonly StatsService _service;
        private StatsWidget _widget;

        public WidgetHost(StatsService service)
        {
            _service = service;
            // The first sample comes seconds after startup, when Cairo's theme and desktop are ready for a window.
            _service.Sampled += OnSampled;
            _service.SettingsChanged += OnSettingsChanged;
        }

        private void OnSampled(object sender, EventArgs e)
        {
            // Windows destroys the widget along with the desktop window when Explorer restarts: make a new one.
            if (_widget != null && !_widget.IsAlive) CloseWidget();
            if (_widget == null) ShowIfWanted();
            else _widget.ShowLatest();
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            if (!_service.Settings.ShowWidget) CloseWidget();
            else if (_widget == null) ShowIfWanted();
            else _widget.ApplySettings();
        }

        private void ShowIfWanted()
        {
            if (!_service.Settings.ShowWidget) return;
            _widget = new StatsWidget(_service);
            _widget.ShowOnDesktop();
        }

        private void CloseWidget()
        {
            StatsWidget old = _widget;
            _widget = null;
            old?.CloseForGood();
        }

        public void Dispose()
        {
            _service.Sampled -= OnSampled;
            _service.SettingsChanged -= OnSettingsChanged;
            // Cairo may stop extensions from another thread while exiting; its windows are closing by then anyway.
            if (_widget != null && _widget.Dispatcher.CheckAccess()) CloseWidget();
        }
    }
}
