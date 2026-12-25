using CairoDesktop.Application.Interfaces;
using System.ComponentModel.Composition;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>Entry point discovered by Cairo's MEF DirectoryCatalog in the Extensions folder.</summary>
    [Export(typeof(IDependencyRegistrant))]
    public sealed class ClipboardHistoryRegistrant : IDependencyRegistrant
    {
        public void Register(IDependencyRegistrar registrar)
        {
            registrar.AddSingleton<IShellExtension, ClipboardHistoryShellExtension>();
        }
    }
}
