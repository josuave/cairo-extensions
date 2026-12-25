using CairoDesktop.ManagerCommon;
using CairoDesktop.WidgetContract;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CairoDesktop.Widgets
{
    /// <summary>Turns widgets on and off. Same look as the other extensions' windows, drawn with the Cairo theme's brushes.</summary>
    internal sealed class WidgetsWindow : Window
    {
        private readonly WidgetHost _host;
        private readonly StackPanel _list = new StackPanel();
        private readonly CheckBox _lock;

        public WidgetsWindow(WidgetHost host)
        {
            _host = host;

            Title = "Cairo Widgets";
            Width = 400;
            Height = 440;
            MinWidth = 340;
            MinHeight = 300;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Resources = ManagerStyles.Create();
            FontSize = 13;
            SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            AutomationProperties.SetAutomationId(this, "WidgetsWindow");

            // ---- header ----
            var title = new TextBlock { Text = "Widgets", FontSize = 22, FontWeight = FontWeights.SemiBold };
            var subtitle = new TextBlock { Text = "Drag a widget to move it. Right-click it for more.", Opacity = 0.75, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MenuHeaderForeground");
            var headerText = new StackPanel();
            headerText.Children.Add(title);
            headerText.Children.Add(subtitle);
            var header = new Border { Padding = new Thickness(22, 16, 22, 14), BorderThickness = new Thickness(0, 0, 0, 2), Child = headerText };
            header.SetResourceReference(Border.BackgroundProperty, "MenuBarBackground");
            header.SetResourceReference(Border.BorderBrushProperty, "MenuTopBorderBrush");
            DockPanel.SetDock(header, Dock.Top);

            // ---- footer ----
            _lock = Check("Lock all widgets in place", "LockWidgets", on => _host.Change(s => s.Locked = on));
            _lock.Margin = new Thickness(0);
            var close = new Button { Content = "Done", Style = (Style)Resources["TmAccentButton"], Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            close.Click += (s, e) => Close();
            var footerRow = new DockPanel();
            DockPanel.SetDock(close, Dock.Right);
            footerRow.Children.Add(close);
            footerRow.Children.Add(_lock);
            var footer = new Border { Padding = new Thickness(22, 12, 22, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = footerRow };
            footer.SetResourceReference(Border.BorderBrushProperty, "MenuSeparator");
            DockPanel.SetDock(footer, Dock.Bottom);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(22, 16, 22, 8), Content = _list };
            var dock = new DockPanel();
            dock.Children.Add(header);
            dock.Children.Add(footer);
            dock.Children.Add(scroll);
            var surface = new Border { Child = dock };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            // Theme backgrounds can be see-through, so there is a solid color behind them.
            bool dark = !(TryFindResource("EnableDarkMode") is bool b) || b;
            Content = new Border { Background = new SolidColorBrush(dark ? Color.FromRgb(0x14, 0x14, 0x16) : Color.FromRgb(0xF4, 0xF4, 0xF6)), Child = surface };

            _host.Changed += OnChanged;
            Closed += (s, e) => _host.Changed -= OnChanged;
            Fill();
        }

        private void OnChanged(object sender, EventArgs e) => Fill();

        private void Fill()
        {
            _lock.IsChecked = _host.Settings.Locked;
            List<Widget> widgets = Widget.Read().OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            // Rebuilt only when the widgets change, so a click doesn't throw away the box that has keyboard focus.
            if (!widgets.Select(w => w.Id).SequenceEqual(_list.Children.OfType<CheckBox>().Select(c => (string)c.Tag)))
            {
                _list.Children.Clear();
                foreach (Widget widget in widgets)
                {
                    CheckBox check = Check(widget.Name, "Show" + widget.Id, on => _host.SetShown(widget.Id, on));
                    check.Tag = widget.Id;
                    _list.Children.Add(check);
                }
            }
            foreach (CheckBox check in _list.Children.OfType<CheckBox>())
                check.IsChecked = _host.IsShown(widgets.First(w => w.Id == (string)check.Tag));
        }

        private static CheckBox Check(string text, string id, Action<bool> changed)
        {
            var check = new CheckBox { Content = text, Margin = new Thickness(0, 0, 0, 12), VerticalAlignment = VerticalAlignment.Center };
            check.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
            check.Click += (s, e) => changed(check.IsChecked == true);
            AutomationProperties.SetAutomationId(check, id);
            return check;
        }
    }
}
