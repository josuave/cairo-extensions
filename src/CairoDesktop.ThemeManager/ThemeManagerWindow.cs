using CairoDesktop.Application.Interfaces;
using CairoDesktop.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel;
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
using System.Windows.Threading;

namespace CairoDesktop.ThemeManager
{
    /// <summary>
    /// Code-built WPF window (styles in <see cref="ManagerStyles"/>), so the extension is a single DLL.
    /// It is drawn with the current Cairo theme's brushes; selecting a theme previews it on this window only.
    /// </summary>
    internal sealed class ThemeManagerWindow : Window
    {
        private readonly ThemeRepoService _service;
        private readonly IThemeService _themeService;
        private readonly Settings _settings;
        private readonly ICairoApplication _app;
        private readonly ThemeLibrary _library;

        private readonly Border _base = new Border();
        private readonly TextBox _url = new TextBox();
        private readonly TextBlock _urlHint = new TextBlock { Text = "owner/repo  or  https://github.com/owner/repo/tree/branch/folder", IsHitTestVisible = false };
        private readonly ListBox _repos = new ListBox();
        private readonly ListBox _themes = new ListBox();
        private readonly TextBlock _themesLabel = new TextBlock();
        private readonly TextBlock _subtitle = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _tokenButton;
        private readonly Button _applyButton;
        private readonly List<Button> _busyButtons = new List<Button>();
        private string _previewing;

