using CairoDesktop.Application.Interfaces;
using CairoDesktop.Application.Structs;
using CairoDesktop.Infrastructure.ObjectModel;
using CairoDesktop.VirusTotal.Services;
using ManagedShell.ShellFolders;
using System.Collections.Generic;
using System.IO;

namespace CairoDesktop.VirusTotal.Commands
{
    /// <summary>
    /// Checks a file against VirusTotal. Appears in Cairo's file context menus (desktop and stacks).
    /// Without a Path parameter, prompts the user to choose a file.
    /// </summary>
    public sealed class ScanWithVirusTotalCommand : ICairoCommand
    {
        private readonly VirusTotalScanService _scanService;

        public ICairoCommandInfo Info { get; } = new ScanWithVirusTotalCommandInfo();

        public ScanWithVirusTotalCommand(VirusTotalScanService scanService)
        {
            _scanService = scanService;
        }

        public bool Execute(params (string name, object value)[] parameters)
        {
            string path = null;

            foreach (var parameter in parameters)
            {
                if (parameter.name == "Path" && parameter.value is string value)
                {
                    path = value;
                }
            }

            if (string.IsNullOrEmpty(path))
            {
                _scanService.PromptForFile();
            }
            else
            {
                _scanService.ScanFile(path);
            }

            return true;
        }
    }

    public sealed class ScanWithVirusTotalCommandInfo : ICairoShellItemCommandInfo
    {
        public string Identifier => "VirusTotal.ScanFile";

        public string Description => "Checks a file against VirusTotal by its hash, optionally uploading it for analysis.";

        public string Label => "Scan with VirusTotal";

        public bool IsAvailable => true;

        private readonly List<CairoCommandParameter> _parameters = new List<CairoCommandParameter>
        {
            new CairoCommandParameter
            {
                Name = "Path",
                Description = "File to check. If omitted, the user is asked to choose one.",
                IsRequired = false
            }
        };

        public IReadOnlyCollection<CairoCommandParameter> Parameters => _parameters;

        public string LabelForShellItem(ShellItem item) => Label;

        public bool IsAvailableForShellItem(ShellItem item)
        {
            return item != null
                && item.IsFileSystem
                && !item.IsFolder
                && !string.IsNullOrEmpty(item.Path)
                && File.Exists(item.Path);
        }
    }
}
