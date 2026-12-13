using System.Windows;
using System.Windows.Controls;

namespace CairoDesktop.VirusTotal.Views
{
    public partial class HashInputControl : UserControl
    {
        public HashInputControl()
        {
            InitializeComponent();

            Loaded += (_, __) =>
            {
                // Pre-fill from the clipboard when it looks like a hash
                try
                {
                    string clip = Clipboard.ContainsText() ? Clipboard.GetText()?.Trim() : null;
                    if (Api.VirusTotalClient.IsValidHash(clip))
                    {
                        HashBox.Text = clip;
                        HashBox.SelectAll();
                    }
                }
                catch
                {
                    // Clipboard may be locked by another process
                }

                HashBox.Focus();
            };
        }

        public string Hash => HashBox.Text?.Trim();
    }
}
