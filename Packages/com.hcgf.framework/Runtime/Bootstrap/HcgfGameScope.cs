#if UNITY_5_3_OR_NEWER
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Runtime.DI;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Settings;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace HCGF.Runtime.Bootstrap
{
    /// <summary>
    /// Standard v2 VContainer composition root eliminating repetitive LifetimeScope and BootEntry boilerplate.
    /// Games subclass HcgfGameScope (~15 lines), wire HcgfGeneratedBootstrap.InstallAll, and override OnFirstInteractiveAsync.
    /// </summary>
    public abstract class HcgfGameScope : LifetimeScope
    {
        [SerializeField] private HcgfRuntimeProfileAsset _runtimeProfile;
        [SerializeField] private string _gameId = "com.studio.game";
        [SerializeField] private string _defaultPlayerId = "local_player";

        protected virtual string GameId => string.IsNullOrWhiteSpace(_gameId) ? "com.studio.game" : _gameId;
        protected virtual string DefaultPlayerId => string.IsNullOrWhiteSpace(_defaultPlayerId) ? "local_player" : _defaultPlayerId;

        protected abstract void InstallBootstrap(IServiceRegistrar registrar, IModuleInstallContext context);

        protected virtual HcgfBootMetadata GetBootMetadata() => new HcgfBootMetadata();

        /// <summary>Optional hook for game-specific registrations not already covered by [HcgfFeature]/[HcgfSave]/[HcgfWindow].</summary>
        protected virtual void ConfigureGame(IServiceRegistrar registrar, IModuleInstallContext context) { }

        /// <summary>Optional hook invoked right before the start window opens (e.g. binding UIRoot or scene views).</summary>
        protected virtual void OnPrepareUnityHost(IObjectResolver resolver) { }

        /// <summary>Called at Stage 0 First Interactive to open the game's initial window or start gameplay.</summary>
        protected virtual UniTask OnFirstInteractiveAsync(IObjectResolver resolver, CancellationToken ct)
            => UniTask.CompletedTask;

        protected sealed override void Configure(IContainerBuilder builder)
        {
            var registrar = new VContainerRegistrar(builder);
            var registry = _runtimeProfile != null
                ? _runtimeProfile.BuildRegistry()
                : new RuntimeSettingsRegistry();
            var ctx = RuntimeModuleInstallContext.ForCurrentPlayer(registry);

            var appSettings = ctx.GetSettingsOrDefault<AppRuntimeSettings>();
            registrar.RegisterInstance(appSettings);

            InstallBootstrap(registrar, ctx);
            ConfigureGame(registrar, ctx);

            builder.RegisterInstance<HcgfGameScope>(this);
            builder.Register(r =>
            {
                r.TryResolve<CapabilityReadinessService>(out var readiness);
                r.TryResolve<IPrivacy>(out var consent);
                r.TryResolve<IPlatform>(out var platform);
                r.TryResolve<IConfigService>(out var config);
                return new HcgfBootCoordinator(
                    r.Resolve<IPlayerSession>(),
                    r.Resolve<ISaveService>(),
                    r.Resolve<StagedBootPipeline>(),
                    readiness,
                    consent,
                    platform,
                    config);
            }, Lifetime.Singleton);

            builder.RegisterEntryPoint<HcgfGameScopeEntryPoint>(Lifetime.Singleton);
        }

        internal UniTask BootEntryAsync(IObjectResolver resolver, HcgfBootCoordinator coordinator, CancellationToken ct)
        {
            var opts = new HcgfBootOptions
            {
                GameId = GameId,
                DefaultPlayerId = DefaultPlayerId
            };
            return coordinator.RunAsync(
                GetBootMetadata(),
                opts,
                token =>
                {
                    OnPrepareUnityHost(resolver);
                    return OnFirstInteractiveAsync(resolver, token);
                },
                ct);
        }

        [HCGF.Contracts.Modules.Preserve]
        internal sealed class HcgfGameScopeEntryPoint : IStartable, IDisposable
        {
            private readonly HcgfGameScope _scope;
            private readonly IObjectResolver _resolver;
            private readonly HcgfBootCoordinator _coordinator;
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();

            [HCGF.Contracts.Modules.Preserve]
            public HcgfGameScopeEntryPoint(HcgfGameScope scope, IObjectResolver resolver, HcgfBootCoordinator coordinator)
            {
                _scope = scope;
                _resolver = resolver;
                _coordinator = coordinator;
            }

            public void Start() => RunSafeAsync(_cts.Token).Forget();

            private async UniTaskVoid RunSafeAsync(CancellationToken ct)
            {
                try
                {
                    await _scope.BootEntryAsync(_resolver, _coordinator, ct);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
            }

            public void Dispose()
            {
                _cts.Cancel();
                _cts.Dispose();
            }
        }
    }
}
#endif