        public ThemeManagerWindow(ThemeRepoService service, IThemeService themeService, Settings settings, ICairoApplication app)
        {
            _service = service;
            _themeService = themeService;
            _settings = settings;
            _app = app;
            _library = new ThemeLibrary(service.Paths);

            Title = "Cairo Theme Manager";
            Width = 860;
            Height = 600;
            MinWidth = 640;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");

            // ---- header ----
            var title = new TextBlock { Text = "Themes", FontSize = 22, FontWeight = FontWeights.SemiBold };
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
            _url.Style = (Style)Resources["TmTextBox"];
            _urlHint.Margin = new Thickness(11, 0, 0, 0);
            _urlHint.VerticalAlignment = VerticalAlignment.Center;
            _urlHint.Opacity = 0.5;
            _urlHint.SetResourceReference(TextBlock.ForegroundProperty, "SearchResultText");
            _url.TextChanged += (s, e) => _urlHint.Visibility = _url.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var urlHost = new Grid();
            urlHost.Children.Add(_url);
            urlHost.Children.Add(_urlHint);
            var installButton = Busy(Accent("Install"));
            installButton.IsDefault = true;
            installButton.Margin = new Thickness(8, 0, 0, 0);
            installButton.Click += async (s, e) => await Install();
            var install = new DockPanel { Margin = new Thickness(22, 16, 22, 10) };
            DockPanel.SetDock(installButton, Dock.Right);
            install.Children.Add(installButton);
            install.Children.Add(urlHost);
            DockPanel.SetDock(install, Dock.Top);

            // ---- footer ----
            _tokenButton = Link("");
            _tokenButton.Click += (s, e) => EditToken();
            var openFolder = Link("Open folder");
            openFolder.Click += (s, e) => OpenFolder();
            var restart = Link("Restart Cairo");
            restart.Click += (s, e) => _app.RestartCairo();
            _applyButton = Busy(Accent("Apply theme"));
            _applyButton.Margin = new Thickness(8, 0, 0, 0);
            _applyButton.Click += (s, e) => ApplySelected();
            var footerButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            footerButtons.Children.Add(_tokenButton);
            footerButtons.Children.Add(openFolder);
            footerButtons.Children.Add(restart);
            footerButtons.Children.Add(_applyButton);
            var footerGrid = new DockPanel();
            DockPanel.SetDock(footerButtons, Dock.Right);
            footerGrid.Children.Add(footerButtons);
            _status.Opacity = 0.8;
            _status.Margin = new Thickness(0, 0, 12, 0);
            footerGrid.Children.Add(_status);
            var footer = new Border { Padding = new Thickness(22, 12, 22, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = footerGrid };
            footer.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            DockPanel.SetDock(footer, Dock.Bottom);

            // ---- body: sources | themes ----
            _repos.Style = (Style)Resources["TmList"];
            _repos.ItemTemplate = (DataTemplate)Resources["RepoTemplate"];
            _themes.Style = (Style)Resources["TmList"];
            _themes.ItemTemplate = (DataTemplate)Resources["ThemeTemplate"];
            VirtualizingPanel.SetIsVirtualizing(_themes, true);

            var showAll = Link("All themes");
            showAll.Padding = new Thickness(6, 1, 6, 1);
            showAll.FontSize = 11;
            showAll.Click += (s, e) => _repos.SelectedItem = null;
            var sourcesHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
            DockPanel.SetDock(showAll, Dock.Right);
            sourcesHeader.Children.Add(showAll);
            sourcesHeader.Children.Add(Label("SOURCES"));

            var repoUpdate = Busy(Plain("Update"));
            var repoUpdateAll = Busy(Plain("Update all"));
            var repoRemove = Busy(Plain("Remove"));
            repoUpdate.Click += async (s, e) => await UpdateSelected();
            repoUpdateAll.Click += async (s, e) => await UpdateAll();
            repoRemove.Click += (s, e) => RemoveSelected();
            var repoButtons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            repoButtons.Children.Add(repoUpdate);
            repoButtons.Children.Add(repoUpdateAll);
            repoButtons.Children.Add(repoRemove);

            var left = new DockPanel();
            DockPanel.SetDock(sourcesHeader, Dock.Top);
            DockPanel.SetDock(repoButtons, Dock.Bottom);
            left.Children.Add(sourcesHeader);
            left.Children.Add(repoButtons);
            left.Children.Add(_repos);

            _themesLabel.Style = (Style)Resources["TmSectionLabel"];
            var right = new DockPanel();
            DockPanel.SetDock(_themesLabel, Dock.Top);
            right.Children.Add(_themesLabel);
            right.Children.Add(_themes);

            var divider = new Border { Width = 1, Margin = new Thickness(16, 0, 16, 0) };
            divider.SetResourceReference(Border.BackgroundProperty, "MenuSeparator");

            var body = new Grid { Margin = new Thickness(22, 6, 22, 12) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 200 });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            Grid.SetColumn(divider, 1);
            Grid.SetColumn(right, 2);
            body.Children.Add(left);
            body.Children.Add(divider);
            body.Children.Add(right);

            var dock = new DockPanel();
            dock.Children.Add(header);
            dock.Children.Add(footer);
            dock.Children.Add(install);
            dock.Children.Add(body);

            // Cairo's menu brushes are translucent; draw them over an opaque base like Cairo's menus over the desktop.
            var surface = new Border { Child = dock };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            _base.Child = surface;
            Content = _base;

            _repos.SelectionChanged += (s, e) => RefreshThemes();
            _themes.SelectionChanged += (s, e) => PreviewSelected();
            _themes.MouseDoubleClick += (s, e) => ApplySelected();

            // Stable AutomationIds for UI tests (tests/ThemeManager.E2E).
            Id(this, "ThemeManagerWindow");
            Id(header, "Header");
            Id(_url, "RepoUrl");
            Id(installButton, "InstallButton");
            Id(_repos, "RepoList");
            Id(_themes, "ThemeList");
            Id(repoUpdate, "UpdateButton");
            Id(repoUpdateAll, "UpdateAllButton");
            Id(repoRemove, "RemoveButton");
            Id(showAll, "AllThemesButton");
            Id(_applyButton, "ApplyButton");
            Id(_tokenButton, "TokenButton");
            Id(openFolder, "OpenFolderButton");
            Id(restart, "RestartButton");
            Id(_status, "StatusText");
            Id(_subtitle, "PreviewText");

            UpdateTokenButton();
            RefreshRepos();
            SetPreview(null);
            SetStatus("Themes install to " + _service.Paths.ThemesFolder);
        }

        // ---------- preview ----------

        private void PreviewSelected()
        {
            string name = (_themes.SelectedItem as ThemeRow)?.Name;
            bool isCurrent = name == null || string.Equals(name, _settings.Theme, StringComparison.OrdinalIgnoreCase);
            SetPreview(isCurrent ? null : name);
        }

