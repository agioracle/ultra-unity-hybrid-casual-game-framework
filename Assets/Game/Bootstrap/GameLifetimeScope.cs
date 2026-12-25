#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core.Rules;
using Game.Features.Starter;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Generated;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.DI;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Settings;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Game.Bootstrap
{
    internal sealed class LocalGuestSessionBootStep : IDependentBootStep
    {
        private readonly PlayerSessionService _session;
        private readonly AppRuntimeSettings _appSettings;

        public string StepId => "hcgf.session";
        public IReadOnlyList<string> DependsOn => Array.Empty<string>();
        public string Description => "Initialize Local Player Session";
        public BootStage Stage => BootStage.Stage0_Blocking;
        public int Order => 10;
        public bool RequiresPrivacyConsent => false;
        public bool AllowDegradedFailure => false;

        public LocalGuestSessionBootStep(PlayerSessionService session, AppRuntimeSettings appSettings)
        {
            _session = session;
            _appSettings = appSettings ?? new AppRuntimeSettings();
        }

        public UniTask ExecuteAsync(CancellationToken ct)
        {
            if (!_session.Current.IsReady)
            {
#if WECHAT_MINIGAME
                const string platformCode = "wx";
#elif DOUYIN_MINIGAME
                const string platformCode = "dy";
#else
                const string platformCode = "app";
#endif
                var gameId = string.IsNullOrWhiteSpace(_appSettings.GameId) ? "com.studio.ultra" : _appSettings.GameId;
                _session.SignIn(new PlatformScope(gameId, platformCode, PlayerId.Parse("guest_local")), isAuthenticated: false);
            }
            return UniTask.CompletedTask;
        }
    }

    internal sealed class LocalSaveBootStep : IDependentBootStep
    {
        private readonly ISaveService _save;

        public string StepId => "hcgf.save";
        public IReadOnlyList<string> DependsOn { get; } = new[] { "hcgf.session" };
        public string Description => "Load Sharded Local Save";
        public BootStage Stage => BootStage.Stage0_Blocking;
        public int Order => 20;
        public bool RequiresPrivacyConsent => false;
        public bool AllowDegradedFailure => false;

        public LocalSaveBootStep(ISaveService save) => _save = save;

        public UniTask ExecuteAsync(CancellationToken ct)
        {
            _save.LoadForCurrentSession();
            return UniTask.CompletedTask;
        }
    }

    /// <summary>
    /// Real VContainer Async EntryPoint driving StagedBootPipeline (Stage 0 -> Stage 1 & Stage 2) from Boot.unity.
    /// Applies AppRuntimeSettings (targetFrameRate, sleepTimeout) before entering Stage 0.
    /// </summary>
    public sealed class GameEntry : IAsyncStartable
    {
        private readonly StagedBootPipeline _pipeline;
        private readonly CapabilityReadinessService _readiness;
        private readonly AppRuntimeSettings _appSettings;
        private readonly IEventBus _eventBus;
        private readonly IShutdownCoordinator _shutdown;
        private readonly HCGF.Contracts.Time.ITimerService _timers;

        public bool FirstInteractiveReached => _pipeline.FirstInteractiveReached;
        public bool CommercialReadyReached => _pipeline.CommercialReadyReached;

        public GameEntry(
            StagedBootPipeline pipeline,
            CapabilityReadinessService readiness,
            AppRuntimeSettings appSettings,
            IEventBus eventBus = null,
            IShutdownCoordinator shutdown = null,
            HCGF.Contracts.Time.ITimerService timers = null)
        {
            _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            _readiness = readiness ?? throw new ArgumentNullException(nameof(readiness));
            _appSettings = appSettings ?? new AppRuntimeSettings();
            _eventBus = eventBus;
            _shutdown = shutdown;
            _timers = timers;
        }

        public async UniTask StartAsync(CancellationToken cancellation)
        {
            if (Application.isPlaying)
            {
                var fps = _appSettings.ClampTargetFrameRate();
                if (fps > 0) Application.targetFrameRate = fps;
                Screen.sleepTimeout = _appSettings.KeepScreenOn
                    ? SleepTimeout.NeverSleep
                    : SleepTimeout.SystemSetting;

                EnsureApplicationLifecycleBridge();
            }

            _readiness.SeedFromBootstrap(HcgfGeneratedBootstrap.RegisteredModuleIds, HcgfGeneratedBootstrap.DeactivatedModuleIds);
            foreach (var binding in HcgfGeneratedBootstrap.ProvidedCapabilities)
                _readiness.BindCapability(binding.Capability, binding.ModuleId);

            await _pipeline.RunStage0Async(_ => UniTask.CompletedTask, cancellation);
            // Only mark core/non-commercial modules operational after Stage 0; commercial modules activate after Stage 2!
            MarkStageReadiness(isCommercialStage: false);
            RunBackgroundStagesAsync(cancellation).Forget();
        }

        private async UniTaskVoid RunBackgroundStagesAsync(CancellationToken cancellation)
        {
            await _pipeline.RunBackgroundAndCommercialStagesAsync(cancellation);
            if (!cancellation.IsCancellationRequested && _pipeline.CommercialReadyReached)
                MarkStageReadiness(isCommercialStage: true);
        }

        private void MarkStageReadiness(bool isCommercialStage)
        {
            var registered = _readiness.GetRegisteredModuleIds();
            for (var i = 0; i < registered.Count; i++)
            {
                var id = registered[i];
                var isMonetization = id.StartsWith("hcgf.monetization", StringComparison.Ordinal);
                if (isMonetization != isCommercialStage) continue;
                if (_readiness.GetModuleState(id) == ModuleLifecycleState.Registered)
                    _readiness.SetModuleState(id, ModuleLifecycleState.Ready);
            }
            _readiness.MarkAllReadyEnabled();
        }

        private void EnsureApplicationLifecycleBridge()
        {
            var existing = UnityEngine.Object.FindObjectOfType<ApplicationLifecycleBridge>();
            if (existing == null)
            {
                var go = new GameObject("[HCGF.ApplicationLifecycleBridge]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                existing = go.AddComponent<ApplicationLifecycleBridge>();
            }
            existing.Bind(_eventBus, _shutdown, _timers);
        }
    }

    /// <summary>
    /// Single composition root invoking Roslyn-generated zero-reflection HcgfGeneratedBootstrap.InstallAll
    /// with decentralized per-module runtime settings and per-platform overrides.
    /// </summary>
    public sealed class GameLifetimeScope : LifetimeScope
    {
        [SerializeField] private HcgfRuntimeProfileAsset _runtimeProfile;

        protected override void Configure(IContainerBuilder builder)
        {
            var registrar = new VContainerRegistrar(builder);
            var registry = _runtimeProfile != null
                ? _runtimeProfile.BuildRegistry()
                : new RuntimeSettingsRegistry();
            var context = new RuntimeModuleInstallContext(ResolveActivePlatform(), ResolveIsDevelopmentBuild(), registry);

            var appSettings = context.GetSettingsOrDefault<AppRuntimeSettings>();
            registrar.RegisterInstance(appSettings);

            HcgfGeneratedBootstrap.InstallAll(registrar, context);
            registrar.RegisterInstance<IReadOnlyList<RegisteredWindowDescriptor>>(HcgfGeneratedBootstrap.GetRegisteredWindows());
            ConfigureGame(registrar);

            builder.RegisterEntryPoint<GameEntry>(Lifetime.Singleton).AsSelf();
        }

        private static void ConfigureGame(IServiceRegistrar registrar)
        {
            registrar.RegisterSingleton<StarterSessionRules>();
            registrar.RegisterSingletonAsSelfAnd<StarterProgressModel, ISaveableModel>();
            registrar.RegisterSingleton<StarterSessionUseCase>();
            registrar.RegisterSingleton<LocalGuestSessionBootStep, IBootStep>();
            registrar.RegisterSingleton<LocalSaveBootStep, IBootStep>();
        }

        private static HcgfPlatforms ResolveActivePlatform()
        {
            HcgfPlatforms mask;
#if UNITY_EDITOR
            mask = HcgfPlatforms.Editor;
#elif WECHAT_MINIGAME
            mask = HcgfPlatforms.WeChatMiniGame;
#elif DOUYIN_MINIGAME
            mask = HcgfPlatforms.DouyinMiniGame;
#elif UNITY_IOS
            mask = HcgfPlatforms.Ios;
#else
            mask = HcgfPlatforms.Android;
#endif
#if DEVELOPMENT_BUILD
            mask |= HcgfPlatforms.DevelopmentBuild;
#endif
            return mask;
        }

        private static bool ResolveIsDevelopmentBuild()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return true;
#else
            return false;
#endif
        }
    }
}
#endif
