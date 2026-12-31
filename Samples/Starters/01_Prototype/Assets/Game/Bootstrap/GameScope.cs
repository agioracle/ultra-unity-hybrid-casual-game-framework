#if UNITY_5_3_OR_NEWER
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.TapForge;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Generated;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Bootstrap;
using HCGF.UI;
using VContainer;

namespace Game.Bootstrap
{
    /// <summary>
    /// Roslyn wires the save, use case and window factory. The scene supplies only this scope.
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

        protected override void OnPrepareUnityHost(IObjectResolver resolver)
            => PrototypeUI.Install(transform, resolver.Resolve<UIService>(), resolver.Resolve<LocalAssetService>());

        protected override UniTask OnFirstInteractiveAsync(IObjectResolver resolver, CancellationToken ct)
            => resolver.Resolve<IUI>().OpenAsync<TapForgePresenter>(ct);
    }
}
#endif