        /// <summary>Restyles this window with a theme (null = the theme Cairo is using now).</summary>
        private void SetPreview(string theme)
        {
            ResourceDictionary dict = theme == null ? null : _library.Get(theme);
            Resources.MergedDictionaries.Clear();
            if (dict != null) Resources.MergedDictionaries.Add(dict);
            _previewing = dict != null ? theme : null;

            bool dark = dict != null ? ThemeLibrary.IsDark(dict) : !(TryFindResource("EnableDarkMode") is bool b) || b;
            _base.Background = ThemeLibrary.BaseFor(dark);

            if (_previewing != null)
                _subtitle.Text = $"Previewing {_previewing}. Click Apply theme to use it.";
            else if (theme != null)
                _subtitle.Text = $"No preview for {theme}.";
            else
                _subtitle.Text = $"Current theme: {_settings.Theme}. Click a theme to preview it here.";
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
                _library.Invalidate();
                _url.Clear();
                RefreshRepos(result.Repo.Key);
                SetStatus(result.Summary() + "\nClick a theme to preview it.");
            });
        }

        private async Task UpdateSelected()
        {
            if (!(_repos.SelectedItem is RepoRow row)) { SetStatus("Select a source to update."); return; }
            await Run("Checking " + row.Title + "...", async () =>
            {
                InstallResult result = await _service.UpdateAsync(row.Repo);
                if (result.Changed) _library.Invalidate();
                RefreshRepos(row.Repo.Key);
                SetStatus(result.Summary() + ReapplyIfCurrentChanged(result));
            });
        }

        private async Task UpdateAll()
        {
            await Run("Checking all sources...", async () =>
            {
                List<InstallResult> results = await _service.UpdateAllAsync();
                if (results.Any(r => r.Changed)) _library.Invalidate();
                RefreshRepos();
                SetStatus(results.Count == 0
                    ? "No sources installed."
                    : string.Join("\n", results.Select(r => r.Summary())) + string.Concat(results.Select(ReapplyIfCurrentChanged)));
            });
        }

        private void RemoveSelected()
        {
            if (!(_repos.SelectedItem is RepoRow row)) { SetStatus("Select a source to remove."); return; }
            var confirm = MessageBox.Show(this,
                $"Remove {row.Title} and its {row.Repo.Files.Count} theme files?",
                "Remove theme repo?", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK) return;

            try
            {
                SetPreview(null); // don't hold a preview of files we're deleting
                List<string> removed = _service.Remove(row.Repo);
                _library.Invalidate();
                string note = "";
                if (removed.Contains(_settings.Theme, StringComparer.OrdinalIgnoreCase))
                {
                    _settings.Theme = ThemeLibrary.DefaultTheme;
                    note = " Current theme was removed, switched to Default.";
                }
                RefreshRepos();
                SetStatus($"Removed {row.Title} ({removed.Count} themes).{note}");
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
                SetPreview(null);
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
                _settings.Theme = ThemeLibrary.DefaultTheme;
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
            var box = new PasswordBox { Margin = new Thickness(0, 10, 0, 14), MinWidth = 380, Padding = new Thickness(6, 5, 6, 5) };
            var save = Accent("Save");
            save.IsDefault = true;
            var clear = Plain("Clear token");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(clear);
            buttons.Children.Add(save);

            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock { Text = "GitHub token", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            panel.Children.Add(new TextBlock
            {
                Text = "Needed for private repos, and avoids GitHub's rate limit.\n" +
                       "Use a fine-grained token with read-only Contents access to your theme repos.\n" +
                       "Stored encrypted for your Windows account (DPAPI).",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.8
            });
            panel.Children.Add(box);
            panel.Children.Add(buttons);

            var dlg = new Window
            {
                Title = "GitHub token",
                Owner = this,
                Resources = DialogResources(),
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = _base.Background,
            };
            dlg.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            var surface = new Border { Child = panel };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            dlg.Content = surface;
            save.Click += (s, e) => { _service.SetToken(box.Password); dlg.DialogResult = true; };
            clear.Click += (s, e) => { _service.SetToken(null); dlg.DialogResult = true; };
            dlg.Loaded += (s, e) => box.Focus();

            if (dlg.ShowDialog() == true)
            {
                UpdateTokenButton();
                SetStatus(_service.HasToken ? "GitHub token saved." : "GitHub token cleared.");
            }
        }

        /// <summary>Same styles and current preview for a child dialog (each window owns its own dictionary).</summary>
        private ResourceDictionary DialogResources()
        {
            ResourceDictionary r = ManagerStyles.Create();
            foreach (ResourceDictionary md in Resources.MergedDictionaries) r.MergedDictionaries.Add(md);
            return r;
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
            List<InstalledRepo> repos;
            try { repos = _service.GetRepos().ToList(); } catch { repos = new List<InstalledRepo>(); }

            IEnumerable<string> names;
            if (_repos.SelectedItem is RepoRow row)
            {
                _themesLabel.Text = $"THEMES IN {row.Title.ToUpperInvariant()}";
                names = row.Repo.ThemeNames;
            }
            else
            {
                _themesLabel.Text = "ALL THEMES";
                names = _themeService.GetThemes();
            }

            string keep = (_themes.SelectedItem as ThemeRow)?.Name;
            var rows = names.Select(n => new ThemeRow(n,
                string.Equals(n, current, StringComparison.OrdinalIgnoreCase),
                SourceOf(n, repos))).ToList();

            _themes.ItemsSource = rows;
            _themes.SelectedItem = rows.FirstOrDefault(r => r.Name == keep) ?? rows.FirstOrDefault(r => r.IsCurrent);
            LoadSwatches(rows);
        }

        private string SourceOf(string theme, List<InstalledRepo> repos)
        {
            InstalledRepo owner = repos.FirstOrDefault(r => r.ThemeNames.Contains(theme, StringComparer.OrdinalIgnoreCase));
            if (owner != null) return $"{owner.Owner}/{owner.Name}";
            return _library.IsBuiltIn(theme) ? "Built in" : "Added by hand";
        }

        /// <summary>Fills swatches one theme at a time at background priority so the window stays responsive.</summary>
        private void LoadSwatches(List<ThemeRow> rows)
        {
            var queue = new Queue<ThemeRow>(rows);
            void Next()
            {
                if (queue.Count == 0 || !ReferenceEquals(_themes.ItemsSource, rows)) return;
                queue.Dequeue().LoadSwatches(_library.Get);
                Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)Next);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)Next);
        }

        private void UpdateTokenButton() =>
            _tokenButton.Content = _service.HasToken ? "GitHub token: set" : "GitHub token";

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

        private Button Accent(string text) => new Button { Content = text, Style = (Style)Resources["TmAccentButton"] };
        private Button Plain(string text) => new Button { Content = text, Style = (Style)Resources["TmButton"] };
        private Button Link(string text) => new Button { Content = text, Style = (Style)Resources["TmLinkButton"] };
        private TextBlock Label(string text) => new TextBlock { Text = text, Style = (Style)Resources["TmSectionLabel"] };

        private static void Id(DependencyObject element, string id) => AutomationProperties.SetAutomationId(element, id);

        private sealed class RepoRow
        {
            public InstalledRepo Repo { get; }
            public string Title { get; }
            public string Detail { get; }

            public RepoRow(InstalledRepo r)
            {
                Repo = r;
                Title = $"{r.Owner}/{r.Name}";
                string path = string.IsNullOrEmpty(r.SubPath) ? "" : $"/{r.SubPath} · ";
                Detail = $"{path}{r.Branch} @ {r.ShortCommit} · {r.Files.Count} themes";
            }

            // UI Automation names list items by ToString().
            public override string ToString() => Title;
        }

        private sealed class ThemeRow : INotifyPropertyChanged
        {
            public string Name { get; }
            public bool IsCurrent { get; }
            public string Source { get; }
            public Visibility CurrentVisibility => IsCurrent ? Visibility.Visible : Visibility.Collapsed;

            public Brush SwatchBase { get; private set; } = Brushes.Transparent;
            public Brush SwatchBar { get; private set; }
            public Brush SwatchBody { get; private set; }
            public Brush SwatchAccent { get; private set; }
            public Brush SwatchSelect { get; private set; }
            public Brush SwatchText { get; private set; }

            public event PropertyChangedEventHandler PropertyChanged;

            public ThemeRow(string name, bool current, string source)
            {
                Name = name;
                IsCurrent = current;
                Source = source;
            }

            public void LoadSwatches(Func<string, ResourceDictionary> load)
            {
                ResourceDictionary d;
                try { d = load(Name); } catch { d = null; }
                if (d == null) return;

                SwatchBase = ThemeLibrary.BaseFor(ThemeLibrary.IsDark(d));
                SwatchBar = ThemeLibrary.Brush(d, "MenuBarBackground");
                SwatchBody = ThemeLibrary.Brush(d, "MenuBackgroundGradient");
                SwatchAccent = ThemeLibrary.Brush(d, "MenuTopBorderBrush");
                SwatchSelect = ThemeLibrary.Brush(d, "MenuItemHoverGradient");
                SwatchText = ThemeLibrary.Brush(d, "MenuItemForeground");
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            }

            public override string ToString() => Name;
        }
    }
}
