using CairoDesktop.Application.Interfaces;
using CairoDesktop.VirusTotal.Commands;
using CairoDesktop.VirusTotal.Services;
using System.ComponentModel.Composition;

namespace CairoDesktop.VirusTotal
{
    /// <summary>
    /// Entry point discovered by Cairo's DependencyLoader (MEF) in the Extensions folders.
    /// </summary>
    [Export(typeof(IDependencyRegistrant))]
    public sealed class VirusTotalDependencyRegistrant : IDependencyRegistrant
    {
        public void Register(IDependencyRegistrar registrar)
        {
            registrar.AddSingleton<VirusTotalSettings>();
            registrar.AddSingleton<VirusTotalScanService>();

            registrar.AddSingleton<IShellExtension, VirusTotalShellExtension>();

            registrar.AddSingleton<ICairoCommand, ScanWithVirusTotalCommand>();
            registrar.AddSingleton<ICairoCommand, LookUpHashOnVirusTotalCommand>();
            registrar.AddSingleton<ICairoCommand, OpenVirusTotalSettingsCommand>();
        }
    }
}
