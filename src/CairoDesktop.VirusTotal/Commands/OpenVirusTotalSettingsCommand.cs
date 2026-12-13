using CairoDesktop.Application.Interfaces;
using CairoDesktop.Application.Structs;
using CairoDesktop.VirusTotal.Services;
using System.Collections.Generic;

namespace CairoDesktop.VirusTotal.Commands
{
    public sealed class OpenVirusTotalSettingsCommand : ICairoCommand
    {
        private readonly VirusTotalScanService _scanService;

        public ICairoCommandInfo Info { get; } = new OpenVirusTotalSettingsCommandInfo();

        public OpenVirusTotalSettingsCommand(VirusTotalScanService scanService)
        {
            _scanService = scanService;
        }

        public bool Execute(params (string name, object value)[] parameters)
        {
            _scanService.ShowSettings();
            return true;
        }
    }

    public sealed class OpenVirusTotalSettingsCommandInfo : ICairoCommandInfo
    {
        public string Identifier => "VirusTotal.OpenSettings";

        public string Description => "Opens the VirusTotal extension settings, where the API key is configured.";

        public string Label => "VirusTotal Settings...";

        public bool IsAvailable => true;

        public IReadOnlyCollection<CairoCommandParameter> Parameters { get; } = new List<CairoCommandParameter>();
    }
}
