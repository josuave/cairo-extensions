using CairoDesktop.VirusTotal.Services;
using ManagedShell.Common.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace CairoDesktop.VirusTotal.Views
{
    public partial class SettingsControl : UserControl
    {
        private bool _forgetKey;

        public SettingsControl(VirusTotalSettings settings)
        {
            InitializeComponent();

            AllowUploadCheckBox.IsChecked = settings.UploadPolicy == UploadPolicy.Ask;
            UpdateKeyStatus(settings.HasApiKey);

            Loaded += (_, __) => ApiKeyBox.Focus();
        }

        /// <summary>The newly entered key, or null to keep the existing one.</summary>
        public string EnteredApiKey => string.IsNullOrWhiteSpace(ApiKeyBox.Password) ? null : ApiKeyBox.Password.Trim();

        public bool ForgetKey => _forgetKey && EnteredApiKey == null;

        public UploadPolicy SelectedUploadPolicy => AllowUploadCheckBox.IsChecked == true ? UploadPolicy.Ask : UploadPolicy.Never;

        private void UpdateKeyStatus(bool hasKey)
        {
            KeyStatusText.Text = hasKey
                ? "A key is saved (encrypted for your Windows account). Leave blank to keep it."
                : "No key saved. A free community key allows 4 lookups per minute and 500 per day.";
            ForgetKeyLink.IsEnabled = hasKey;
        }

        private void ForgetKeyLink_Click(object sender, RoutedEventArgs e)
        {
            _forgetKey = true;
            ApiKeyBox.Clear();
            UpdateKeyStatus(false);
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            ShellHelper.StartProcess(e.Uri.AbsoluteUri);
            e.Handled = true;
        }
    }
}
