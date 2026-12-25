using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using System.Windows.Controls;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>Adds the clipboard item to every menu bar. One <see cref="ClipboardService"/> feeds all of them.</summary>
    public sealed class ClipboardHistoryShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private ClipboardService _service;
        private ClipboardMenuBarExtension _menuBarExtension;

        public ClipboardHistoryShellExtension(ICairoApplication app) => _app = app;

        public void Start()
        {
            _service = new ClipboardService(new ClipStorage(ClipStorage.DefaultFolder));
            _menuBarExtension = new ClipboardMenuBarExtension(_service);
            _app.MenuBarExtensions.Add(_menuBarExtension);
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
    internal sealed class ClipboardMenuBarExtension : UserControlMenuBarExtension
    {
        private readonly ClipboardService _service;

        public ClipboardMenuBarExtension(ClipboardService service) => _service = service;

        public override UserControl StartControl(IMenuBar host) => new ClipboardMenu(_service);
    }
}
