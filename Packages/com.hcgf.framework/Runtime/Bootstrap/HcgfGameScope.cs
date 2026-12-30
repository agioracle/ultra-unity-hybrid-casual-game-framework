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
using ITimer = HCGF.Contracts.Time.ITimer;
using HCGF.Runtime.DI;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Providers;
using HCGF.Runtime.Settings;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace HCGF.Runtime.Bootstrap
{
    /// <summary>
    /// Standard v2 VContainer composition root eliminating repetitive LifetimeScope and BootEntry boilerplate.
    /// Games subclass HcgfGameScope (~15 lines), wire HcgfGeneratedBootstrap.InstallAll, and override OnFirstInteractiveAsync.
    /// Automatically applies AppRuntimeSettings, binds ApplicationLifecycleBridge (Pause/Quit/Timer/Network),
    /// and activates IMemoryPressureService so low-memory trimming is always wired.
    /// </summary>
    public abstract class HcgfGameScope : LifetimeScope
    {
        [SerializeField] private HcgfRuntimeProfileAsset _runtimeProfile;
        [SerializeField] private string _gameId = "com.studio.game";
        [SerializeField] private string _defaultPlayerId = "local_player";

        protected virtual string GameId => string.IsNullOrWhiteSpace(_gameId) ? "com.studio.game" : _gameId;
        protected virtual string DefaultPlayerId => string.IsNullOrWhiteSpace(_defaultPlayerId) ? "local_player" : _defaultPlayerId;
        protected virtual string PlatformKeyOverride => string.Empty;
        protected virtual bool AutoSignInAuthenticated => false;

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

            // LifetimeScope already registers the concrete GameScope as itself. A factory
            // exposes only the base type and leaves disposal to the owning Unity component.
            registrar.RegisterFactory<HcgfGameScope>(_ => this, singleton: false);
            // Subscribe Application.lowMemory immediately on container build before any pressure warning arrives.
            builder.RegisterBuildCallback(r => { r.TryResolve<IMemoryPressureService>(out _); });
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
            if (Application.isPlaying)
            {
                ApplyRuntimeSettings(resolver);
                EnsureApplicationLifecycleBridge(resolver);
            }

            var opts = new HcgfBootOptions
            {
                GameId = ResolveGameId(resolver),
                PlatformKey = PlatformKeyOverride,
                DefaultPlayerId = DefaultPlayerId,
                AutoSignInAuthenticated = AutoSignInAuthenticated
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

        private string ResolveGameId(IObjectResolver resolver)
        {
            if (!string.IsNullOrWhiteSpace(_gameId) && !string.Equals(_gameId, "com.studio.game", StringComparison.Ordinal))
                return GameId;
            if (resolver.TryResolve<AppRuntimeSettings>(out var appSettings) &&
                appSettings != null &&
                !string.IsNullOrWhiteSpace(appSettings.GameId))
            {
                return appSettings.GameId;
            }
            return GameId;
        }

        private static void ApplyRuntimeSettings(IObjectResolver resolver)
        {
            if (!resolver.TryResolve<AppRuntimeSettings>(out var appSettings) || appSettings == null)
                return;
            var fps = appSettings.ClampTargetFrameRate();
            if (fps > 0) Application.targetFrameRate = fps;
            Screen.sleepTimeout = appSettings.KeepScreenOn
                ? SleepTimeout.NeverSleep
                : SleepTimeout.SystemSetting;
        }

        private static void EnsureApplicationLifecycleBridge(IObjectResolver resolver)
        {
            resolver.TryResolve<IEventBus>(out var eventBus);
            resolver.TryResolve<IShutdownCoordinator>(out var shutdown);
            resolver.TryResolve<ITimer>(out var timers);
            resolver.TryResolve<RuntimeNetworkStatusService>(out var networkStatus);

            var existing = UnityEngine.Object.FindObjectOfType<ApplicationLifecycleBridge>();
            if (existing == null)
            {
                var go = new GameObject("[HCGF.ApplicationLifecycleBridge]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                existing = go.AddComponent<ApplicationLifecycleBridge>();
            }
            existing.Bind(eventBus, shutdown, timers, networkStatus != null ? (Action)networkStatus.Poll : null);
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
