#if UNITY_5_3_OR_NEWER
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.TapForge;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Generated;
using HCGF.Runtime.Bootstrap;
using VContainer;

namespace Game.Bootstrap
{
    /// <summary>
    /// Complete v2 composition root (18 lines). All [HcgfSave], [HcgfFeature], and [HcgfWindow]
    /// classes are auto-discovered and wired at compile time.
    /// </summary>
    public sealed class GameScope : HcgfGameScope
    {
        protected override void InstallBootstrap(IServiceRegistrar registrar, IModuleInstallContext context)
            => HcgfGeneratedBootstrap.InstallAll(registrar, context);

        protected override HcgfBootMetadata GetBootMetadata() => new HcgfBootMetadata
        {
            RegisteredModuleIds = HcgfGeneratedBootstrap.RegisteredModuleIds,
            DeactivatedModuleIds = HcgfGeneratedBootstrap.DeactivatedModuleIds,
            ProvidedCapabilities = HcgfGeneratedBootstrap.ProvidedCapabilities
        };

        protected override UniTask OnFirstInteractiveAsync(IObjectResolver resolver, CancellationToken ct)
            => resolver.Resolve<IUI>().OpenAsync<TapForgePresenter>(ct);
    }
}
#endif
