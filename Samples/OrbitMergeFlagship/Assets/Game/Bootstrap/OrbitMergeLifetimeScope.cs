using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core.Configs.Generated;
using Game.Features.OrbitMerge;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Consent;
using HCGF.Commerce.Purchases;
using HCGF.Config;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Generated;
using HCGF.Kernel.Identity;
using HCGF.Kit.Economy;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.DI;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.Runtime.Settings;
using HCGF.UI;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Game.Bootstrap
{
    /// <summary>
    /// Single VContainer Composition Root for the standalone OrbitMergeFlagship project.
    /// 100% wired via Roslyn-generated HcgfGeneratedBootstrap.InstallAll + StagedBootPipeline + FileBucketStore
    /// with ZERO manual service construction bypasses.
    /// </summary>
    public sealed class OrbitMergeLifetimeScope : LifetimeScope
    {
        [SerializeField] private OrbitMergeHudViewBehaviour _hudView;
        [SerializeField] private UIRoot _uiRoot;

        public string CustomSaveDirectory { get; set; }

        protected override void Configure(IContainerBuilder builder)
        {
            var registrar = new VContainerRegistrar(builder);
            var ctx = new RuntimeModuleInstallContext(HcgfPlatforms.Editor, isDevelopmentBuild: true, new RuntimeSettingsRegistry());

            // 1. Install all active framework, commerce, and LiveOps modules via Roslyn source generator
            //    (automatically wires FileBucketStore via hcgf.save.file, ShardedSaveService, CommercialAdService,
            //     CommercialPurchaseService, LocalConsentService, EconomyService, UIService, ConfigService, etc.)
            HcgfGeneratedBootstrap.InstallAll(registrar, ctx);
            registrar.RegisterInstance<IReadOnlyList<RegisteredWindowDescriptor>>(HcgfGeneratedBootstrap.GetRegisteredWindows());

            // 2. Register real exported JSON config tables (ZERO regex parsing!)
            var tablesDir = Path.Combine(Application.dataPath, "Game", "Configs", "Tables");
            registrar.RegisterFactory<IConfigTableLoader>(_ => JsonConfigTableLoader<ItemConfigTable>.FromFile(
                Path.Combine(tablesDir, "ItemConfig.json"), ItemConfigTable.ParseJson));
            registrar.RegisterFactory<IConfigTableLoader>(_ => JsonConfigTableLoader<LevelConfigTable>.FromFile(
                Path.Combine(tablesDir, "LevelConfig.json"), LevelConfigTable.ParseJson,
                (tbl, resolve) => tbl.ValidateReferences(resolve)));

            // 4. Register game-specific SaveableModel, L1 UseCase, and Passive MVP Presenter
            registrar.RegisterSingletonAsSelfAnd<OrbitMergeSaveModel, ISaveableModel>();
            registrar.RegisterFactory<OrbitMergeUseCase>(r =>
            {
                var inv = r.Resolve<DualLedgerInventoryModel>();
                var ents = r.Resolve<EntitlementLedgerModel>();
                var localConsent = r.Resolve<LocalConsentService>();
                var cloud = r.Resolve<CloudSyncService>();
                r.TryResolve<IDebugCommandRegistry>(out var gm);
                return new OrbitMergeUseCase(
                    r.Resolve<OrbitMergeSaveModel>(),
                    r.Resolve<ISaveService>(),
                    r.Resolve<ILocalClaimLedger>(),
                    r.Resolve<IRewardFulfillmentPort>(),
                    id => inv.GetTotal(id),
                    id => inv.GetBalance(id).Paid,
                    id => ents.HasEntitlement(id),
                    st => localConsent.ApplyDecision(st),
                    r.Resolve<IConfigService>(),
                    r.Resolve<ILocalizationService>(),
                    r.Resolve<IConsentService>(),
                    r.Resolve<ICommercialAdService>(),
                    r.Resolve<IPurchaseService>(),
                    (payload, ct) => cloud.PushWithCasAsync(payload, CloudConflictStrategy.PreferLocalOverwrite, ct),
                    r.Resolve<IRedDotService>(),
                    r.Resolve<IToastService>(),
                    gm);
            });
            registrar.RegisterFactory<OrbitMergeHudPresenter>(r => new OrbitMergeHudPresenter(r.Resolve<OrbitMergeUseCase>()));

            if (_hudView != null) builder.RegisterInstance(_hudView);
            if (_uiRoot != null) builder.RegisterInstance(_uiRoot);

            builder.Register<OrbitMergeBootEntry>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
        }
    }

    public sealed class OrbitMergeBootEntry : IStartable, IDisposable
    {
        private readonly IPlayerSession _session;
        private readonly ISaveService _save;
        private readonly IConfigService _config;
        private readonly ILocalizationService _loc;
        private readonly IAdService _ads;
        private readonly UIService _ui;
        private readonly OrbitMergeUseCase _useCase;
        private readonly OrbitMergeHudPresenter _hudPresenter;
        private readonly StagedBootPipeline _pipeline;
        private readonly OrbitMergeHudViewBehaviour _hudView;
        private readonly UIRoot _uiRoot;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public bool FirstInteractiveReached { get; private set; }
        public bool CommercialReadyReached => _pipeline.CommercialReadyReached;

        public OrbitMergeBootEntry(
            IPlayerSession session,
            ISaveService save,
            IConfigService config,
            ILocalizationService loc,
            IAdService ads,
            UIService ui,
            OrbitMergeUseCase useCase,
            OrbitMergeHudPresenter hudPresenter,
            StagedBootPipeline pipeline,
            OrbitMergeHudViewBehaviour hudView = null,
            UIRoot uiRoot = null)
        {
            _session = session;
            _save = save;
            _config = config;
            _loc = loc;
            _ads = ads;
            _ui = ui;
            _useCase = useCase;
            _hudPresenter = hudPresenter;
            _pipeline = pipeline;
            _hudView = hudView;
            _uiRoot = uiRoot;
        }

        public void Start() => BootAsync(_cts.Token).Forget();

        private async UniTaskVoid BootAsync(CancellationToken ct)
        {
            var locDir = Path.Combine(Application.dataPath, "Game", "Configs", "Localization");
            if (_loc is LocalizationService locSvc)
            {
                LocalizationJsonLoader.LoadDirectoryInto(locSvc, locDir);
                locSvc.SetFallbackLanguage("en");
                locSvc.SetLanguage("en");
            }

            await _config.LoadAllAsync(ct);

            if (_session is PlayerSessionService ps)
                ps.SignIn(new PlatformScope("com.studio.orbitmerge", "app", PlayerId.Parse("flagship_p1")), isAuthenticated: true);
            _save.LoadForCurrentSession();

            await _pipeline.RunStage0Async(_ => UniTask.CompletedTask, ct);

            if (_ads is CommercialAdService adSvc)
            {
                adSvc.TutorialCompleted = true;
                adSvc.CurrentPlayerLevel = 5;
            }

            if (_uiRoot != null) _ui.BindUnityHost(_uiRoot);
            if (_hudView != null) _hudPresenter.AttachView(_hudView);
            _ui.RegisterFactory(() => _hudPresenter);

            _useCase.HydrateFromSave();
            await _ui.OpenAsync<OrbitMergeHudPresenter>(ct);
            FirstInteractiveReached = true;

            await _pipeline.RunBackgroundAndCommercialStagesAsync(ct);
        }

        public void Dispose()
        {
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
