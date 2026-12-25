using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Config;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Debug;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Kit.CheckIn;
using HCGF.Kit.Economy;
using HCGF.Kit.Grid;
using HCGF.Kit.Quest;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.UI;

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
    /// Single unified pure-C# Flagship Commercial Hybrid-Casual Session used identically by
    /// both Pure .NET L1-L6 tests and Unity VContainer OrbitMergeFlagshipRunner (zero duplicate logic).
    /// Covers all 13 reference capabilities: Hub/RedDot/Popup, Grid2D Merge Board, Sharded Save,
    /// Dual-Ledger Economy & Offline Energy Regen, Daily Check-In, Quests, FrozenQuote Rewarded Ads,
    /// Interstitial + AdDecisionTrace, Dual-Protocol IAP, Permanent Entitlements (no_ads),
    /// Cloud Save CAS, Config & Localization, and Two-Phase Recovery + GM Commands.
    /// </summary>
    public sealed class OrbitMergeFlagshipSession : IDisposable
    {
        private const string EmbeddedLevelsJson =
            "[ { \"Level\": 1, \"TargetScore\": 20, \"RewardCoins\": 80 }, " +
            "{ \"Level\": 2, \"TargetScore\": 60, \"RewardCoins\": 150 }, " +
            "{ \"Level\": 3, \"TargetScore\": 120, \"RewardCoins\": 300 } ]";

        public ManualClock Clock { get; } = new ManualClock(86_400_000L * 20, 10_000L);
        public StructEventBus EventBus { get; } = new StructEventBus();
        public LifecycleScopeRegistry Scopes { get; } = new LifecycleScopeRegistry();
        public PlayerSessionService Session { get; }
        public InMemoryBucketStore Store { get; } = new InMemoryBucketStore();
        public RuntimeSimulationFaultSource FaultSource { get; }
        public LocalClaimLedgerModel Claims { get; } = new LocalClaimLedgerModel();
        public CommercialPendingGrantsModel PendingGrants { get; } = new CommercialPendingGrantsModel();
        public FrozenQuoteLedgerModel Quotes { get; } = new FrozenQuoteLedgerModel();
        public AdPolicyStateModel AdPolicyState { get; } = new AdPolicyStateModel();
        public EntitlementLedgerModel Entitlements { get; } = new EntitlementLedgerModel();
        public PendingOrderLedgerModel Orders { get; } = new PendingOrderLedgerModel();
        public DualLedgerInventoryModel Inventory { get; } = new DualLedgerInventoryModel();
        public CheckInSaveModel CheckInModel { get; } = new CheckInSaveModel();
        public QuestSaveModel QuestModel { get; } = new QuestSaveModel();
        public Grid2D<int> Board { get; } = new Grid2D<int>(4, 4);
        public RedDotService RedDots { get; } = new RedDotService();
        public PopupQueueService Popups { get; } = new PopupQueueService();
        public LocalizationService Localization { get; }
        public ConfigService Config { get; }
        public OperationTracer Tracer { get; }
        public DebugCommandRegistry GmCommands { get; } = new DebugCommandRegistry();
        public ShardedSaveService Save { get; }
        public TwoPhaseCommercialReconciler Reconciler { get; }
        public CommercialAdService Ads { get; }
        public CommercialPurchaseService Purchases { get; }
        public CloudSyncService Cloud { get; }
        public CheckInService CheckIn { get; }
        public QuestService Quests { get; }

        public int BoardScore { get; private set; }
        public int CurrentLevel { get; private set; } = 1;
        public int HeroUpgradeLevel { get; private set; } = 1;
        public string LastStatusMessage { get; private set; } = "Ready";

        public OrbitMergeFlagshipSession(
            IAdMediationProvider adProvider,
            IPurchaseChannel purchaseChannel,
            IBffPurchaseClient bff,
            ICloudSaveTransport cloudTransport,
            RuntimeSimulationFaultSource faults = null,
            IEnumerable<ISaveableModel> extraModels = null)
        {
            FaultSource = faults ?? new RuntimeSimulationFaultSource();
            Session = new PlayerSessionService(Scopes);
            Tracer = new OperationTracer(Clock);

            Localization = new LocalizationService(EventBus);
            Localization.RegisterLanguageTable("en", new Dictionary<string, string>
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
            Localization.RegisterLanguageTable("zh-CN", new Dictionary<string, string>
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
            Localization.SetLanguage("en");

            var levelLoader = new JsonConfigTableLoader<FlagshipLevelConfigTable>(
                _ => UniTask.FromResult(EmbeddedLevelsJson),
                ParseLevelTable);
            Config = new ConfigService(new IConfigTableLoader[] { levelLoader });
            Config.LoadAllAsync(CancellationToken.None).GetAwaiter().GetResult();

            Inventory.ConfigureOfflineRegen(new RegenResourceConfig("energy", 30, 60_000));
            Session.SignIn(new PlatformScope("com.studio.orbitmerge", "app", PlayerId.Parse("flagship_p1")), true);

            var allModels = new List<ISaveableModel>
            {
                Claims, PendingGrants, Quotes, AdPolicyState, Entitlements, Orders, Inventory, CheckInModel, QuestModel
            };
            if (extraModels != null) allModels.AddRange(extraModels);

            Save = new ShardedSaveService(Store, Session, allModels, new ISaveMigrator[]
            {
                new PendingOrderV1ToV2Migrator(),
                new CheckInV1ToV2Migrator(),
                new QuestV1ToV2Migrator()
            }, EventBus, Tracer, FaultSource);
            Save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(Inventory, Clock);
            Reconciler = new TwoPhaseCommercialReconciler(Save, PendingGrants, Claims, fulfill);
            Ads = new CommercialAdService(adProvider, Save, Claims, Quotes, Entitlements,
                clock: Clock, eventBus: EventBus, tracer: Tracer, fulfillment: fulfill,
                faults: FaultSource, policyState: AdPolicyState, scopes: Scopes, session: Session);
            Ads.TutorialCompleted = true;
            Ads.CurrentPlayerLevel = 5;

            Purchases = new CommercialPurchaseService(purchaseChannel, bff, Session, Save, Orders, Entitlements,
                Reconciler, tracer: Tracer, faults: FaultSource, scopes: Scopes);
            Cloud = new CloudSyncService(cloudTransport, Session, FaultSource, Store);
            CheckIn = new CheckInService(CheckInModel, Save, Claims, Clock, fulfill);
            Quests = new QuestService(QuestModel, Save, Claims, fulfill, Clock);

            // Seed initial merge pair in Grid2D
            Board.Set(0, 0, 1);
            Board.Set(1, 0, 1);
            RedDots.SetCount("home/checkin", CheckIn.CanClaimToday() ? 1 : 0);

            GmCommands.Register("Flagship", "GrantDebugCoins", () =>
            {
                using (var b = Save.BeginBatch(SaveBucket.HotProgress))
                {
                    Inventory.Grant(b, "coins", 1000, false, "gm", OperationId.Compose("gm", Guid.NewGuid().ToString("N")), Clock.UtcNowMilliseconds);
                    Save.Commit(b);
                }
                LastStatusMessage = "GM +1000 Coins";
            });
        }

        public int GetCell(int idx) => idx >= 0 && idx < 16 ? Board.Get(idx % 4, idx / 4) : 0;
        public void SetCell(int idx, int val) { if (idx >= 0 && idx < 16) Board.Set(idx % 4, idx / 4, val); }

        public bool TryMergeCells(int from, int to)
        {
            if (from < 0 || from >= 16 || to < 0 || to >= 16 || from == to) return false;
            var fromVal = GetCell(from);
            var toVal = GetCell(to);
            if (fromVal <= 0 || fromVal != toVal) return false;

            var nextTier = toVal + 1;
            SetCell(to, nextTier);
            SetCell(from, 0);
            BoardScore += nextTier * 10 * HeroUpgradeLevel;
            Quests.AddProgress("merge_1", 1);

            var lvlRow = Config.Get<FlagshipLevelConfigTable>().GetLevel(CurrentLevel);
            if (BoardScore >= lvlRow.TargetScore)
            {
                var op = OperationId.Compose("lvl", CurrentLevel.ToString(CultureInfo.InvariantCulture));
                using (var b = Save.BeginBatch(SaveBucket.HotProgress))
                {
                    Inventory.Grant(b, "coins", lvlRow.RewardCoins, false, "level_clear:" + CurrentLevel, op, Clock.UtcNowMilliseconds);
                    Save.Commit(b);
                }
                CurrentLevel++;
                LastStatusMessage = $"Level Clear! +{lvlRow.RewardCoins} Coins -> Lv.{CurrentLevel}";
                return true;
            }

            LastStatusMessage = $"Merged -> Tier {nextTier} (Score={BoardScore})";
            return true;
        }

        public OperationResult TryUpgradeHero()
        {
            var cost = HeroUpgradeLevel * 50L;
            using (var b = Save.BeginBatch(SaveBucket.HotProgress))
            {
                var ok = Inventory.TrySpendBundle(
                    b,
                    new[] { new ItemAmount("coins", cost) },
                    SpendOrder.FreeFirst,
                    "hero_upgrade:" + HeroUpgradeLevel,
                    OperationId.Compose("upg", HeroUpgradeLevel.ToString(CultureInfo.InvariantCulture)),
                    Clock.UtcNowMilliseconds);
                if (!ok)
                {
                    LastStatusMessage = $"Need {cost} Coins to upgrade";
                    return OperationResult.Rejected(new ErrorCode("insufficient_coins"));
                }
                var commit = Save.Commit(b);
                if (!commit.Succeeded) return commit.ToOperationResult();
            }
            HeroUpgradeLevel++;
            LastStatusMessage = $"Hero upgraded to Lv.{HeroUpgradeLevel}!";
            return OperationResult.Completed();
        }

        public bool SpawnPiece()
        {
            for (var i = 0; i < 16; i++)
            {
                if (GetCell(i) == 0)
                {
                    SetCell(i, 1);
                    LastStatusMessage = $"Spawned Tier 1 at cell {i}";
                    return true;
                }
            }
            LastStatusMessage = "Board full!";
            return false;
        }

        public OperationResult TriggerDailyCheckIn()
        {
            var res = CheckIn.ClaimToday(RewardSpec.Local("coins", 100), OperationId.Compose("ci", "day1"));
            RedDots.SetCount("home/checkin", CheckIn.CanClaimToday() ? 1 : 0);
            LastStatusMessage = res.Succeeded ? "Daily Check-In claimed (+100 Coins)" : "Daily Check-In already claimed today";
            return res;
        }

        public OperationResult TriggerClaimQuest()
        {
            var res = Quests.Claim("merge_1", 1, RewardSpec.Local("coins", 50), OperationId.Compose("q", "merge1"));
            LastStatusMessage = res.Succeeded ? "Quest claimed (+50 Coins)" : $"Quest not ready ({res.Reason})";
            return res;
        }

        public async UniTask<OperationResult> TriggerRewardedAdAsync()
        {
            var op = OperationId.Compose("rv", Guid.NewGuid().ToString("N").Substring(0, 8));
            var res = await Ads.ShowQuotedRewardedAsync("rv_double", op, "coins", 100, 200);
            LastStatusMessage = res.Succeeded ? "Rewarded Ad fulfilled (+200 Coins via FrozenQuote)" : $"Rewarded Ad: {res.Status} ({res.Reason})";
            return res;
        }

        public async UniTask<OperationResult> TriggerInterstitialAsync(bool advanceCooldown = false)
        {
            if (advanceCooldown) Clock.AdvanceMilliseconds(65_000);
            var trace = Ads.EvaluateInterstitial("level_end", "inter_1");
            if (!trace.Allowed)
            {
                var failedRule = trace.Steps.FirstOrDefault(s => !s.Passed);
                LastStatusMessage = $"Interstitial suppressed by {failedRule.RuleName} ({failedRule.Detail})";
                return OperationResult.Rejected(ErrorCode.PolicySuppressed, failedRule.RuleName);
            }
            var res = await Ads.TryShowInterstitialAsync("level_end", "inter_1");
            LastStatusMessage = res.Succeeded ? "Interstitial shown" : $"Interstitial: {res.Status}";
            return res;
        }

        public async UniTask<OperationResult> TriggerNoAdsIapAsync()
        {
            var res = await Purchases.PurchaseAsync("no_ads_pack");
            LastStatusMessage = res.Succeeded ? "IAP no_ads_pack purchased (+100 Paid Gems, NoAds Active)" : $"IAP: {res.Status} ({res.Reason})";
            return res;
        }

        public long TriggerOfflineRegen3Min()
        {
            using (var b = Save.BeginBatch(SaveBucket.HotProgress))
            {
                Inventory.SyncOfflineRegen(b, "energy", Clock.UtcNowMilliseconds);
                Clock.AdvanceMilliseconds(180_000);
                var gained = Inventory.SyncOfflineRegen(b, "energy", Clock.UtcNowMilliseconds);
                Save.Commit(b);
                LastStatusMessage = $"Offline Regen +3m -> +{gained} Energy (Total={Inventory.GetTotal("energy")})";
                return gained;
            }
        }

        public async UniTask<OperationResult<long>> TriggerCloudSaveCasAsync()
        {
            var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"lv={CurrentLevel};score={BoardScore};coins={Inventory.GetTotal("coins")}"));
            var res = await Cloud.PushWithCasAsync(payload, CloudConflictStrategy.PreferLocalOverwrite);
            LastStatusMessage = res.Succeeded ? $"Cloud CAS synced (v{res.Value})" : $"Cloud CAS failed ({res.Reason})";
            return res;
        }

        public void ToggleLanguage()
        {
            Localization.SetLanguage(Localization.CurrentLanguage == "en" ? "zh-CN" : "en");
            LastStatusMessage = "Language: " + Localization.CurrentLanguage;
        }

        public void Dispose()
        {
            Ads.Dispose();
            Popups.Dispose();
            FaultSource.Dispose();
            Scopes.Dispose();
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
