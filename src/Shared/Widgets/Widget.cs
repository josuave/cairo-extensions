using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CairoDesktop.WidgetContract
{
    /// <summary>
    /// A desktop widget that an extension publishes and the Widgets extension shows. Compile this file into your extension
    /// (<c>&lt;Compile Include="..\Shared\Widgets\*.cs" /&gt;</c>) and call <see cref="Publish"/> from <c>Start()</c>
    /// and <see cref="Unpublish"/> from <c>Stop()</c>, both on the UI thread.
    /// </summary>
    /// <remarks>
    /// Widgets travel between extensions as plain dictionaries in one process-wide list, so no DLL has to be shared.
    /// That matters: Cairo stops loading extensions altogether when one of them is missing a reference.
    /// It also means start order doesn't matter, and publishing does nothing when the Widgets extension isn't installed.
    /// Keys are only ever added, and unknown ones are ignored, so extensions built at different times keep working together.
    /// </remarks>
    public sealed class Widget
    {
        private const string ListName = "CairoDesktop.Widgets";

        private IDictionary<string, object> _published;

        /// <summary>Never change it: the widget's position is saved under this name.</summary>
        public string Id { get; set; }

        /// <summary>What the user sees in the list of widgets.</summary>
        public string Name { get; set; }

        /// <summary>
        /// Makes the content, a WPF FrameworkElement, each time the widget is shown. The panel, theme colors, dragging, size and position
        /// are the host's job. Start timers and event handlers on Loaded and stop them on Unloaded.
        /// </summary>
        public Func<object> Create { get; set; }

        /// <summary>Optional. Adds "Settings..." to the widget's right-click menu.</summary>
        public Action OpenSettings { get; set; }

        /// <summary>Whether it shows before the user has chosen.</summary>
        public bool ShowByDefault { get; set; }

        /// <summary>Every published widget, in whatever form. The host reads it with <see cref="Read"/>.</summary>
        public static ObservableCollection<IDictionary<string, object>> Published
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData(ListName) is ObservableCollection<IDictionary<string, object>> list))
                {
                    list = new ObservableCollection<IDictionary<string, object>>();
                    AppDomain.CurrentDomain.SetData(ListName, list);
                }
                return list;
            }
        }

        public void Publish()
        {
            if (_published != null) return;
            _published = new Dictionary<string, object>
            {
                ["Id"] = Id,
                ["Name"] = Name,
                ["Create"] = Create,
                ["OpenSettings"] = OpenSettings,
                ["ShowByDefault"] = ShowByDefault,
            };
            Published.Add(_published);
        }

        public void Unpublish()
        {
            if (_published != null) Published.Remove(_published);
            _published = null;
        }

        /// <summary>The usable widgets: entries without an id, name or content are skipped, and the first of a repeated id wins.</summary>
        public static List<Widget> Read() =>
            Published.Select(From).Where(w => w != null).GroupBy(w => w.Id).Select(g => g.First()).ToList();

        private static Widget From(IDictionary<string, object> entry)
        {
            T Get<T>(string key) => entry.TryGetValue(key, out object value) && value is T typed ? typed : default;

            var w = new Widget
            {
                Id = Get<string>("Id"),
                Name = Get<string>("Name"),
                Create = Get<Func<object>>("Create"),
                OpenSettings = Get<Action>("OpenSettings"),
                ShowByDefault = Get<bool>("ShowByDefault"),
            };
            return string.IsNullOrEmpty(w.Id) || string.IsNullOrEmpty(w.Name) || w.Create == null ? null : w;
        }
    }
}
