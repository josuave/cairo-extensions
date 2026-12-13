using CairoDesktop.Application.Interfaces;
using CairoDesktop.Application.Structs;
using CairoDesktop.VirusTotal.Api;
using CairoDesktop.VirusTotal.Services;
using System.Collections.Generic;

namespace CairoDesktop.VirusTotal.Commands
{
    /// <summary>
    /// Looks up an MD5, SHA-1 or SHA-256 hash on VirusTotal. Without a Hash parameter, prompts for one.
    /// </summary>
    public sealed class LookUpHashOnVirusTotalCommand : ICairoCommand
    {
        private readonly VirusTotalScanService _scanService;

        public ICairoCommandInfo Info { get; } = new LookUpHashOnVirusTotalCommandInfo();

        public LookUpHashOnVirusTotalCommand(VirusTotalScanService scanService)
        {
            _scanService = scanService;
        }

        public bool Execute(params (string name, object value)[] parameters)
        {
            string hash = null;

            foreach (var parameter in parameters)
            {
                if (parameter.name == "Hash" && parameter.value is string value)
                {
                    hash = value;
                }
            }

            if (string.IsNullOrEmpty(hash))
            {
                _scanService.PromptForHash();
                return true;
            }

            if (!VirusTotalClient.IsValidHash(hash))
            {
                return false;
            }

            _scanService.LookUpHash(hash);
            return true;
        }
    }

    public sealed class LookUpHashOnVirusTotalCommandInfo : ICairoCommandInfo
    {
        public string Identifier => "VirusTotal.LookUpHash";

        public string Description => "Looks up an MD5, SHA-1 or SHA-256 hash on VirusTotal.";

        public string Label => "Look Up Hash on VirusTotal...";

        public bool IsAvailable => true;

        private readonly List<CairoCommandParameter> _parameters = new List<CairoCommandParameter>
        {
            new CairoCommandParameter
            {
                Name = "Hash",
                Description = "Hash to look up. If omitted, the user is asked to enter one.",
                IsRequired = false
            }
        };

        public IReadOnlyCollection<CairoCommandParameter> Parameters => _parameters;
    }
}
