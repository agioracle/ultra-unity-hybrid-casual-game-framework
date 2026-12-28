using Game.Features.Stages;
using Game.Features.Expedition;
using Game.Features.SampleMenu;
using Game.Features.Duel;
using HCGF.Monetization.Opportunities;
using HCGF.Contracts.Debug;
using HCGF.Monetization.Purchases.Services;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Pipeline;
using HCGF.Monetization.Core.Fencing;
using HCGF.Runtime.Save;
using HCGF.Runtime.Privacy;
using HCGF.Monetization.Ads.Formats;
using HCGF.Monetization.Ads.Ledger;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Economy;
using HCGF.Contracts.Time;
using HCGF.Contracts.Network;
using HCGF.Runtime.Pooling;
using HCGF.Runtime.Commands;
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core.Configs.Generated;
using Game.Features.OrbitMerge;
using HCGF.Config;
using HCGF.Contracts.Analytics;
using HCGF.Analytics;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Config;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Generated;
using HCGF.Kernel.Identity;
using HCGF.Monetization.Purchases.Catalog;
using HCGF.Monetization.Purchases.Gateways;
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
    // Inspect only synthetic samples. This sink stores counts, never property values.
    internal sealed class LocalEventMonitor : IAnalyticsBatchSink
    {
        public int Redacted { get; private set; }
        public void Track(in AnalyticsEvent evt)
        {
            if (evt.Name != "orbit_example" || evt.Properties == null) return;
            foreach (var p in evt.Properties)
                if (p.Key == "email" && p.Value == "[REDACTED]") Redacted++;
        }
        public void TrackBatch(IReadOnlyList<AnalyticsEvent> batch)
        {
            foreach (var evt in batch) Track(evt);
        }
    }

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

    public static class DevelopmentBff
    {
        public static bool UseHttps(string option)
        {
            if (string.IsNullOrEmpty(option) || option == "0") return false;
            if (option == "1") return true;
            throw new ArgumentException("BFF HTTPS flag must be 0 or 1.");
        }

        public static string Origin(int port, bool https)
        {
            if (port <= 0 || port > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(port));
            return (https ? "https://" : "http://") + "127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string EditorOrigin(int port) =>
            Origin(port, UseHttps(Environment.GetEnvironmentVariable("HCGF_TEST_BFF_HTTPS")));
    }

    /// <summary>
    /// Single VContainer Composition Root for the standalone OrbitMergeFlagship verification sample.
    /// Production game services are wired via Roslyn-generated HcgfGeneratedBootstrap.InstallAll + StagedBootPipeline.
    /// Isolated in-memory QA sandboxes (VaultLab, SaveLab, OrderLab, AdLab, SummitPanel) are constructed separately
    /// solely for interactive framework testing; new games should follow the clean slice pattern in
    /// Features/Expedition/ and Features/Duel/ rather than copying QA sandbox factories.
    /// </summary>
    public sealed class OrbitMergeLifetimeScope : LifetimeScope
    {
        [SerializeField] private OrbitMergeHudViewBehaviour _hudView;
        [SerializeField] private UIRoot _uiRoot;

        [SerializeField, HideInInspector] private int _developmentBffPort = 0;
        [SerializeField, HideInInspector] private bool _developmentBffHttps = false;
        [SerializeField, HideInInspector] private HcgfModuleSettingsAsset _developmentAds = null;
        [SerializeField] private TextAsset _items;
        [SerializeField] private TextAsset _levels;
        [SerializeField] private TextAsset _products;
        [SerializeField] private TextAsset[] _languages;

        private static SummitPanel.Expedition CreateExpedition(HCGF.Contracts.Modules.IServiceResolver resolver, bool dev)
        {
            var owner = new PlayerSessionService();
            owner.SignIn(new PlatformScope("com.studio.summit", "memory", PlayerId.Parse("climber")), true);
            var items = new DualLedgerInventoryModel();
            var claims = new LocalClaimLedgerModel();
            var quotes = new FrozenQuoteLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var prefs = new ConsentPrefsModel();
            var rights = new EntitlementLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var save = new ShardedSaveService(new InMemoryBucketStore(), owner,
                new ISaveableModel[] { items, claims, quotes, pending, prefs, rights, orders });
            save.LoadForCurrentSession();
            var clock = new HCGF.Kernel.Time.ManualClock(1700000000000L);
            var economy = new EconomyService(save, items, claims, clock);
            if (!economy.GrantIdempotent("gear", 3, false, "start", OperationId.Compose("gear", "rope")).Succeeded ||
                !economy.GrantIdempotent("gear", 1, true, "demo", OperationId.Compose("gear", "flare")).Succeeded)
            {
                economy.Dispose();
                owner.Dispose();
                throw new InvalidOperationException("Could not initialize expedition gear");
            }
            var strategies = new List<IOpportunityExecutionStrategy>
            {
                new FreeOptionStrategy(save, claims, new EconomyFulfillmentPort(items, clock)),
                new CurrencyExchangeOptionStrategy(OfferOptionKind.SoftCurrency, economy),
                new CurrencyExchangeOptionStrategy(OfferOptionKind.HardCurrency, economy)
            };
            var context = new OpportunityContextBuilder(economy: economy);
            Action<int> changeMode = null;
            Action release = null;
            if (dev && resolver.TryResolve<Func<ISimulationFaultSource, IAdMediationProvider>>(out var makeAd) &&
                resolver.TryResolve<Func<ISimulationFaultSource, IPurchaseChannel>>(out var makeStore) &&
                resolver.TryResolve<Func<ISimulationFaultSource, IPurchaseVerificationGateway>>(out var makeGateway))
            {
                var faults = new HCGF.Debug.RuntimeSimulationFaultSource();
                var consent = new LocalConsentService(prefs, save);
                var presentation = new AdPresentationCoordinator(makeAd(faults), consent);
                var entitlements = new EntitlementService(save, rights);
                var fulfillment = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(items, clock));
                var rewarded = new RewardedAdService(presentation, save, claims, quotes, fulfillment,
                    new AdFrequencyTracker(save, null, clock, owner));
                var channel = makeStore(faults);
                var gateway = makeGateway(faults);
                var catalog = new ProductCatalog(requireRegisteredProducts: true, storeId: channel.StoreId);
                catalog.Register(new ProductDefinition("gems_500"));
                var guard = new MonetizationTransactionGuard(null, owner);
                var processor = new PurchaseOrderProcessor(channel, gateway, save, orders, entitlements, fulfillment, guard, catalog: catalog);
                var purchases = new PurchaseService(channel, gateway, owner, save, orders, processor, entitlements, fulfillment, guard, catalog);
                strategies.Add(new RewardedAdOpportunityStrategy(rewarded));
                strategies.Add(new IapOpportunityStrategy(purchases));
                context = new OpportunityContextBuilder(rewarded, purchases, rights, economy);
                changeMode = mode =>
                {
                    consent.ApplyDecision(mode == 0 ? ConsentState.Denied : ConsentState.GrantedNonPersonalized);
                    faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, mode == 0, 0,
                        default, false, mode == 1 ? SimulatedAdOutcome.Cancel : SimulatedAdOutcome.Success, default,
                        mode == 1 ? SimulatedPurchaseOutcome.Rejected : SimulatedPurchaseOutcome.Success, default, default, default, default));
                };
                changeMode(0);
                release = () => { presentation.Dispose(); faults.Dispose(); };
            }
            var offers = new MonetizationOpportunityOrchestrator(
                new OpportunityEvaluator(new[] { new SummitPanel.WeatherRule() }), context, strategies);
            return new SummitPanel.Expedition(economy, claims, offers, changeMode, () =>
            {
                release?.Invoke();
                economy.Dispose();
                owner.Dispose();
            });
        }

        private static async UniTask<string> ResumeGrantAsync(string origin, ISaveBucketStore host, string key, bool boot, CancellationToken ct)
        {
            var intent = new OrderLab.GrantIntent();
            using var run = CreateOrderRun(origin, host, key, intent);
            return await run.ResumeAsync(intent, OperationId.Compose("resume_v1", key), boot, ct);
        }

        private static OrderLab.Run CreateOrderRun(string origin, ISaveBucketStore host = null,
            string key = null, OrderLab.GrantIntent intent = null)
        {
            var owner = new PlayerSessionService();
            owner.SignIn(new PlatformScope("com.studio.orders", host == null ? "memory" : "restart", PlayerId.Parse(key ?? "lab_" + Guid.NewGuid().ToString("N"))), true);
            var http = new HCGF.Network.UnityHttpService(origin, timeoutSeconds: 5, maxGetRetries: 0);
            var client = new HCGF.Online.Bff.BffSessionClient(http);
            var gateway = new HttpPurchaseVerificationGateway(client);
            var catalog = new ProductCatalog(requireRegisteredProducts: true, storeId: "apple");
            catalog.AddSource(new BffProductCatalogSource(http));
            var channel = new OrderLab.TestStore();
            var items = new DualLedgerInventoryModel();
            var claims = new LocalClaimLedgerModel();
            var pending = new PendingFulfillmentLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var rights = new EntitlementLedgerModel();
            var models = new List<ISaveableModel> { claims, pending, orders, items, rights };
            if (intent != null) models.Add(intent);
            // Only the disposable Order Lab may inject a post-acknowledgement storage fault.
            if (host == null) host = channel.LabStorage = new InMemoryBucketStore();
            var save = new ShardedSaveService(host, owner, models.ToArray());
            save.LoadForCurrentSession();
            var refunds = new OrderLab.RefundObserver();
            var entitlements = new EntitlementService(save, rights, new[] { refunds });
            var clock = new HCGF.Kernel.Time.ManualClock(1700000000000L);
            var fulfillment = new MonetizationFulfillmentService(save, pending, claims, new EconomyFulfillmentPort(items, clock),
                new HttpRemoteRewardFulfillmentPort(client, owner), owner);
            var guard = new MonetizationTransactionGuard(null, owner);
            var processor = new PurchaseOrderProcessor(channel, gateway, save, orders, entitlements, fulfillment, guard, catalog: catalog);
            var purchases = new PurchaseService(channel, gateway, owner, save, orders, processor, entitlements, fulfillment, guard, catalog);
            return new OrderLab.Run(owner, gateway, catalog, channel, items, orders, save, purchases, processor, entitlements, fulfillment, client,
                new BffRevocationSyncService(client, owner, purchases), refunds, claims, pending);
        }

        private static AdLab.Run CreateAdRun(Func<HCGF.Contracts.Debug.ISimulationFaultSource, IAdMediationProvider> factory)
        {
            var owner = new PlayerSessionService();
            var faults = new HCGF.Debug.RuntimeSimulationFaultSource();
            var items = new DualLedgerInventoryModel();
            var quotes = new FrozenQuoteLedgerModel();
            var claims = new LocalClaimLedgerModel();
            owner.SignIn(new PlatformScope("com.studio.adlab", "memory", PlayerId.Parse("lab")), false);
            var prefs = new ConsentPrefsModel();
            var pending = new PendingFulfillmentLedgerModel();
            var rights = new EntitlementLedgerModel();
            var save = new ShardedSaveService(new InMemoryBucketStore(), owner,
                new ISaveableModel[] { claims, pending, quotes, items, prefs, rights });
            save.LoadForCurrentSession();
            var consent = new LocalConsentService(prefs, save);
            var entitlements = new EntitlementService(save, rights);
            var clock = new HCGF.Kernel.Time.ManualClock(1700000000000L);
            var presentation = new AdPresentationCoordinator(new AdLab.CallbackProbe(factory(faults)), consent);

            var banner = new BannerAdService(presentation, rights);
            var fulfillment = new MonetizationFulfillmentService(save, pending, claims,
                new EconomyFulfillmentPort(items, clock));
            var rewarded = new RewardedAdService(presentation, save, claims, quotes, fulfillment,
                new AdFrequencyTracker(save, null, clock, owner));
            return new AdLab.Run(owner, faults, items, quotes, claims, consent, entitlements, presentation, banner, rewarded);
        }

        protected override void Configure(IContainerBuilder builder)
        {
            var registrar = new VContainerRegistrar(builder);
            var settings = new RuntimeSettingsRegistry()
                .RegisterBase(new UIRuntimeSettings { ExpandToFit = true })
                .RegisterBase(new PurchaseGatewaySettings { OfflineDevelopmentCatalog = true })
                .RegisterBase(new ProductCatalogSettings { RequireRegisteredProducts = true });
            var ctx = RuntimeModuleInstallContext.ForCurrentPlayer(settings);
            if (ctx.IsDevelopmentBuild)
            {
                settings.RegisterBase(new InputWindowLab.Window(150))
                    .RegisterOverride(HcgfPlatforms.MiniGame, new InputWindowLab.Window(240))
                    .RegisterOverride(HcgfPlatforms.DouyinMiniGame, new InputWindowLab.Window(300))
                    .RegisterOverride(HcgfPlatforms.DouyinMiniGame | HcgfPlatforms.DevelopmentBuild,
                        new InputWindowLab.Window(400), priority: 1);
            }

            if (ctx.IsDevelopmentBuild && _developmentAds != null)
                settings.RegisterBase(_developmentAds.SettingsType, _developmentAds.BuildSettings());

            if (ctx.IsDevelopmentBuild && _developmentBffPort > 0 && _developmentBffPort <= ushort.MaxValue)
            {
                settings.RegisterBase(new HCGF.Network.NetworkRuntimeSettings
                {
                    BaseOriginUrl = DevelopmentBff.Origin(_developmentBffPort, _developmentBffHttps),
                    TimeoutSeconds = 5,
                    MaxGetRetries = 0
                });
                Debug.Log("[OrbitMerge] Cloud transport: loopback BFF");
            }

            // 1. Register pull-based gameplay ad context provider & config-backed product catalog source
            var monitor = new LocalEventMonitor();
            registrar.RegisterInstance<IAnalyticsSink>(monitor);
            registrar.RegisterInstance<IAdContextProvider>(new FlagshipAdContextProvider());
            registrar.RegisterFactory<IProductCatalogSource>(r => new FlagshipProductCatalogSource(r.Resolve<IConfigService>()));

            // 2. Install all active framework, economy, online, and monetization modules via Roslyn source generator
            HcgfGeneratedBootstrap.InstallAll(registrar, ctx);
            registrar.RegisterInstance<IReadOnlyList<RegisteredWindowDescriptor>>(HcgfGeneratedBootstrap.GetRegisteredWindows());

            // 3. Register real exported JSON config tables
            registrar.RegisterFactory<IConfigTableLoader>(_ => new JsonConfigTableLoader<ItemConfigTable>(
                ct => UniTask.FromResult(_items.text), ItemConfigTable.ParseJson));
            registrar.RegisterFactory<IConfigTableLoader>(_ => new JsonConfigTableLoader<LevelConfigTable>(
                ct => UniTask.FromResult(_levels.text), LevelConfigTable.ParseJson,
                (tbl, resolve) => tbl.ValidateReferences(resolve)));
            registrar.RegisterFactory<IConfigTableLoader>(_ => new JsonConfigTableLoader<ProductConfigTable>(
                ct => UniTask.FromResult(_products.text), ProductConfigTable.ParseJson));
            registrar.RegisterFactory<TrailStage>(r =>
                TrailContent.Create?.Invoke(r.Resolve<LifecycleScopeRegistry>()) is TrailContent content ? new TrailStage(content, _hudView) :
                    new TrailStage(r.Resolve<HCGF.Contracts.Assets.ISceneService>(),
                        new TrailMarkers(r.Resolve<HCGF.Runtime.Assets.LocalAssetService>(), _hudView)));
            registrar.RegisterFactory<IMemoryPressureResponder>(r => r.Resolve<TrailStage>());
            builder.RegisterBuildCallback(resolver =>
            {
                // Eagerly attach Application.lowMemory, even if no diagnostics button is pressed.
                resolver.Resolve<IMemoryPressureService>();
                var bridge = gameObject.GetComponent<ApplicationLifecycleBridge>() ??
                    gameObject.AddComponent<ApplicationLifecycleBridge>();
                bridge.Bind(resolver.Resolve<IEventBus>(), resolver.Resolve<IShutdownCoordinator>(),
                    resolver.Resolve<ITimerService>());
                if (resolver.Resolve<ILocalizationService>() is LocalizationService loc)
                {
                    foreach (var language in _languages)
                        LocalizationJsonLoader.LoadJsonInto(loc, language.name, language.text);
                    loc.SetFallbackLanguage("en");
                    loc.SetLanguage("en");
                }
            });

            // 4. Register game-specific SaveableModel, L1 UseCase, and Passive MVP Presenter (100% contract-driven!)
            registrar.RegisterFactory<ISoundDiagnostics>(r => new SoundBindings(r.Resolve<HCGF.Runtime.Assets.LocalAssetService>()));
            registrar.RegisterFactory<SoundPanel>(r => new SoundPanel(r.Resolve<HCGF.Contracts.Assets.IAssetService>(),
                r.Resolve<HCGF.Contracts.Audio.IAudioService>(), r.Resolve<ISoundDiagnostics>()));
            IBffHttpClient DevelopmentClient(HCGF.Contracts.Modules.IServiceResolver r)
            {
                if (!ctx.IsDevelopmentBuild) return null;
                IBffHttpClient bff = null;
                if (_developmentBffPort > 0 && _developmentBffPort <= ushort.MaxValue)
                    bff = r.Resolve<IBffHttpClient>();
                else if (Application.isEditor &&
                    ushort.TryParse(Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"), out var testPort) && testPort > 0)
                {
                    // The Editor defaults to simulated cloud. Only the isolated test process opts in.
                    var http = new HCGF.Network.UnityHttpService(DevelopmentBff.EditorOrigin(testPort),
                        timeoutSeconds: 5, maxGetRetries: 0);
                    bff = new HCGF.Online.Bff.BffSessionClient(http, r.Resolve<ITrustedClock>());
                }
                return bff;
            }
            registrar.RegisterFactory<MeteorSource>(r => new MeteorSource(DevelopmentClient(r), r.Resolve<IPlayerSession>()));
            if (ctx.IsDevelopmentBuild)
                registrar.RegisterFactory<IRemoteConfigSource>(r => r.Resolve<MeteorSource>());
            registrar.RegisterFactory<IMeteorPolicy>(r => new MeteorPolicy(r.Resolve<FiveLayerRemoteConfigService>(),
                r.Resolve<IPlayerSession>(), r.Resolve<HCGF.Kernel.Time.IClock>(), r.Resolve<ExperimentSaveModel>(), r.Resolve<MeteorSource>()));
            registrar.RegisterFactory<ConfigPanel>(r => new ConfigPanel(r.Resolve<IConfigService>(),
                r.Resolve<IRemoteConfigService>(), r.Resolve<IExperimentService>(), r.Resolve<IMeteorPolicy>(),
                new ReferenceTrial().AdvanceAsync, ctx.IsDevelopmentBuild));
            LiveOpsBindings.Register(registrar);
            registrar.RegisterFactory<LiveOpsPanel>(r => new LiveOpsPanel(r.Resolve<ILiveOps>(),
                r.Resolve<HCGF.Kernel.Time.IClock>(), r.Resolve<IEconomyQueryPort>(),
                r.Resolve<ILocalClaimLedger>(), r.Resolve<IMonetizationOpportunityService>(), ctx.IsDevelopmentBuild));
            registrar.RegisterSingletonAsSelfAnd<OrbitPreferences, ISaveableModel>();
            registrar.RegisterSingletonAsSelfAnd<ExpeditionProgress, ISaveableModel>();
            registrar.RegisterFactory<ExpeditionUseCase>(r => new ExpeditionUseCase(
                r.Resolve<ExpeditionProgress>(), r.Resolve<HCGF.Kernel.Time.IClock>(), r.Resolve<ISaveService>(),
                r.Resolve<IRewardFulfillmentPort>(), r.Resolve<IEconomyExchangePort>(), r.Resolve<IEconomyQueryPort>()));
            registrar.RegisterSingletonAsSelfAnd<OrbitMergeSaveModel, ISaveableModel>();
            // Keep fault injection outside the game session and never resolve the platform store here.
            registrar.RegisterFactory<IVaultLab>(r => new VaultLab(items =>
            {
                var owner = new PlayerSessionService();
                return (owner, new ShardedSaveService(new InMemoryBucketStore(), owner, new ISaveableModel[] { items }));
            }));
            registrar.RegisterFactory<IRailLab>(_ => new RailLab(
                () => new PlayerSessionService(), () => new SerialAsyncQueue(), new HCGF.Runtime.Events.StructEventBus()));
            registrar.RegisterFactory<ISessionLab>(_ => new SessionLab(() =>
            {
                var scopes = new LifecycleScopeRegistry();
                var session = new PlayerSessionService(scopes);
                var store = new InMemoryBucketStore();
                return new SessionLab.Run(scopes, session, new HCGF.Runtime.Lifecycle.WindowScope(),
                    record => new ShardedSaveService(store, session, new ISaveableModel[] { record }));
            }));
            registrar.RegisterFactory<ISaveLab>(r =>
            {
                var labSession = new PlayerSessionService();
                var transport = r.Resolve<ICloudSaveTransport>();
                CloudRace race = null;
                if (ctx.IsDevelopmentBuild)
                {
                    var owner = new PlayerSessionService();
                    owner.SignIn(new PlatformScope("com.studio.caslab", "scratch",
                        PlayerId.Parse("race_" + Guid.NewGuid().ToString("N"))), true);
                    var client = DevelopmentClient(r);
                    ICloudSaveTransport channel = client == null ? transport :
                        new HCGF.Online.CloudSave.HttpCloudSaveTransport(client);
                    race = new CloudRace(owner, new HCGF.Online.CloudSave.CloudSaveSyncService(channel, owner),
                        new HCGF.Online.CloudSave.CloudSaveSyncService(channel, owner),
                        channel is HCGF.Online.CloudSave.HttpCloudSaveTransport);
                }
                Func<string> checkHost = null;
                if (ctx.IsDevelopmentBuild)
                {
                    var host = r.Resolve<ISaveBucketStore>();
                    checkHost = () =>
                    {
                        using var owner = new PlayerSessionService();
                        owner.SignIn(new PlatformScope("com.studio.savelab", "probe", PlayerId.Parse("slots_v1")), true);
                        return SaveLab.CheckHost(host, model =>
                            new ShardedSaveService(host, owner, new ISaveableModel[] { model }));
                    };
                }
                return new SaveLab(labSession, new PlayerSessionService(), () => new InMemoryBucketStore(),
                    (store, models, migrations) => new ShardedSaveService(store, labSession, models, migrations),
                    (destination, store, save) => new HCGF.Online.CloudSave.GuestAccountMigrationService(
                        transport, destination, store, save),
                    ctx.IsDevelopmentBuild ? transport : null,
                    transport is HCGF.Online.CloudSave.HttpCloudSaveTransport ? "BFF" : "Sim", race, checkHost);
            });
            registrar.RegisterFactory<IEventLab>(r => new EventLab(ctx.IsDevelopmentBuild ? r.Resolve<ISaveBucketStore>() : null,
                () => new LocalConsentService(new ConsentPrefsModel()),
                new HCGF.Runtime.Diagnostics.OperationTracer(new HCGF.Kernel.Time.ManualClock(1700000000000L), 8),
                lab => new HCGF.Monetization.Core.Revenue.RevenueAttributionBridge(lab.Consent,
                    new IAttributionProvider[] { new EventLab.Attribution(lab, true), new EventLab.Attribution(lab, false) }),
                lab => new AnalyticsPipelineService(new IAnalyticsSink[] { new EventLab.First(lab), new EventLab.Second(lab) },
                    lab.Consent, offlineBufferCapacity: 8, eventFilter: name => name != "retired",
                    optionalPersistStore: lab.Store, persistScopeId: lab.Scope, eventBus: lab.Bus)));
            registrar.RegisterFactory<SummitPanel>(r => new SummitPanel(() => CreateExpedition(r, ctx.IsDevelopmentBuild)));
            registrar.RegisterFactory<IOrderLab>(r =>
            {
                var port = _developmentBffPort;
                if (port == 0 && Application.isEditor &&
                    ushort.TryParse(Environment.GetEnvironmentVariable("HCGF_TEST_BFF_PORT"), out var testPort)) port = testPort;
                if (!ctx.IsDevelopmentBuild || port <= 0 || port > ushort.MaxValue) return new OrderLab(null);
                // The automated restart test must never consume a previous manual save.
                ISaveBucketStore host = Application.isEditor && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HCGF_TEST_REFUND_MARKER"))
                    ? new FileBucketStore(System.IO.Path.Combine(Application.dataPath, "..", "Library", "OrbitGrantLab"))
                    : r.Resolve<ISaveBucketStore>();
                var origin = _developmentBffPort == 0 ? DevelopmentBff.EditorOrigin(port) : DevelopmentBff.Origin(port, _developmentBffHttps);
                var key = "resume_" + r.Resolve<IPlatformService>().Kind + (origin.StartsWith("https://", StringComparison.Ordinal) ? "_tls_" : "_") + port;
                return new OrderLab(() => CreateOrderRun(origin), (boot, ct) => ResumeGrantAsync(origin, host, key, boot, ct));
            });
            registrar.RegisterFactory<IAdLab>(r =>
            {
                Func<HCGF.Contracts.Debug.ISimulationFaultSource, IAdMediationProvider> factory = null;
                if (ctx.IsDevelopmentBuild) r.TryResolve(out factory);
                return factory == null ? new AdLab(null) : new AdLab(() => CreateAdRun(factory));
            });
            registrar.RegisterFactory<BootTimings>(r => new BootTimings(r.Resolve<HCGF.Kernel.Time.IClock>()));
            registrar.RegisterFactory<IDebugLab>(r =>
            {
                if (!ctx.IsDevelopmentBuild) return new DebugLab(null, null, null);
                if (!r.TryResolve<HCGF.Debug.DebugCommandRegistry>(out var commands))
                    return new DebugLab(null, null, null, modules: r.Resolve<IModuleReadinessRegistry>(), boot: r.Resolve<BootTimings>());
                var gameClock = r.Resolve<ITrustedClock>();
                var bff = DevelopmentClient(r);
                return new DebugLab(commands, new HCGF.Debug.RuntimeSimulationFaultSource(),
                    (wall, faults) => new HCGF.Runtime.Time.TrustedClockService(wall, faultSource: faults),
                    bff, gameClock, r.Resolve<IModuleReadinessRegistry>(), r.Resolve<BootTimings>(),
                    new InputWindowLab(settings, ctx.ActivePlatform));
            });
            registrar.RegisterFactory<OrbitMergeUseCase>(r =>
            {
                var pipeline = r.Resolve<AnalyticsPipelineService>();
                var memory = new MemoryUseCase(r.Resolve<IHapticsService>());
                var lights = new LightsUseCase(r.Resolve<IHapticsService>());
                return new OrbitMergeUseCase(
                    r.Resolve<OrbitMergeSaveModel>(),
                    r.Resolve<OrbitPreferences>(),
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
                    r.Resolve<IHapticsService>(),
                    new MoveHistory(),
                    new SnakeBody(),
                    () => r.Resolve<ISaveLab>(),
                    new Lazy<IVaultLab>(() => r.Resolve<IVaultLab>(), false),
                    new DevicePanel(r.Resolve<IPlatformService>(), r.Resolve<IGameRecorderService>(), r.Resolve<ISidebarService>()),
                    r.Resolve<TrailStage>(), r.Resolve<IMemoryPressureService>(),
                    () => new ForgeTurn(),
                    new BeaconSession(r.Resolve<ITimerService>()),
                    r.Resolve<IEventBus>(),
                    r.Resolve<LiveOpsPanel>(),
                    r.Resolve<SoundPanel>(),
                    r.Resolve<ConfigPanel>(),
                    r.Resolve<IAnalyticsService>(),
                    offline => pipeline.IsOnline = !offline,
                    () => monitor.Redacted,
                    msg => Debug.Log($"[Toast] {msg}"),
                    new Lazy<IDebugLab>(() => r.Resolve<IDebugLab>(), false),
                    new Lazy<IAdLab>(() => r.Resolve<IAdLab>(), false),
                    new Lazy<IOrderLab>(() => r.Resolve<IOrderLab>(), false),
                    new Lazy<SummitPanel>(() => r.Resolve<SummitPanel>(), false),
                    new Lazy<IEventLab>(() => r.Resolve<IEventLab>(), false),
                    new Lazy<ISessionLab>(() => r.Resolve<ISessionLab>(), false),
                    new Lazy<IRailLab>(() => r.Resolve<IRailLab>(), false),
                    () => new DuelUseCase(),
                    mode => mode switch
                    {
                        Game.Core.BoardMode.Memory => memory,
                        Game.Core.BoardMode.Lights => lights.Open(),
                        Game.Core.BoardMode.Prism => new PrismUseCase(r.Resolve<IHapticsService>()),
                        Game.Core.BoardMode.Pulse => new PulseUseCase(r.Resolve<IHapticsService>()),
                        _ => throw new ArgumentOutOfRangeException(nameof(mode))
                    });
            });
            registrar.RegisterFactory<OrbitMergeHudPresenter>(r =>
            {
                var ui = r.Resolve<IUIService>();
                return new OrbitMergeHudPresenter(r.Resolve<OrbitMergeUseCase>(),
                    new GuideTour(r.Resolve<IPopupQueue>(), ui), new DuelPresenter(), new StagePresenter(),
                    ct => ui.OpenAsync<SampleMenuPresenter>(ct).Forget(), ui);
            });

            if (_hudView != null) builder.RegisterInstance(_hudView);
            if (_uiRoot != null) builder.RegisterInstance(_uiRoot);

            builder.Register<OrbitMergeBootEntry>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
        }
    }

    public sealed class OrbitMergeBootEntry : IStartable, IDisposable
    {
        private readonly IPlayerSession _session;
        private readonly IPlatformService _platform;
        private readonly ISaveService _save;
        private readonly IConfigService _config;
        private readonly ILocalizationService _loc;
        private readonly UIService _ui;
        private readonly ExpeditionUseCase _expedition;
        private readonly OrbitMergeUseCase _useCase;
        private readonly IOrderLab _orders;
        public bool GrantCheckFinished { get; private set; }
        private readonly OrbitMergeHudPresenter _hudPresenter;
        private readonly StagedBootPipeline _pipeline;
        private readonly BootTimings _timings;
        private readonly CapabilityReadinessService _readiness;
        private readonly IConsentService _consent;
        private readonly OrbitMergeHudViewBehaviour _hudView;
        private readonly UIRoot _uiRoot;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public bool FirstInteractiveReached { get; private set; }
        public bool CommercialReadyReached => _pipeline.CommercialReadyReached;

        [HCGF.Contracts.Modules.Preserve]
        public OrbitMergeBootEntry(
            IPlayerSession session,
            IPlatformService platform,
            ISaveService save,
            IConfigService config,
            ILocalizationService loc,
            UIService ui,
            OrbitMergeUseCase useCase,
            ExpeditionUseCase expedition,
            IOrderLab orders,
            OrbitMergeHudPresenter hudPresenter,
            StagedBootPipeline pipeline,
            BootTimings timings,
            CapabilityReadinessService readiness,
            IConsentService consent,
            OrbitMergeHudViewBehaviour hudView = null,
            UIRoot uiRoot = null)
        {
            _session = session;
            _platform = platform;
            _save = save;
            _config = config;
            _loc = loc;
            _ui = ui;
            _useCase = useCase;
            _expedition = expedition;
            _orders = orders;
            _hudPresenter = hudPresenter;
            _pipeline = pipeline;
            _timings = timings;
            _readiness = readiness;
            _consent = consent;
            _hudView = hudView;
            _uiRoot = uiRoot;
        }

        public void Start() => BootAsync(_cts.Token).Forget();

        private async UniTaskVoid BootAsync(CancellationToken ct)
        {
            try
            {
                _timings.Begin();
                _readiness.SeedFromBootstrap(HcgfGeneratedBootstrap.RegisteredModuleIds,
                    HcgfGeneratedBootstrap.DeactivatedModuleIds);
                Func<bool> adsAllowed = () => _consent.AllowsThirdPartySdks;
                foreach (var binding in HcgfGeneratedBootstrap.ProvidedCapabilities)
                    _readiness.BindCapability(binding.Capability, binding.ModuleId,
                        binding.ModuleId == "hcgf.monetization.ads" ? adsAllowed : null);

                await _platform.InitializeAsync(ct);
                _timings.Platform();
                Debug.Log($"[OrbitMerge] Platform ready: {_platform.Kind}");
                await _config.LoadAllAsync(ct);
                _timings.Config();

                if (_session is PlayerSessionService ps)
                    ps.SignIn(new PlatformScope("com.studio.orbitmerge", "app", PlayerId.Parse("flagship_p1")), isAuthenticated: true);
                _save.LoadForCurrentSession();

                await _pipeline.RunStage0Async(_ => UniTask.CompletedTask, ct);
                EnableStage(commercial: false);

                if (_uiRoot != null) _ui.BindUnityHost(_uiRoot);
                if (_hudView != null)
                {
                    var safeArea = _hudView.GetComponentInParent<SafeAreaFitter>();
                    if (safeArea != null) safeArea.Bind(_platform);
                    _hudPresenter.AttachView(_hudView);
                }
                _ui.RegisterFactory(() => _hudPresenter);
                _ui.RegisterFactory(() =>
                {
                    var expedition = new ExpeditionPresenter(_expedition, _useCase.WatchRewardedDoubleCoinsAsync,
                        _useCase.RefreshWallet, () =>
                    {
                        if (_ui.Close<ExpeditionPresenter>()) _ui.OpenAsync<SampleMenuPresenter>(ct).Forget();
                    });
                    if (_uiRoot != null) expedition.AttachView(new ExpeditionView(_uiRoot.GetLayerRoot(UILayer.Popup)));
                    return expedition;
                });
                _ui.RegisterFactory(() =>
                {
                    var menu = new SampleMenuPresenter(_ui, _useCase.NavigateToSample, () =>
                    {
                        if (_ui.Close<SampleMenuPresenter>()) _ui.OpenAsync<ExpeditionPresenter>(ct).Forget();
                    });
                    if (_uiRoot != null) menu.AttachView(new SampleMenuView(_uiRoot.GetLayerRoot(UILayer.Popup)));
                    return menu;
                });
                _ui.RegisterFactory(() =>
                {
                    var guide = new GuidePresenter(_ui);
                    if (_hudView != null && _uiRoot != null)
                        guide.AttachView(_hudView.CreateGuide(_uiRoot.GetLayerRoot(UILayer.Popup)));
                    return guide;
                });

                _ui.RegisterFactory(() =>
                {
                    var privacy = new PrivacyChoicePresenter(_ui, _useCase);
                    if (_hudView != null && _uiRoot != null)
                        privacy.AttachView(_hudView.CreatePrivacyChoice(_uiRoot.GetLayerRoot(UILayer.Popup)));
                    return privacy;
                });

                _useCase.HydrateFromSave();
                await _ui.OpenAsync<OrbitMergeHudPresenter>(ct);
                FirstInteractiveReached = true;
                _timings.Hud();

                await _pipeline.RunBackgroundAndCommercialStagesAsync(ct);
                if (!ct.IsCancellationRequested && _pipeline.CommercialReadyReached)
                {
                    EnableStage(commercial: true);
                    _timings.Commercial();
                    await _orders.RecoverOnBootAsync(ct);
                    if (!ct.IsCancellationRequested) GrantCheckFinished = true;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void EnableStage(bool commercial)
        {
            foreach (var id in _readiness.GetRegisteredModuleIds())
            {
                if (id.StartsWith("hcgf.monetization.", StringComparison.Ordinal) == commercial &&
                    _readiness.GetModuleState(id) == ModuleLifecycleState.Registered)
                    _readiness.SetModuleState(id, ModuleLifecycleState.Ready);
            }
            _readiness.MarkAllReadyEnabled();
        }

        public void Dispose()
        {
            _cts.Cancel();
            _cts.Dispose();
        }
    }
    internal sealed class SnakeBody : Game.Core.ISnakeBody
    {
        private sealed class Segment { public int Cell; }
        private readonly BoundedObjectPool<Segment> _pool = new BoundedObjectPool<Segment>(
            7, () => new Segment(), onReturn: segment => segment.Cell = -1);
        private readonly PoolHandle<Segment>[] _segments = new PoolHandle<Segment>[16];
        private int _tail;
        public int Length => _pool.ActiveCount;
        public int Reused { get; private set; }
        public int this[int index] => _segments[(_tail + index) % 16].Item.Cell;

        public void Append(int cell)
        {
            int next = (_tail + Length) % 16;
            if (_pool.IdleCount > 0) Reused++;
            var segment = _pool.Rent();
            segment.Item.Cell = cell;
            _segments[next] = segment;
        }

        public void DropTail()
        {
            if (!_pool.Return(_segments[_tail])) throw new InvalidOperationException("Stale snake segment");
            _segments[_tail] = default;
            _tail = (_tail + 1) % 16;
        }

        public void Clear()
        {
            while (Length > 0) DropTail();
            _pool.TrimIdle(2);
            Reused = 0;
        }
    }

    internal sealed class MoveHistory : Game.Core.IMoveHistory
    {
        private readonly CommandHistory _commands = new CommandHistory(64);
        public bool CanUndo => _commands.CanUndo;
        public bool CanRedo => _commands.CanRedo;
        public void Record(Action apply, Action revert) => _commands.Execute(new Move(apply, revert));
        public bool Undo() => _commands.Undo();
        public bool Redo() => _commands.Redo();
        public void Clear() => _commands.Clear();

        private sealed class Move : IUndoableCommand
        {
            private readonly Action _apply, _revert;
            public Move(Action apply, Action revert) { _apply = apply; _revert = revert; }
            public void Execute() => _apply();
            public void Undo() => _revert();
        }
    }
}
