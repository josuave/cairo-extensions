using CairoDesktop.Application.Interfaces;
using System;
using System.ComponentModel.Composition;

namespace CairoDesktop.SampleExtension
{
    [Export(typeof(IDependencyRegistrant))]
    public sealed class SampleRegistrant : IDependencyRegistrant
    {
        public void Register(IDependencyRegistrar registrar) => registrar.AddSingleton<IShellExtension, SampleShellExtension>();
    }

    public sealed class SampleShellExtension : IShellExtension
    {
        private readonly ICairoApplication _app;
        private readonly HelloItem _item = new HelloItem();

        public SampleShellExtension(ICairoApplication app) => _app = app;
        public void Start() => _app.CairoMenu.Add(_item);
        public void Stop() => _app.CairoMenu.Remove(_item);

        private sealed class HelloItem : IMenuItem
        {
            public string Header => "Hello from sample extension";
            public void MenuItem_Click<TEventArgs>(object sender, TEventArgs e) where TEventArgs : EventArgs { }
        }
    }
}
