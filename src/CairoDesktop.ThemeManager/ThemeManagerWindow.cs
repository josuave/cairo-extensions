using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace CairoDesktop.ThemeManager
{
    /// <summary>Code-only WPF window (no XAML) so the extension is a single DLL.</summary>
    internal sealed class ThemeManagerWindow : Window
    {
        private readonly ThemeRepoService _service;
        private readonly IThemeService _themeService;
        private readonly Settings _settings;
        private readonly ICairoApplication _app;

        private readonly TextBox _url = new TextBox { MinWidth = 380, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly ListBox _repos = new ListBox { DisplayMemberPath = nameof(RepoRow.Label) };
        private readonly ListBox _themes = new ListBox { DisplayMemberPath = nameof(ThemeRow.Label) };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        private readonly TextBlock _themesHeader = Header("Themes");
        private readonly Button _tokenButton;
        private readonly List<Button> _busyButtons = new List<Button>();

        public ThemeManagerWindow(ThemeRepoService service, IThemeService themeService, Settings settings, ICairoApplication app)
        {
            _service = service;
            _themeService = themeService;
            _settings = settings;
            _app = app;

            Title = "Cairo Theme Manager";
            Width = 760;
            Height = 520;
            MinWidth = 600;
            MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var root = new Grid { Margin = new Thickness(12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Row 0: install bar
            var install = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var installButton = Busy(new Button { Content = "Install", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(6, 0, 0, 0), IsDefault = true });
            installButton.Click += async (s, e) => await Install();
            DockPanel.SetDock(installButton, Dock.Right);
            install.Children.Add(installButton);
            install.Children.Add(new TextBlock { Text = "GitHub repo:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            DockPanel.SetDock(install.Children[1], Dock.Left);
            _url.ToolTip = "owner/repo, https://github.com/owner/repo, or .../tree/branch/sub/folder";
            install.Children.Add(_url);
            Grid.SetRow(install, 0);
            root.Children.Add(install);

            // Row 1: repos | themes
            var lists = new Grid();
            lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var repoUpdate = Busy(SmallButton("Update"));
            var repoUpdateAll = Busy(SmallButton("Update all"));
            var repoRemove = Busy(SmallButton("Remove"));
            repoUpdate.Click += async (s, e) => await UpdateSelected();
            repoUpdateAll.Click += async (s, e) => await UpdateAll();
            repoRemove.Click += (s, e) => RemoveSelected();
            lists.Children.Add(Column(0, Header("Installed repos"), _repos, repoUpdate, repoUpdateAll, repoRemove));

            var apply = Busy(SmallButton("Apply"));
            apply.Click += (s, e) => ApplySelected();
            _themes.MouseDoubleClick += (s, e) => ApplySelected();
            lists.Children.Add(Column(2, _themesHeader, _themes, apply));

            _repos.SelectionChanged += (s, e) => RefreshThemes();
            Grid.SetRow(lists, 1);
            root.Children.Add(lists);

            // Row 2: footer buttons
            var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            _tokenButton = SmallButton("");
            _tokenButton.Click += (s, e) => EditToken();
            var openFolder = SmallButton("Open themes folder");
            openFolder.Click += (s, e) => OpenFolder();
            var restart = SmallButton("Restart Cairo");
            restart.Click += (s, e) => _app.RestartCairo();
            footer.Children.Add(_tokenButton);
            footer.Children.Add(openFolder);
            footer.Children.Add(restart);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Grid.SetRow(_status, 3);
            root.Children.Add(_status);

            // Stable AutomationIds for UI tests (tests/ThemeManager.E2E).
            Id(this, "ThemeManagerWindow");
            Id(_url, "RepoUrl");
            Id(installButton, "InstallButton");
            Id(_repos, "RepoList");
            Id(_themes, "ThemeList");
            Id(repoUpdate, "UpdateButton");
            Id(repoUpdateAll, "UpdateAllButton");
            Id(repoRemove, "RemoveButton");
            Id(apply, "ApplyButton");
            Id(_tokenButton, "TokenButton");
            Id(openFolder, "OpenFolderButton");
            Id(restart, "RestartButton");
            Id(_status, "StatusText");

            Content = root;
            UpdateTokenButton();
            RefreshRepos();
            SetStatus("Themes install to " + _service.Paths.ThemesFolder);
        }

        // ---------- actions ----------

        private async Task Install()
        {
            string url = _url.Text.Trim();
            if (url.Length == 0) { SetStatus("Enter a GitHub repo first."); return; }

            var confirm = MessageBox.Show(this,
                "Cairo themes are XAML, which can run code when Cairo loads them.\n" +
                "The installer screens for obvious risks, but only install repos you trust.\n\nInstall " + url + "?",
                "Install theme repo?", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.OK) return;

            await Run("Installing " + url + "...", async () =>
            {
                InstallResult result = await _service.InstallAsync(url);
                _url.Clear();
                RefreshRepos(result.Repo.Key);
                SetStatus(result.Summary() + "\nPick a theme and click Apply.");
            });
        }

        private async Task UpdateSelected()
        {
            if (!(_repos.SelectedItem is RepoRow row)) { SetStatus("Select a repo to update."); return; }
            await Run("Checking " + row.Repo.Owner + "/" + row.Repo.Name + "...", async () =>
            {
                InstallResult result = await _service.UpdateAsync(row.Repo);
                RefreshRepos(row.Repo.Key);
                SetStatus(result.Summary() + ReapplyIfCurrentChanged(result));
            });
        }

        private async Task UpdateAll()
        {
            await Run("Checking all repos...", async () =>
            {
                List<InstallResult> results = await _service.UpdateAllAsync();
                RefreshRepos();
                SetStatus(results.Count == 0
                    ? "No repos installed."
                    : string.Join("\n", results.Select(r => r.Summary())) + string.Concat(results.Select(ReapplyIfCurrentChanged)));
            });
        }

        private void RemoveSelected()
        {
            if (!(_repos.SelectedItem is RepoRow row)) { SetStatus("Select a repo to remove."); return; }
            var confirm = MessageBox.Show(this,
                $"Remove {row.Repo.Owner}/{row.Repo.Name} and its {row.Repo.Files.Count} theme files?",
                "Remove theme repo?", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK) return;

            try
            {
                List<string> removed = _service.Remove(row.Repo);
                string note = "";
                if (removed.Contains(_settings.Theme, StringComparer.OrdinalIgnoreCase))
                {
                    _settings.Theme = "Default";
                    note = " Current theme was removed, switched to Default.";
                }
                RefreshRepos();
                SetStatus($"Removed {row.Repo.Owner}/{row.Repo.Name} ({removed.Count} themes).{note}");
            }
            catch (Exception ex)
            {
                SetStatus("Remove failed: " + ex.Message);
            }
        }

        private void ApplySelected()
        {
            if (!(_themes.SelectedItem is ThemeRow row)) { SetStatus("Select a theme to apply."); return; }
            try
            {
                // Cairo's theme service listens for this setting and reloads the theme.
                _settings.Theme = row.Name;
                RefreshThemes();
                SetStatus($"Applied {row.Name}. Some parts of Cairo only pick up a new theme after Restart Cairo.");
            }
            catch (Exception ex)
            {
                SetStatus("Apply failed: " + ex.Message);
            }
        }

        private string ReapplyIfCurrentChanged(InstallResult result)
        {
            if (!result.Changed) return "";
            string current = _settings.Theme;
            if (result.Removed.Contains(current, StringComparer.OrdinalIgnoreCase))
            {
                _settings.Theme = "Default";
                return $"\n{current} was removed upstream, switched to Default.";
            }
            if (result.Repo.ThemeNames.Contains(current, StringComparer.OrdinalIgnoreCase))
            {
                _themeService.SetThemeFromSettings();
                return $"\nReloaded {current}.";
            }
            return "";
        }

        private void EditToken()
        {
            var box = new PasswordBox { Margin = new Thickness(0, 6, 0, 10), MinWidth = 360 };
            var save = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(14, 3, 14, 3) };
            var clear = new Button { Content = "Clear token", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(save);
            buttons.Children.Add(clear);

            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(new TextBlock
            {
                Text = "Needed for private repos, and avoids GitHub's rate limit.\n" +
                       "Use a fine-grained token with read-only Contents access to your theme repos.\n" +
                       "Stored encrypted for your Windows account (DPAPI).",
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(box);
            panel.Children.Add(buttons);

            var dlg = new Window
            {
                Title = "GitHub token",
                Owner = this,
                Content = panel,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            save.Click += (s, e) => { _service.SetToken(box.Password); dlg.DialogResult = true; };
            clear.Click += (s, e) => { _service.SetToken(null); dlg.DialogResult = true; };
            box.Focus();

            if (dlg.ShowDialog() == true)
            {
                UpdateTokenButton();
                SetStatus(_service.HasToken ? "GitHub token saved." : "GitHub token cleared.");
            }
        }

        private void OpenFolder()
        {
            Directory.CreateDirectory(_service.Paths.ThemesFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _service.Paths.ThemesFolder + "\"") { UseShellExecute = true });
        }

        // ---------- view ----------

        private void RefreshRepos(string selectKey = null)
        {
            string keep = selectKey ?? (_repos.SelectedItem as RepoRow)?.Repo.Key;
            List<RepoRow> rows;
            try
            {
                rows = _service.GetRepos().Select(r => new RepoRow(r)).ToList();
            }
            catch (Exception ex)
            {
                rows = new List<RepoRow>();
                SetStatus("Could not read manifest: " + ex.Message);
            }
            _repos.ItemsSource = rows;
            _repos.SelectedItem = rows.FirstOrDefault(r => r.Repo.Key == keep) ?? rows.FirstOrDefault();
            RefreshThemes();
        }

        private void RefreshThemes()
        {
            string current = _settings.Theme;
            IEnumerable<string> names;
            if (_repos.SelectedItem is RepoRow row)
            {
                _themesHeader.Text = $"Themes in {row.Repo.Owner}/{row.Repo.Name}";
                names = row.Repo.ThemeNames;
            }
            else
            {
                _themesHeader.Text = "All themes";
                names = _themeService.GetThemes();
            }

            string keep = (_themes.SelectedItem as ThemeRow)?.Name;
            var rows = names.Select(n => new ThemeRow(n, string.Equals(n, current, StringComparison.OrdinalIgnoreCase))).ToList();
            _themes.ItemsSource = rows;
            _themes.SelectedItem = rows.FirstOrDefault(r => r.Name == keep) ?? rows.FirstOrDefault(r => r.IsCurrent);
        }

        private void UpdateTokenButton() =>
            _tokenButton.Content = _service.HasToken ? "GitHub token: set" : "GitHub token...";

        private async Task Run(string busyText, Func<Task> action)
        {
            SetBusy(true);
            SetStatus(busyText);
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                SetStatus("Failed: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            Cursor = busy ? Cursors.Wait : null;
            foreach (Button b in _busyButtons) b.IsEnabled = !busy;
        }

        private void SetStatus(string text) => _status.Text = text;

        private Button Busy(Button b)
        {
            _busyButtons.Add(b);
            return b;
        }

        private static void Id(DependencyObject element, string id) => AutomationProperties.SetAutomationId(element, id);

        private static TextBlock Header(string text) =>
            new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };

        private static Button SmallButton(string text) =>
            new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0) };

        private static DockPanel Column(int col, TextBlock header, ListBox list, params Button[] buttons)
        {
            var dock = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            dock.Children.Add(header);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            foreach (Button b in buttons) bar.Children.Add(b);
            DockPanel.SetDock(bar, Dock.Bottom);
            dock.Children.Add(bar);
            dock.Children.Add(list);
            Grid.SetColumn(dock, col);
            return dock;
        }

        private sealed class RepoRow
        {
            public InstalledRepo Repo { get; }
            public string Label { get; }

            public RepoRow(InstalledRepo r)
            {
                Repo = r;
                string path = string.IsNullOrEmpty(r.SubPath) ? "" : "/" + r.SubPath;
                Label = $"{r.Owner}/{r.Name}{path}   {r.Branch}@{r.ShortCommit}   ({r.Files.Count})";
            }

            // UI Automation names list items by ToString().
            public override string ToString() => $"{Repo.Owner}/{Repo.Name}";
        }

        private sealed class ThemeRow
        {
            public string Name { get; }
            public bool IsCurrent { get; }
            public string Label => IsCurrent ? Name + "   (current)" : Name;

            public ThemeRow(string name, bool current)
            {
                Name = name;
                IsCurrent = current;
            }

            public override string ToString() => Name;
        }
    }
}
