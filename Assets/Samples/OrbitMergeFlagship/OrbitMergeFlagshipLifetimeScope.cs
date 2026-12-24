#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Audio;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Commerce.Simulation;
using HCGF.Config;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Audio;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Debug;
using HCGF.Feedback;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Time;
using HCGF.Kit.CheckIn;
using HCGF.Kit.Economy;
using HCGF.Kit.Quest;
using HCGF.Runtime.Assets;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.UI;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace HCGF.Samples.OrbitMergeFlagship
{
    public sealed class FlagshipLevelRow
    {
        public int Level { get; }
        public int TargetScore { get; }
        public long RewardCoins { get; }
        public FlagshipLevelRow(int level, int targetScore, long rewardCoins)
        {
            Level = level;
            TargetScore = targetScore;
            RewardCoins = rewardCoins;
        }
    }

    public sealed class FlagshipLevelConfigTable
    {
        public IReadOnlyList<FlagshipLevelRow> Rows { get; }
        public FlagshipLevelConfigTable(IReadOnlyList<FlagshipLevelRow> rows) => Rows = rows ?? Array.Empty<FlagshipLevelRow>();
        public FlagshipLevelRow GetLevel(int level)
        {
            for (var i = 0; i < Rows.Count; i++)
                if (Rows[i].Level == level) return Rows[i];
            return Rows.Count > 0 ? Rows[Rows.Count - 1] : new FlagshipLevelRow(level, level * 20, 50);
        }
    }

    /// <summary>
    /// Single VContainer Composition Root for OrbitMergeFlagship (Ch 20.1 / Ch 5.1).
    /// Eliminates manual service construction inside OrbitMergeFlagshipRunner.
    /// </summary>
    public sealed class OrbitMergeFlagshipLifetimeScope : LifetimeScope
    {
        [SerializeField] private OrbitMergeFlagshipRunner _runner;

        private const string EmbeddedLevelsJson =
            "[ { \"Level\": 1, \"TargetScore\": 20, \"RewardCoins\": 80 }, " +
            "{ \"Level\": 2, \"TargetScore\": 60, \"RewardCoins\": 150 }, " +
            "{ \"Level\": 3, \"TargetScore\": 120, \"RewardCoins\": 300 } ]";

        protected override void Configure(IContainerBuilder builder)
        {
            var clock = new ManualClock(86_400_000L * 20, 10_000L);
            var bus = new StructEventBus();
            var scopes = new LifecycleScopeRegistry();
            var session = new PlayerSessionService();
            var store = new InMemoryBucketStore();
            var faults = new RuntimeSimulationFaultSource();
            var tracer = new OperationTracer(clock);

            var claims = new LocalClaimLedgerModel();
            var pendingGrants = new CommercialPendingGrantsModel();
            var quotes = new FrozenQuoteLedgerModel();
            var adPolicyState = new AdPolicyStateModel();
            var entitlements = new EntitlementLedgerModel();
            var orders = new PendingOrderLedgerModel();
            var inventory = new DualLedgerInventoryModel();
            var checkInModel = new CheckInSaveModel();
            var questModel = new QuestSaveModel();
            var audioPrefs = new AudioPrefsModel();

            inventory.ConfigureOfflineRegen(new RegenResourceConfig("energy", 30, 60_000));
            session.SignIn(new PlatformScope("com.studio.orbitmerge", "app", PlayerId.Parse("flagship_p1")), true);

            var save = new ShardedSaveService(store, session, new ISaveableModel[]
            {
                claims, pendingGrants, quotes, adPolicyState, entitlements, orders, inventory, checkInModel, questModel, audioPrefs
            }, null, bus, tracer, faults);
            save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(inventory, clock);
            var reconciler = new TwoPhaseCommercialReconciler(save, pendingGrants, claims, fulfill);
            var adProvider = new DevSimAdMediationProvider(faults);
            var purchaseChannel = new DevSimPurchaseChannel(faults);
            var bffClient = new DevSimBffPurchaseClient(faults);
            var cloudTransport = new DevSimCloudSaveTransport(faults);

            var ads = new CommercialAdService(adProvider, save, claims, quotes, entitlements,
                clock: clock, eventBus: bus, tracer: tracer, fulfillment: fulfill, faults: faults,
                policyState: adPolicyState, scopes: scopes);
            ads.TutorialCompleted = true;
            ads.CurrentPlayerLevel = 5;

            var purchases = new CommercialPurchaseService(purchaseChannel, bffClient, session, save,
                orders, entitlements, reconciler, tracer: tracer, faults: faults, scopes: scopes);
            var cloud = new CloudSyncService(cloudTransport, session, faults, store);
            var checkIn = new CheckInService(checkInModel, save, claims, clock, fulfill);
            var quests = new QuestService(questModel, save, claims, fulfill, clock);
            var audio = new AudioService(audioPrefs, save, clock, null, bus);
            var assets = new LocalAssetService();
            var uiService = new UIService(assets, tracer);

            var loc = new LocalizationService(bus);
            loc.RegisterLanguageTable("en", new Dictionary<string, string>
            {
                { "title", "Orbit Merge — HCGF Ultra Flagship" },
                { "checkin", "Daily Check-In" },
                { "quest", "Claim Merge Quest" },
                { "rv", "Rewarded Ad (2x Coins)" },
                { "inter", "Interstitial Ad (Trace)" },
                { "iap", "Buy NoAds IAP (+100 Gems)" },
                { "regen", "Offline Energy +3m" },
                { "cloud", "Cloud Save CAS" },
                { "lang", "Switch EN / 中文" }
            });
            loc.RegisterLanguageTable("zh-CN", new Dictionary<string, string>
            {
                { "title", "轨道合成 — HCGF Ultra 旗舰样板" },
                { "checkin", "每日签到" },
                { "quest", "领取合成任务" },
                { "rv", "激励广告 (2倍金币)" },
                { "inter", "插屏广告 (决策栈)" },
                { "iap", "购买免广告礼包 (+100钻)" },
                { "regen", "离线体力 +3分钟" },
                { "cloud", "云存档 CAS 同步" },
                { "lang", "切换 EN / 中文" }
            });
            loc.SetLanguage("en");

            var levelLoader = new JsonConfigTableLoader<FlagshipLevelConfigTable>(
                _ => UniTask.FromResult(EmbeddedLevelsJson),
                ParseLevelTable);
            var configService = new ConfigService(new IConfigTableLoader[] { levelLoader });
            configService.LoadAllAsync(CancellationToken.None).GetAwaiter().GetResult();

            var redDots = new RedDotService();
            var popups = new PopupQueueService();
            var toasts = new ToastService();
            var flyingRewards = new FlyingRewardService();
            var gmCommands = new DebugCommandRegistry();

            builder.RegisterInstance(clock).AsSelf().As<IClock>();
            builder.RegisterInstance(bus).AsSelf().As<IEventBus>();
            builder.RegisterInstance(scopes);
            builder.RegisterInstance(session).AsSelf().As<IPlayerSession>();
            builder.RegisterInstance(store).AsSelf().As<ISaveBucketStore>();
            builder.RegisterInstance(save).AsSelf().As<ISaveService>();
            builder.RegisterInstance(claims).AsSelf().As<ILocalClaimLedger>();
            builder.RegisterInstance(quotes);
            builder.RegisterInstance(entitlements);
            builder.RegisterInstance(orders);
            builder.RegisterInstance(inventory);
            builder.RegisterInstance(faults).AsSelf().As<ISimulationFaultSource>();
            builder.RegisterInstance(ads).AsSelf().As<IAdService>().As<ICommercialAdService>();
            builder.RegisterInstance(purchases).AsSelf().As<IPurchaseService>();
            builder.RegisterInstance(cloud);
            builder.RegisterInstance(checkIn);
            builder.RegisterInstance(quests);
            builder.RegisterInstance(loc).AsSelf().As<ILocalizationService>();
            builder.RegisterInstance(configService).AsSelf().As<IConfigService>();
            builder.RegisterInstance(assets).AsSelf().As<IAssetService>();
            builder.RegisterInstance(uiService).AsSelf().As<IUIService>();
            builder.RegisterInstance(redDots).AsSelf().As<IRedDotService>();
            builder.RegisterInstance(popups).AsSelf();
            builder.RegisterInstance(toasts).AsSelf().As<IToastService>();
            builder.RegisterInstance(flyingRewards).AsSelf().As<IFlyingRewardService>();
            builder.RegisterInstance(audio).AsSelf().As<IAudioService>();
            builder.RegisterInstance(tracer).AsSelf().As<IOperationTracer>();
            builder.RegisterInstance(gmCommands);

            var runner = _runner != null ? _runner : GetComponent<OrbitMergeFlagshipRunner>();
            if (runner != null) builder.RegisterComponent(runner);
        }

        private static FlagshipLevelConfigTable ParseLevelTable(string json)
        {
            var rows = new List<FlagshipLevelRow>();
            var matches = System.Text.RegularExpressions.Regex.Matches(
                json,
                @"""Level""\s*:\s*(\d+)\s*,\s*""TargetScore""\s*:\s*(\d+)\s*,\s*""RewardCoins""\s*:\s*(\d+)");
            foreach (System.Text.RegularExpressions.Match m in matches)
                rows.Add(new FlagshipLevelRow(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), long.Parse(m.Groups[3].Value)));
            return new FlagshipLevelConfigTable(rows);
        }
    }
}
#endif
