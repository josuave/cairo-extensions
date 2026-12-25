using CairoDesktop.Application.Interfaces;
using System.ComponentModel.Composition;

namespace CairoDesktop.NowPlaying
{
    /// <summary>Entry point discovered by Cairo's MEF DirectoryCatalog in the Extensions folder.</summary>
    [Export(typeof(IDependencyRegistrant))]
    public sealed class NowPlayingRegistrant : IDependencyRegistrant
    {
        public void Register(IDependencyRegistrar registrar)
        {
            registrar.AddSingleton<IShellExtension, NowPlayingShellExtension>();
        }
    }
}
