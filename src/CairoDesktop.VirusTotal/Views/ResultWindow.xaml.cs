using CairoDesktop.VirusTotal.Api;
using ManagedShell.Common.Helpers;
using System;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CairoDesktop.VirusTotal.Views
{
    /// <summary>
    /// Shows the progress and outcome of a single VirusTotal scan or lookup.
    /// </summary>
    public partial class ResultWindow : Window
    {
        private static readonly Brush MaliciousBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
        private static readonly Brush SuspiciousBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        private static readonly Brush CleanBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43));

        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private string _guiUrl;

        /// <summary>Raised when the user clicks the upload button.</summary>
        public event EventHandler UploadRequested;

        public CancellationToken CancellationToken => _cancellation.Token;

        public ResultWindow(string title)
        {
            InitializeComponent();
            TitleText.Text = string.IsNullOrEmpty(title) ? "VirusTotal" : title;
            Title = "VirusTotal - " + TitleText.Text;
        }

        public void SetHash(string hash)
        {
            HashText.Text = hash ?? string.Empty;
        }

        public void SetStatus(string status)
        {
            ProgressPanel.Visibility = Visibility.Visible;
            StatusText.Text = status;
            UploadButton.Visibility = Visibility.Collapsed;
        }

        public void ShowReport(VirusTotalReport report)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            UploadButton.Visibility = Visibility.Collapsed;
            VerdictPanel.Visibility = Visibility.Visible;

            if (!string.IsNullOrEmpty(report.Sha256))
            {
                SetHash(report.Sha256);
                SetLink(report.GuiUrl);
            }

            if (report.TotalEngines == 0)
            {
                VerdictText.Text = "No security vendors have analyzed this file yet.";
                VerdictText.Foreground = TitleText.Foreground;
            }
            else if (report.IsMalicious)
            {
                VerdictText.Text = $"{report.Malicious} of {report.TotalEngines} security vendors flagged this file as malicious";
                VerdictText.Foreground = MaliciousBrush;
            }
            else if (report.IsSuspicious)
            {
                VerdictText.Text = $"{report.Suspicious} of {report.TotalEngines} security vendors flagged this file as suspicious";
                VerdictText.Foreground = SuspiciousBrush;
            }
            else
            {
                VerdictText.Text = $"No security vendors flagged this file as malicious (0 of {report.TotalEngines})";
                VerdictText.Foreground = CleanBrush;
            }

            var details = new StringBuilder();
            details.Append($"Malicious: {report.Malicious}   Suspicious: {report.Suspicious}   Undetected: {report.Undetected}   Harmless: {report.Harmless}");
            if (!string.IsNullOrEmpty(report.ThreatLabel))
            {
                details.AppendLine().Append("Threat label: ").Append(report.ThreatLabel);
            }
            if (!string.IsNullOrEmpty(report.Name))
            {
                details.AppendLine().Append("Known as: ").Append(report.Name);
            }
            if (report.AnalysisDate.HasValue)
            {
                details.AppendLine().Append("Last analyzed: ").Append(report.AnalysisDate.Value.ToString("g"));
            }
            DetailsText.Text = details.ToString();

            if (report.Detections.Count > 0)
            {
                DetectionsList.ItemsSource = report.Detections;
                DetectionsList.Visibility = Visibility.Visible;
            }
            else
            {
                DetectionsList.Visibility = Visibility.Collapsed;
            }
        }

        public void ShowNotFound(string hash, bool canUpload, string message)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            VerdictPanel.Visibility = Visibility.Visible;
            VerdictText.Text = "VirusTotal has no record of this file.";
            VerdictText.Foreground = TitleText.Foreground;
            DetailsText.Text = message;
            UploadButton.Visibility = canUpload ? Visibility.Visible : Visibility.Collapsed;
            OpenButton.Visibility = Visibility.Collapsed;
        }

        public void ShowError(string message)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            UploadButton.Visibility = Visibility.Collapsed;
            VerdictPanel.Visibility = Visibility.Visible;
            VerdictText.Text = "Unable to check this file";
            VerdictText.Foreground = MaliciousBrush;
            DetailsText.Text = message;
        }

        public void SetFooter(string text)
        {
            FooterText.Text = text;
            FooterText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        public void SetLink(string url)
        {
            _guiUrl = url;
            OpenButton.Visibility = string.IsNullOrEmpty(url) ? Visibility.Collapsed : Visibility.Visible;
        }

        protected override void OnClosed(EventArgs e)
        {
            _cancellation.Cancel();
            base.OnClosed(e);
        }

        private void UploadButton_Click(object sender, RoutedEventArgs e)
        {
            UploadButton.Visibility = Visibility.Collapsed;
            UploadRequested?.Invoke(this, EventArgs.Empty);
        }

        private void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_guiUrl))
            {
                ShellHelper.StartProcess(_guiUrl);
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        }
    }
}
