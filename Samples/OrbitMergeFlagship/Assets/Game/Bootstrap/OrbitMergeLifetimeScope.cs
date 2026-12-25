using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core.Configs.Generated;
using Game.Features.OrbitMerge;
using HCGF.Config;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Generated;
using HCGF.Kernel.Identity;
using HCGF.Monetization.Purchases.Catalog;
using HCGF.Runtime.Bootstrap;
using HCGF.Runtime.DI;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Settings;
using HCGF.UI;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Game.Bootstrap
{
    internal sealed class FlagshipAdContextProvider : IAdContextProvider
    {
        public int PlayerLevel => 5;
        public bool TutorialCompleted => true;
    }

    internal sealed class FlagshipProductCatalogSource : IProductCatalogSource
    {
        private readonly IConfigService _config;
        public int Priority => 0;

        public FlagshipProductCatalogSource(IConfigService config) => _config = config;

        public UniTask<IReadOnlyList<ProductDefinition>> LoadProductsAsync(CancellationToken ct = default)
        {
            var table = _config.Get<ProductConfigTable>();
            var list = new List<ProductDefinition>(table?.All.Count ?? 0);
            if (table != null)
            {
                for (var i = 0; i < table.All.Count; i++)
                {
                    var row = table.All[i];
                    var kind = Enum.TryParse<ProductKind>(row.Kind, true, out var parsed)
                        ? parsed
                        : ProductKind.Consumable;
                    var skus = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (!string.IsNullOrWhiteSpace(row.AppleSku)) skus["apple"] = row.AppleSku;
                    if (!string.IsNullOrWhiteSpace(row.GooglePlaySku)) skus["google_play"] = row.GooglePlaySku;
                    if (!string.IsNullOrWhiteSpace(row.WeChatSku)) skus["wechat_midas"] = row.WeChatSku;
                    if (!string.IsNullOrWhiteSpace(row.DouyinSku)) skus["douyin_pay"] = row.DouyinSku;
                    list.Add(new ProductDefinition(row.ProductId, kind, skus, row.FallbackPriceUsd, row.CurrencyCode));
                }
            }
            return UniTask.FromResult<IReadOnlyList<ProductDefinition>>(list);
        }
    }

    /// <summary>
    /// Single VContainer Composition Root for the standalone OrbitMergeFlagship project.
    /// 100% wired via Roslyn-generated HcgfGeneratedBootstrap.InstallAll + StagedBootPipeline + FileBucketStore
    /// with ZERO manual service construction bypasses or concrete Monetization/Online/Economy downcasts.
    /// </summary>
    public sealed class OrbitMergeLifetimeScope : LifetimeScope
    {
        [SerializeField] private OrbitMergeHudViewBehaviour _hudView;
        [SerializeField] private UIRoot _uiRoot;

        public string CustomSaveDirectory { get; set; }

        protected override void Configure(IContainerBuilder builder)
        {
            var registrar = new VContainerRegistrar(builder);
            var settings = new RuntimeSettingsRegistry()
                .RegisterBase(new ProductCatalogSettings { RequireRegisteredProducts = true });
            var ctx = new RuntimeModuleInstallContext(HcgfPlatforms.Editor, isDevelopmentBuild: true, settings);

            // 1. Register pull-based gameplay ad context provider & config-backed product catalog source
            registrar.RegisterInstance<IAdContextProvider>(new FlagshipAdContextProvider());
            registrar.RegisterFactory<IProductCatalogSource>(r => new FlagshipProductCatalogSource(r.Resolve<IConfigService>()));

            // 2. Install all active framework, economy, online, and monetization modules via Roslyn source generator
            HcgfGeneratedBootstrap.InstallAll(registrar, ctx);
            registrar.RegisterInstance<IReadOnlyList<RegisteredWindowDescriptor>>(HcgfGeneratedBootstrap.GetRegisteredWindows());

            // 3. Register real exported JSON config tables
            var tablesDir = Path.Combine(Application.dataPath, "Game", "Configs", "Tables");
            registrar.RegisterFactory<IConfigTableLoader>(_ => JsonConfigTableLoader<ItemConfigTable>.FromFile(
                Path.Combine(tablesDir, "ItemConfig.json"), ItemConfigTable.ParseJson));
            registrar.RegisterFactory<IConfigTableLoader>(_ => JsonConfigTableLoader<LevelConfigTable>.FromFile(
                Path.Combine(tablesDir, "LevelConfig.json"), LevelConfigTable.ParseJson,
                (tbl, resolve) => tbl.ValidateReferences(resolve)));
            registrar.RegisterFactory<IConfigTableLoader>(_ => JsonConfigTableLoader<ProductConfigTable>.FromFile(
                Path.Combine(tablesDir, "ProductConfig.json"), ProductConfigTable.ParseJson));

            // 4. Register game-specific SaveableModel, L1 UseCase, and Passive MVP Presenter (100% contract-driven!)
            registrar.RegisterSingletonAsSelfAnd<OrbitMergeSaveModel, ISaveableModel>();
            registrar.RegisterFactory<OrbitMergeUseCase>(r =>
            {
                r.TryResolve<IDebugCommandRegistry>(out var gm);
                return new OrbitMergeUseCase(
                    r.Resolve<OrbitMergeSaveModel>(),
                    r.Resolve<ISaveService>(),
                    r.Resolve<ILocalClaimLedger>(),
                    r.Resolve<IRewardFulfillmentPort>(),
                    r.Resolve<IEconomyQueryPort>(),
                    r.Resolve<IEntitlementQuery>(),
                    r.Resolve<IConfigService>(),
                    r.Resolve<ILocalizationService>(),
                    r.Resolve<IConsentService>(),
                    r.Resolve<IAdService>(),
                    r.Resolve<IPurchaseService>(),
                    r.Resolve<ICloudSaveService>(),
                    r.Resolve<IRedDotService>(),
                    msg => Debug.Log($"[Toast] {msg}"),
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
