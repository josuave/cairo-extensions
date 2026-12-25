using CairoDesktop.Application.Interfaces;
using System.ComponentModel.Composition;

namespace CairoDesktop.SystemStats
{
    /// <summary>Entry point discovered by Cairo's MEF DirectoryCatalog in the Extensions folder.</summary>
    [Export(typeof(IDependencyRegistrant))]
    public sealed class SystemStatsRegistrant : IDependencyRegistrant
    {
        public void Register(IDependencyRegistrar registrar)
        {
            registrar.AddSingleton<IShellExtension, SystemStatsShellExtension>();
        }
    }
}
