using CairoDesktop.Application.Interfaces;
using CairoDesktop.ManagerCommon;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CairoDesktop.ExtensionManager
{
    /// <summary>Same look as the Theme Manager: drawn with the current Cairo theme's brushes.</summary>
    internal sealed class ExtensionManagerWindow : Window
    {
        private readonly ExtensionService _service;
        private readonly ICairoApplication _app;
        private readonly BackgroundUpdateChecker<ExtensionPackage> _checker;

        private readonly Border _base = new Border();
        private readonly TextBox _input = new TextBox();
        private readonly TextBlock _inputHint = new TextBlock { Text = @"owner/repo  or  C:\path\to\Extension.zip", IsHitTestVisible = false };
        private readonly ListBox _list = new ListBox();
        private readonly TextBlock _subtitle = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _tokenButton;
        private readonly Button _restartButton;
        private readonly List<Button> _busyButtons = new List<Button>();
        private Dictionary<string, ExtensionPackage> _updates = new Dictionary<string, ExtensionPackage>(StringComparer.OrdinalIgnoreCase);

        public ExtensionManagerWindow(ExtensionService service, ICairoApplication app, BackgroundUpdateChecker<ExtensionPackage> checker)
        {
            _service = service;
            _app = app;
            _checker = checker;
            _updates = checker.Snapshot();

            Title = "Cairo Extension Manager";
            Width = 820;
            Height = 580;
            MinWidth = 600;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            _base.Background = BaseBrush();

            // ---- header ----
            var title = new TextBlock { Text = "Extensions", FontSize = 22, FontWeight = FontWeights.SemiBold };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            _subtitle.Opacity = 0.75;
            _subtitle.Margin = new Thickness(0, 2, 0, 0);
            _subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            var headerText = new StackPanel();
            headerText.Children.Add(title);
            headerText.Children.Add(_subtitle);
            var header = new Border { Padding = new Thickness(22, 16, 22, 14), BorderThickness = new Thickness(0, 0, 0, 2), Child = headerText };
            header.SetResourceReference(Border.BackgroundProperty, "MenuBarBackground");
            header.SetResourceReference(Border.BorderBrushProperty, "MenuTopBorderBrush");
            DockPanel.SetDock(header, Dock.Top);

            // ---- install row ----
            _input.Style = (Style)Resources["TmTextBox"];
            _inputHint.Margin = new Thickness(11, 0, 0, 0);
            _inputHint.VerticalAlignment = VerticalAlignment.Center;
            _inputHint.Opacity = 0.5;
            _inputHint.SetResourceReference(TextBlock.ForegroundProperty, "SearchResultText");
            _input.TextChanged += (s, e) => _inputHint.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var inputHost = new Grid();
            inputHost.Children.Add(_input);
            inputHost.Children.Add(_inputHint);
            var installButton = Busy(Accent("Install"));
            installButton.IsDefault = true;
            installButton.Margin = new Thickness(8, 0, 0, 0);
            installButton.Click += async (s, e) => await Install(_input.Text);
            var fromFile = Busy(Plain("From file..."));
            fromFile.Margin = new Thickness(8, 0, 0, 0);
            fromFile.Click += async (s, e) => await InstallFromFile();
            var install = new DockPanel { Margin = new Thickness(22, 16, 22, 10) };
            DockPanel.SetDock(fromFile, Dock.Right);
            DockPanel.SetDock(installButton, Dock.Right);
            install.Children.Add(fromFile);
            install.Children.Add(installButton);
            install.Children.Add(inputHost);
            DockPanel.SetDock(install, Dock.Top);

            // ---- footer ----
            _tokenButton = Link("");
            _tokenButton.Click += (s, e) => EditToken();
            var openFolder = Link("Open folder");
            openFolder.Click += (s, e) => OpenFolder();
            _restartButton = Plain("Restart Cairo");
            _restartButton.Margin = new Thickness(8, 0, 0, 0);
            _restartButton.Click += (s, e) => _app.RestartCairo();
            var footerButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            footerButtons.Children.Add(_tokenButton);
            footerButtons.Children.Add(openFolder);
            footerButtons.Children.Add(_restartButton);
            var footerGrid = new DockPanel();
            DockPanel.SetDock(footerButtons, Dock.Right);
            footerGrid.Children.Add(footerButtons);
            _status.Opacity = 0.8;
            _status.Margin = new Thickness(0, 0, 12, 0);
            footerGrid.Children.Add(_status);
            var footer = new Border { Padding = new Thickness(22, 12, 22, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = footerGrid };
            footer.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            DockPanel.SetDock(footer, Dock.Bottom);

            // ---- body ----
            _list.Style = (Style)Resources["TmList"];
            _list.ItemTemplate = (DataTemplate)Resources["ExtensionTemplate"];
            var check = Busy(Plain("Check for updates"));
            var update = Busy(Plain("Update"));
            var remove = Busy(Plain("Remove"));
            check.Click += async (s, e) => await CheckUpdates();
            update.Click += async (s, e) => await UpdateSelected();
            remove.Click += (s, e) => RemoveSelected();
            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            buttons.Children.Add(check);
            buttons.Children.Add(update);
            buttons.Children.Add(remove);
            var label = new TextBlock { Text = "INSTALLED", Style = (Style)Resources["TmSectionLabel"] };
            var body = new DockPanel { Margin = new Thickness(22, 6, 22, 12) };
            DockPanel.SetDock(label, Dock.Top);
            DockPanel.SetDock(buttons, Dock.Bottom);
            body.Children.Add(label);
            body.Children.Add(buttons);
            body.Children.Add(_list);

            var dock = new DockPanel();
            dock.Children.Add(header);
            dock.Children.Add(footer);
            dock.Children.Add(install);
            dock.Children.Add(body);
            var surface = new Border { Child = dock };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            _base.Child = surface;
            Content = _base;

            // Stable AutomationIds for UI tests (tests/CairoExtensions.E2E).
            Id(this, "ExtensionManagerWindow");
            Id(_input, "ExtensionInput");
            Id(installButton, "InstallButton");
            Id(fromFile, "FromFileButton");
            Id(_list, "ExtensionList");
            Id(check, "CheckUpdatesButton");
            Id(update, "UpdateButton");
            Id(remove, "RemoveButton");
            Id(_tokenButton, "TokenButton");
            Id(openFolder, "OpenFolderButton");
            Id(_restartButton, "RestartButton");
            Id(_status, "StatusText");
            Id(_subtitle, "SubtitleText");

            UpdateTokenButton();
            Refresh();
            SetStatus(_updates.Count > 0 ? UpdatesAvailableText() : "Extensions install to " + _service.Paths.ExtensionsFolder);

            // The background check can finish while the window is open.
            Action onUpdates = () =>
            {
                _updates = _checker.Snapshot();
                Refresh();
            };
            _checker.Changed += onUpdates;
            Closed += (s, e) => _checker.Changed -= onUpdates;
        }

        private string UpdatesAvailableText() =>
            $"Updates available: {string.Join(", ", _updates.Select(u => $"{u.Key} {u.Value.Version}"))}.";

        // ---------- actions ----------

        private async Task Install(string input)
        {
            input = (input ?? "").Trim();
            if (input.Length == 0) { SetStatus("Enter a GitHub repo or a file path first."); return; }

            await Run("Looking up " + input + "...", async () =>
            {
                List<ExtensionPackage> packages = await _service.FindPackagesAsync(input);

                List<ExtensionPackage> chosen = packages.Count == 1
                    ? packages
                    : ManagerDialogs.Pick(this, _base.Background, "Choose extensions",
                        $"{packages.First().Owner}/{packages.First().Repo} {packages.First().Version} has {packages.Count} extensions for this Cairo.",
                        packages, p => p.Label);
                if (chosen == null || chosen.Count == 0) { SetStatus("Nothing installed."); return; }

                var names = string.Join(", ", chosen.Select(p => p.Name));
                var confirm = MessageBox.Show(this,
                    "Extensions run inside Cairo with full access to your Windows account.\n" +
                    "Only install extensions from people you trust.\n\nInstall " + names + "?",
                    "Install extension?", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                if (confirm != MessageBoxResult.OK) { SetStatus("Nothing installed."); return; }

                var messages = new List<string>();
                foreach (ExtensionPackage p in chosen)
                    messages.Add(await _service.InstallAsync(p));
                _input.Clear();
                Refresh(chosen.First().Name);
                SetStatus(string.Join(" ", messages) + " Restart Cairo to load.");
            });
        }

        private async Task InstallFromFile()
        {
            var dlg = new OpenFileDialog { Filter = "Cairo extensions (*.zip;*.dll)|*.zip;*.dll", Title = "Install extension from file" };
            if (dlg.ShowDialog(this) == true) await Install(dlg.FileName);
        }

        private async Task CheckUpdates()
        {
            await Run("Checking for updates...", async () =>
            {
                _updates = await _service.CheckUpdatesAsync();
                _checker.Set(_updates);
                Refresh();
                SetStatus(_updates.Count == 0 ? "Everything installed from GitHub is up to date." : UpdatesAvailableText());
            });
        }

        private async Task UpdateSelected()
        {
            if (!(_list.SelectedItem is ExtensionRow row) || row.Info.Managed == null) { SetStatus("Select an extension installed from GitHub or a file."); return; }
            await Run("Updating " + row.Title + "...", async () =>
            {
                InstalledExtension e = row.Info.Managed;
                string message;
                if (e.SourceKind == "file")
                {
                    message = await _service.ReinstallFromFileAsync(e);
                }
                else
                {
                    if (!_updates.TryGetValue(e.Name, out ExtensionPackage p))
                    {
                        _updates = await _service.CheckUpdatesAsync();
                        if (!_updates.TryGetValue(e.Name, out p)) { SetStatus($"{e.Name} {e.Version} is the latest release."); return; }
                    }
                    message = await _service.InstallAsync(p);
                    _updates.Remove(e.Name);
                    _checker.Remove(e.Name);
                }
                Refresh(e.Name);
                SetStatus(message + " Restart Cairo to load it.");
            });
        }

        private void RemoveSelected()
        {
            if (!(_list.SelectedItem is ExtensionRow row)) { SetStatus("Select an extension to remove."); return; }
            if (!row.Info.Removable) { SetStatus(row.Info.State == ExtensionState.BuiltIn ? $"{row.Title} is built into Cairo." : $"{row.Title} is already removed."); return; }
            var confirm = MessageBox.Show(this, $"Remove {row.Title}? Cairo unloads it on the next restart.",
                "Remove extension?", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK) return;
            try
            {
                string message = _service.Remove(row.Info);
                _updates.Remove(row.Title);
                _checker.Remove(row.Title);
                Refresh(row.Title);
                SetStatus(message);
            }
            catch (Exception ex)
            {
                SetStatus("Remove failed: " + ex.Message);
            }
        }

        private void EditToken()
        {
            if (ManagerDialogs.EditToken(this, _base.Background, _service.SetToken))
            {
                UpdateTokenButton();
                SetStatus(_service.HasToken ? "GitHub token saved." : "GitHub token cleared.");
            }
        }

        private void OpenFolder()
        {
            Directory.CreateDirectory(_service.Paths.ExtensionsFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _service.Paths.ExtensionsFolder + "\"") { UseShellExecute = true });
        }

        // ---------- view ----------

        private void Refresh(string select = null)
        {
            string keep = select ?? (_list.SelectedItem as ExtensionRow)?.Title;
            List<ExtensionRow> rows;
            try
            {
                rows = _service.List().Select(i => new ExtensionRow(i, _updates.TryGetValue(i.Name, out var u) ? u.Version : null)).ToList();
            }
            catch (Exception ex)
            {
                rows = new List<ExtensionRow>();
                SetStatus("Could not read extensions: " + ex.Message);
            }
            _list.ItemsSource = rows;
            _list.SelectedItem = rows.FirstOrDefault(r => string.Equals(r.Title, keep, StringComparison.OrdinalIgnoreCase)) ?? rows.FirstOrDefault();

            bool pending = _service.RestartPending;
            _restartButton.Style = (Style)Resources[pending ? "TmAccentButton" : "TmButton"];
            _subtitle.Text = pending
                ? "Restart Cairo to finish your changes."
                : $"Cairo runs on {RuntimeTarget.Description}. Changes take effect after Restart Cairo.";
        }

        private void UpdateTokenButton() =>
            _tokenButton.Content = _service.HasToken ? "GitHub token: set" : "GitHub token";

        private Brush BaseBrush()
        {
            bool dark = !(TryFindResource("EnableDarkMode") is bool b) || b;
            return dark ? new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)) : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));
        }

        private async Task Run(string busyText, Func<Task> action)
        {
            SetBusy(true);
            SetStatus(busyText);
            try { await action(); }
            catch (Exception ex) { SetStatus("Failed: " + ex.Message); }
            finally { SetBusy(false); }
        }

        private void SetBusy(bool busy)
        {
            Cursor = busy ? Cursors.Wait : null;
            foreach (Button b in _busyButtons) b.IsEnabled = !busy;
        }

        private void SetStatus(string text) => _status.Text = text;

        private Button Busy(Button b) { _busyButtons.Add(b); return b; }
        private Button Accent(string text) => new Button { Content = text, Style = (Style)Resources["TmAccentButton"] };
        private Button Plain(string text) => new Button { Content = text, Style = (Style)Resources["TmButton"] };
        private Button Link(string text) => new Button { Content = text, Style = (Style)Resources["TmLinkButton"] };
        private static void Id(DependencyObject element, string id) => AutomationProperties.SetAutomationId(element, id);

        private sealed class ExtensionRow
        {
            public ExtensionInfo Info { get; }
            public string Title => Info.Name;
            public string Initial { get; }
            public string Detail { get; }
            public string Badge { get; }
            public Visibility BadgeVisibility => string.IsNullOrEmpty(Badge) ? Visibility.Collapsed : Visibility.Visible;

            public ExtensionRow(ExtensionInfo info, string updateVersion)
            {
                Info = info;
                string shortName = info.Name.StartsWith("CairoDesktop.", StringComparison.OrdinalIgnoreCase) ? info.Name.Substring(13) : info.Name;
                Initial = shortName.Length > 0 ? shortName.Substring(0, 1).ToUpperInvariant() : "?";
                Detail = string.IsNullOrEmpty(info.Version) ? info.Source : $"{info.Source} · {info.Version}";
                switch (info.State)
                {
                    case ExtensionState.RestartToLoad: Badge = "restart to load"; break;
                    case ExtensionState.RestartToRemove: Badge = "restart to remove"; break;
                    case ExtensionState.BuiltIn: Badge = "built in"; break;
                    default: Badge = updateVersion != null ? "update: " + updateVersion : null; break;
                }
            }

            // UI Automation names list items by ToString().
            public override string ToString() => Info.Name;
        }
    }
}
