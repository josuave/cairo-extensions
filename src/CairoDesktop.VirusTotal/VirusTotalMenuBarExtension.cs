using CairoDesktop.Application.Interfaces;
using CairoDesktop.Infrastructure.ObjectModel;
using CairoDesktop.VirusTotal.Services;
using CairoDesktop.VirusTotal.Views;
using System.Windows.Controls;

namespace CairoDesktop.VirusTotal
{
    internal sealed class VirusTotalMenuBarExtension : UserControlMenuBarExtension
    {
        private readonly VirusTotalScanService _scanService;

        public VirusTotalMenuBarExtension(VirusTotalScanService scanService)
        {
            _scanService = scanService;
        }

        public override UserControl StartControl(IMenuBar host)
        {
            return new VirusTotalMenuExtra(_scanService);
        }
    }
}
