using CairoDesktop.VirusTotal.Services;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CairoDesktop.VirusTotal.Views
{
    public partial class VirusTotalMenuExtra : UserControl
    {
        // Community keys allow 4 requests per minute; don't fan out a large drop.
        private const int MaxDroppedFiles = 4;

        private readonly VirusTotalScanService _scanService;

        public VirusTotalMenuExtra(VirusTotalScanService scanService)
        {
            _scanService = scanService;
            InitializeComponent();
        }

        private void ScanFile_Click(object sender, RoutedEventArgs e) => _scanService.PromptForFile();

        private void LookUpHash_Click(object sender, RoutedEventArgs e) => _scanService.PromptForHash();

        private void Settings_Click(object sender, RoutedEventArgs e) => _scanService.ShowSettings();

        private void UserControl_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        }

        private void UserControl_Drop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] paths))
            {
                return;
            }

            foreach (string path in paths.Where(File.Exists).Take(MaxDroppedFiles))
            {
                _scanService.ScanFile(path);
            }

            e.Handled = true;
        }
    }
}
