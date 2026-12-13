using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ExtensionMethods;
using CairoDesktop.VirusTotal.Services;
using System.Collections.Generic;

namespace CairoDesktop.VirusTotal
{
    /// <summary>
    /// Adds the VirusTotal menu extra to every menu bar.
    /// </summary>
    public sealed class VirusTotalShellExtension : IShellExtension
    {
        private readonly ICairoApplication _cairoApplication;
        private readonly VirusTotalScanService _scanService;
        private List<IMenuBarExtension> _menuExtras = new List<IMenuBarExtension>();

        public VirusTotalShellExtension(ICairoApplication cairoApplication, VirusTotalScanService scanService)
        {
            _cairoApplication = cairoApplication;
            _scanService = scanService;
        }

        public void Start()
        {
            _menuExtras.Add(new VirusTotalMenuBarExtension(_scanService));
            _menuExtras.AddTo(_cairoApplication.MenuBarExtensions);
        }

        public void Stop()
        {
            _menuExtras.RemoveFrom(_cairoApplication.MenuBarExtensions);
            _menuExtras.Clear();
        }
    }
}
