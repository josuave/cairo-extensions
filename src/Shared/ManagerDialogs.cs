using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CairoDesktop.ManagerCommon
{
    /// <summary>Small themed dialogs shared by the managers.</summary>
    internal static class ManagerDialogs
    {
        /// <summary>Asks for a GitHub token. Returns true if saved or cleared.</summary>
        public static bool EditToken(Window owner, Brush baseBrush, Action<string> save)
        {
            var box = new PasswordBox { Margin = new Thickness(0, 10, 0, 14), MinWidth = 380, Padding = new Thickness(6, 5, 6, 5) };
            AutomationProperties.SetAutomationId(box, "TokenBox");
            var saveButton = Button(owner, "Save", "TmAccentButton", "TokenSave");
            saveButton.IsDefault = true;
            var clear = Button(owner, "Clear token", "TmButton", "TokenClear");

            var panel = Panel("GitHub token",
                "Needed for private repos, and avoids GitHub's rate limit.\n" +
                "Use a fine-grained token with read-only Contents access to your repos.\n" +
                "Stored encrypted for your Windows account (DPAPI), shared by the Theme and Extension managers.");
            panel.Children.Add(box);
            panel.Children.Add(Buttons(clear, saveButton));

            Window dlg = Dialog(owner, baseBrush, "GitHub token", panel);
            saveButton.Click += (s, e) => { save(box.Password); dlg.DialogResult = true; };
            clear.Click += (s, e) => { save(null); dlg.DialogResult = true; };
            dlg.Loaded += (s, e) => box.Focus();
            return dlg.ShowDialog() == true;
        }

        /// <summary>Checkbox picker. Returns the chosen items, or null if cancelled.</summary>
        public static List<T> Pick<T>(Window owner, Brush baseBrush, string title, string message, IEnumerable<T> items, Func<T, string> label)
        {
            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 14) };
            AutomationProperties.SetAutomationId(list, "PickerList");
            var boxes = new List<(CheckBox box, T item)>();
            foreach (T item in items)
            {
                var cb = new CheckBox { Content = label(item), IsChecked = true, Margin = new Thickness(0, 3, 0, 3) };
                cb.SetResourceReference(Control.ForegroundProperty, "MenuItemForeground");
                list.Children.Add(cb);
                boxes.Add((cb, item));
            }

            var ok = Button(owner, "Install", "TmAccentButton", "PickerOk");
            ok.IsDefault = true;
            var cancel = Button(owner, "Cancel", "TmButton", "PickerCancel");
            cancel.IsCancel = true;

            var panel = Panel(title, message);
            panel.Children.Add(list);
            panel.Children.Add(Buttons(cancel, ok));

            Window dlg = Dialog(owner, baseBrush, title, panel);
            ok.Click += (s, e) => dlg.DialogResult = true;
            return dlg.ShowDialog() == true ? boxes.Where(b => b.box.IsChecked == true).Select(b => b.item).ToList() : null;
        }

        private static StackPanel Panel(string title, string message)
        {
            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Opacity = 0.8, MaxWidth = 460 });
            return panel;
        }

        private static StackPanel Buttons(params Button[] buttons)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (Button b in buttons) row.Children.Add(b);
            return row;
        }

        private static Button Button(Window owner, string text, string style, string id)
        {
            var b = new Button { Content = text, Style = (Style)owner.Resources[style] };
            AutomationProperties.SetAutomationId(b, id);
            return b;
        }

        private static Window Dialog(Window owner, Brush baseBrush, string title, UIElement content)
        {
            ResourceDictionary r = ManagerStyles.Create();
            foreach (ResourceDictionary md in owner.Resources.MergedDictionaries) r.MergedDictionaries.Add(md);
            var dlg = new Window
            {
                Title = title,
                Owner = owner,
                Resources = r,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = baseBrush,
            };
            dlg.SetResourceReference(TextElement.ForegroundProperty, "MenuItemForeground");
            var surface = new Border { Child = content };
            surface.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundGradient");
            dlg.Content = surface;
            return dlg;
        }
    }
}
