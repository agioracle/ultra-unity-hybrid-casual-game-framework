#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Audio;
using HCGF.Commerce.Ads;
using HCGF.Commerce.Cloud;
using HCGF.Commerce.Purchases;
using HCGF.Config;
using HCGF.Contracts.Assets;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Debug;
using HCGF.Feedback;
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
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;

namespace HCGF.Samples.OrbitMergeFlagship
{
    public interface IOrbitMergeHudView : IWindowView
    {
        void RenderHud(string title, string stats, string status, bool checkInBadge);
    }

    public readonly struct OrbitMergeHudArgs
    {
        public string InitialStatus { get; }
        public OrbitMergeHudArgs(string status) => InitialStatus = status ?? "Ready";
    }

    public sealed class OrbitMergeHudPresenter : WindowPresenterBase<IOrbitMergeHudView, OrbitMergeHudArgs>
    {
        public override UILayer Layer => UILayer.Hud;
        public override bool CloseOnBack => false;

        protected override UniTask OnOpenAsync(OrbitMergeHudArgs args, CancellationToken ct)
        {
            View?.SetVisible(true);
            return UniTask.CompletedTask;
        }

        public void Render(string title, string stats, string status, bool checkInBadge)
            => View?.RenderHud(title, stats, status, checkInBadge);
    }

    /// <summary>
    /// Interactive playable Unity uGUI Flagship Sample injected strictly through OrbitMergeFlagshipLifetimeScope (VContainer DI).
    /// Exercises Passive MVP UIService, ConfigService, Grid2D merge board, Level Progression & Upgrade,
    /// CheckIn, Quest, Economy, FrozenQuote Ads, Dual-Protocol IAP, Cloud CAS, Localization, GM Overlay, and Studio Diagnostics.
    /// </summary>
    public sealed class OrbitMergeFlagshipRunner : MonoBehaviour, IOrbitMergeHudView
    {
        public ManualClock Clock { get; private set; }
        public StructEventBus EventBus { get; private set; }
        public LifecycleScopeRegistry Scopes { get; private set; }
        public PlayerSessionService Session { get; private set; }
        public ShardedSaveService Save { get; private set; }
        public EntitlementLedgerModel Entitlements { get; private set; }
        public DualLedgerInventoryModel Inventory { get; private set; }
        public RuntimeSimulationFaultSource FaultSource { get; private set; }
        public CommercialAdService Ads { get; private set; }
        public CommercialPurchaseService Purchases { get; private set; }
        public CloudSyncService Cloud { get; private set; }
        public CheckInService CheckIn { get; private set; }
        public QuestService Quests { get; private set; }
        public LocalizationService Localization { get; private set; }
        public IConfigService Config { get; private set; }
        public IAssetService Assets { get; private set; }
        public UIService Ui { get; private set; }
        public RedDotService RedDots { get; private set; }
        public PopupQueueService Popups { get; private set; }
        public ToastService Toasts { get; private set; }
        public FlyingRewardService FlyingRewards { get; private set; }
        public AudioService Audio { get; private set; }
        public OperationTracer Tracer { get; private set; }
        public DebugCommandRegistry GmCommands { get; private set; }

        public Grid2D<int> Board { get; } = new Grid2D<int>(4, 4);
        public int[] BoardCells { get; } = new int[16];
        public int BoardScore { get; private set; }
        public int CurrentLevel { get; private set; } = 1;
        public int HeroUpgradeLevel { get; private set; } = 1;
        public string LastStatusMessage { get; private set; } = "Ready";
        public bool IsInitialized { get; private set; }
        public OrbitMergeHudPresenter HudPresenter { get; private set; }

        private int _selectedCell = -1;
        private Text _titleLabel;
        private Text _hudLabel;
        private Text _statusLabel;
        private Text _checkInBadgeLabel;
        private readonly Button[] _cellButtons = new Button[16];
        private readonly Text[] _cellLabels = new Text[16];
        private IDisposable _redDotSub;
        private IDisposable _langSub;
        private Font _uiFont;

        [Inject]
        public void Construct(
            ManualClock clock,
            StructEventBus eventBus,
            LifecycleScopeRegistry scopes,
            PlayerSessionService session,
            ShardedSaveService save,
            EntitlementLedgerModel entitlements,
            DualLedgerInventoryModel inventory,
            RuntimeSimulationFaultSource faultSource,
            CommercialAdService ads,
            CommercialPurchaseService purchases,
            CloudSyncService cloud,
            CheckInService checkIn,
            QuestService quests,
            LocalizationService localization,
            IConfigService config,
            IAssetService assets,
            UIService ui,
            RedDotService redDots,
            PopupQueueService popups,
            ToastService toasts,
            FlyingRewardService flyingRewards,
            AudioService audio,
            OperationTracer tracer,
            DebugCommandRegistry gmCommands)
        {
            Clock = clock;
            EventBus = eventBus;
            Scopes = scopes;
            Session = session;
            Save = save;
            Entitlements = entitlements;
            Inventory = inventory;
            FaultSource = faultSource;
            Ads = ads;
            Purchases = purchases;
            Cloud = cloud;
            CheckIn = checkIn;
            Quests = quests;
            Localization = localization;
            Config = config;
            Assets = assets;
            Ui = ui;
            RedDots = redDots;
            Popups = popups;
            Toasts = toasts;
            FlyingRewards = flyingRewards;
            Audio = audio;
            Tracer = tracer;
            GmCommands = gmCommands;
        }

        private void Start()
        {
            InitializeFlagship();
        }

        public void InitializeFlagship()
        {
            if (IsInitialized || Save == null) return;

            GmCommands.Register("Flagship", "GrantDebugCoins", () =>
            {
                using (var b = Save.BeginBatch(SaveBucket.HotProgress))
                {
                    Inventory.Grant(b, "coins", 1000, false, "gm", OperationId.Compose("gm", Guid.NewGuid().ToString("N")), Clock.UtcNowMilliseconds);
                    Save.Commit(b);
                }
                Notify("GM +1000 Coins");
            });

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FaultSource.AttachToLiveDiagnosticsBridge();
            HcgfLiveDiagnosticsBridge.QueryOperationTraces = filter =>
            {
                var recent = Tracer.GetRecent();
                var list = new List<string>(recent.Count);
                for (var i = 0; i < recent.Count; i++)
                {
                    var e = recent[i];
                    if (!string.IsNullOrWhiteSpace(filter) &&
                        e.OperationId.IndexOf(filter.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    list.Add($"[{e.TimestampUtcMs}] {e.OperationId} | {e.Stage} ({e.Detail})");
                }
                return list;
            };
            HcgfLiveDiagnosticsBridge.QueryEconomyLedger = () =>
            {
                var count = Inventory.LedgerCount;
                var list = new List<string>(count);
                for (var i = 0; i < count; i++)
                {
                    var tx = Inventory.GetLedgerEntry(i);
                    list.Add($"[{tx.TimestampUtcMs}] {tx.ItemId} free={tx.DeltaFree:+#;-#;0} paid={tx.DeltaPaid:+#;-#;0} src={tx.Source} op={tx.OperationId}");
                }
                return list;
            };
#endif

            // Seed 2 starter merge pieces via Grid2D
            SetCell(0, 1);
            SetCell(1, 1);
            RedDots.SetCount("home/checkin", CheckIn.CanClaimToday() ? 1 : 0);

            BuildInteractiveCanvas();

            // Register & open Passive MVP HUD via UIService
            HudPresenter = new OrbitMergeHudPresenter();
            HudPresenter.AttachView(this);
            Ui.RegisterFactory(() => HudPresenter);
            Ui.OpenAsync<OrbitMergeHudPresenter, OrbitMergeHudArgs>(new OrbitMergeHudArgs(LastStatusMessage)).Forget();

            // Run startup commercial crash recovery (Pending quotes + Pending orders)
            Ads.RecoverPendingQuotes();
            Purchases.RecoverPendingAsync().Forget();

            IsInitialized = true;
            RefreshUi();
        }

        private void OnDestroy()
        {
            _redDotSub?.Dispose();
            _langSub?.Dispose();
            Ads?.Dispose();
            Audio?.Dispose();
            Popups?.Dispose();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FaultSource?.Dispose();
            HcgfLiveDiagnosticsBridge.Reset();
#endif
        }

        private void SetCell(int idx, int val)
        {
            BoardCells[idx] = val;
            Board.Set(idx % 4, idx / 4, val);
        }

        public bool TryMergeCells(int from, int to)
        {
            if (from < 0 || from >= 16 || to < 0 || to >= 16 || from == to) return false;
            if (BoardCells[from] <= 0 || BoardCells[from] != BoardCells[to]) return false;
            var nextTier = BoardCells[to] + 1;
            SetCell(to, nextTier);
            SetCell(from, 0);
            BoardScore += nextTier * 10 * HeroUpgradeLevel;
            Quests.AddProgress("merge_1", 1);
            Audio.PlaySfx("sfx/merge");

            // Check config-driven level completion!
            var levelTable = Config.Get<FlagshipLevelConfigTable>();
            var lvlRow = levelTable.GetLevel(CurrentLevel);
            if (BoardScore >= lvlRow.TargetScore)
            {
                var op = OperationId.Compose("lvl", CurrentLevel.ToString(CultureInfo.InvariantCulture));
                using (var b = Save.BeginBatch(SaveBucket.HotProgress))
                {
                    Inventory.Grant(b, "coins", lvlRow.RewardCoins, false, "level_clear:" + CurrentLevel, op, Clock.UtcNowMilliseconds);
                    Save.Commit(b);
                }
                CurrentLevel++;
                Notify($"Level Clear! +{lvlRow.RewardCoins} Coins -> Lv.{CurrentLevel}");
                return true;
            }

            Notify($"Merged -> Tier {nextTier} (Score={BoardScore})");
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
                    Notify($"Need {cost} Coins to upgrade");
                    return OperationResult.Rejected(new ErrorCode("insufficient_coins"));
                }
                var commit = Save.Commit(b);
                if (!commit.Succeeded) return commit.ToOperationResult();
            }
            HeroUpgradeLevel++;
            Notify($"Hero upgraded to Lv.{HeroUpgradeLevel}!");
            return OperationResult.Completed();
        }

        public void SpawnPiece()
        {
            for (var i = 0; i < BoardCells.Length; i++)
            {
                if (BoardCells[i] == 0)
                {
                    SetCell(i, 1);
                    Notify($"Spawned Tier 1 at cell {i}");
                    return;
                }
            }
            Notify("Board full!");
        }

        public OperationResult TriggerDailyCheckIn()
        {
            var res = CheckIn.ClaimToday(RewardSpec.Local("coins", 100), OperationId.Compose("ci", "day1"));
            RedDots.SetCount("home/checkin", CheckIn.CanClaimToday() ? 1 : 0);
            if (res.Succeeded)
            {
                FlyingRewards.PlayBurst(new FlyingRewardSpec(new Vec2(0, 0), new Vec2(0, 260), ColorRgba32.White, 5, "icons/coin"));
                Notify("Daily Check-In claimed (+100 Coins)");
            }
            else Notify("Daily Check-In already claimed today");
            return res;
        }

        public OperationResult TriggerClaimQuest()
        {
            var res = Quests.Claim("merge_1", 1, RewardSpec.Local("coins", 50), OperationId.Compose("q", "merge1"));
            Notify(res.Succeeded ? "Quest claimed (+50 Coins)" : $"Quest not ready ({res.Reason})");
            return res;
        }

        public async UniTask<OperationResult> TriggerRewardedAdAsync()
        {
            var op = OperationId.Compose("rv", Guid.NewGuid().ToString("N").Substring(0, 8));
            var res = await Ads.ShowQuotedRewardedAsync("rv_double", op, "coins", 100, 200);
            Notify(res.Succeeded ? "Rewarded Ad fulfilled (+200 Coins via FrozenQuote)" : $"Rewarded Ad: {res.Status} ({res.Reason})");
            return res;
        }

        public async UniTask<OperationResult> TriggerInterstitialAsync(bool advanceCooldown = false)
        {
            if (advanceCooldown) Clock.AdvanceMilliseconds(65_000);
            var trace = Ads.EvaluateInterstitial("level_end", "inter_1");
            if (!trace.Allowed)
            {
                var failedRule = trace.Steps.FirstOrDefault(s => !s.Passed);
                Notify($"Interstitial suppressed by {failedRule.RuleName} ({failedRule.Detail})");
                return OperationResult.Rejected(ErrorCode.PolicySuppressed, failedRule.RuleName);
            }
            var res = await Ads.TryShowInterstitialAsync("level_end", "inter_1");
            Notify(res.Succeeded ? "Interstitial shown" : $"Interstitial: {res.Status}");
            return res;
        }

        public async UniTask<OperationResult> TriggerNoAdsIapAsync()
        {
            var res = await Purchases.PurchaseAsync("no_ads_pack");
            Notify(res.Succeeded ? "IAP no_ads_pack purchased (+100 Paid Gems, NoAds Active)" : $"IAP: {res.Status} ({res.Reason})");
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
                Notify($"Offline Regen +3m -> +{gained} Energy (Total={Inventory.GetTotal("energy")})");
                return gained;
            }
        }

        public async UniTask<OperationResult<long>> TriggerCloudSaveCasAsync()
        {
            var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"lv={CurrentLevel};score={BoardScore};coins={Inventory.GetTotal("coins")}"));
            var res = await Cloud.PushWithCasAsync(payload, CloudConflictStrategy.PreferLocalOverwrite);
            Notify(res.Succeeded ? $"Cloud CAS synced (v{res.Value})" : $"Cloud CAS failed ({res.Reason})");
            return res;
        }

        public void ToggleLanguage()
        {
            Localization.SetLanguage(Localization.CurrentLanguage == "en" ? "zh-CN" : "en");
            Notify("Language: " + Localization.CurrentLanguage);
        }

        // IOrbitMergeHudView implementation
        public void SetVisible(bool visible) { }
        public void DestroyView() { }

        public void RenderHud(string title, string stats, string status, bool checkInBadge)
        {
            if (_titleLabel != null) _titleLabel.text = title;
            if (_hudLabel != null) _hudLabel.text = stats;
            if (_statusLabel != null) _statusLabel.text = status;
            if (_checkInBadgeLabel != null)
                _checkInBadgeLabel.text = Localization.Get("checkin") + (checkInBadge ? " [●]" : "");
        }

        private void Notify(string msg)
        {
            LastStatusMessage = msg;
            Toasts?.Show(msg, 1.5f);
            RefreshUi();
        }

        private void BuildInteractiveCanvas()
        {
            _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_uiFont == null) _uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            if (FindObjectOfType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var canvasGo = new GameObject("FlagshipCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(UIRoot));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);

            var uiRoot = canvasGo.GetComponent<UIRoot>();
            var hudRoot = uiRoot.GetLayerRoot(UILayer.Hud);
            var toastRoot = uiRoot.GetLayerRoot(UILayer.Toast);

            var bg = CreatePanel(hudRoot, "Background", new Color(0.09f, 0.12f, 0.18f, 1f));
            Stretch(bg);

            _titleLabel = CreateText(hudRoot, "Title", "", 34, TextAnchor.MiddleCenter, new Vector2(0, 820), new Vector2(980, 60));
            _hudLabel = CreateText(hudRoot, "HudStats", "", 22, TextAnchor.MiddleCenter, new Vector2(0, 750), new Vector2(980, 50));
            _statusLabel = CreateText(hudRoot, "Status", LastStatusMessage, 22, TextAnchor.MiddleCenter, new Vector2(0, -820), new Vector2(980, 60));

            for (var i = 0; i < 16; i++)
            {
                var idx = i;
                var row = i / 4;
                var col = i % 4;
                var pos = new Vector2((col - 1.5f) * 160f, (1.5f - row) * 160f + 240f);
                var (btn, lbl) = CreateButton(hudRoot, "Cell_" + i, "", pos, new Vector2(142, 142), new Color(0.18f, 0.24f, 0.34f, 1f));
                btn.onClick.AddListener(() => OnCellClicked(idx));
                _cellButtons[i] = btn;
                _cellLabels[i] = lbl;
            }

            var actions = new (string key, Action handler)[]
            {
                ("Spawn Piece", SpawnPiece),
                ("Daily Check-In", () => TriggerDailyCheckIn()),
                ("Claim Quest", () => TriggerClaimQuest()),
                ("Upgrade Hero", () => TryUpgradeHero()),
                ("Rewarded Ad (2x)", () => TriggerRewardedAdAsync().Forget()),
                ("Interstitial (Trace)", () => TriggerInterstitialAsync().Forget()),
                ("Buy NoAds IAP", () => TriggerNoAdsIapAsync().Forget()),
                ("Offline Energy +3m", () => TriggerOfflineRegen3Min()),
                ("Cloud Save CAS", () => TriggerCloudSaveCasAsync().Forget()),
                ("Switch EN / 中文", ToggleLanguage)
            };

            for (var i = 0; i < actions.Length; i++)
            {
                var act = actions[i];
                var col = i % 2;
                var row = i / 2;
                var pos = new Vector2(col == 0 ? -240f : 240f, -220f - row * 105f);
                var (btn, lbl) = CreateButton(hudRoot, "Btn_" + i, act.key, pos, new Vector2(440, 86), new Color(0.22f, 0.44f, 0.72f, 1f));
                btn.onClick.AddListener(() => act.handler());
                if (i == 1) _checkInBadgeLabel = lbl;
            }

            var toastGo = new GameObject("ToastOverlay", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(ToastOverlayView));
            toastGo.transform.SetParent(toastRoot, false);
            var toastRt = toastGo.GetComponent<RectTransform>();
            toastRt.anchoredPosition = new Vector2(0, 660);
            toastRt.sizeDelta = new Vector2(820, 56);
            toastGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.78f);
            var toastText = CreateText(toastRt, "ToastText", "", 22, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(780, 48));
            toastGo.GetComponent<ToastOverlayView>().Bind(Toasts, toastText);

            var flyGo = new GameObject("FlyingRewardOverlay", typeof(RectTransform), typeof(FlyingRewardOverlayView));
            flyGo.transform.SetParent(toastRoot, false);
            Stretch(flyGo.GetComponent<RectTransform>());
            flyGo.GetComponent<FlyingRewardOverlayView>().Bind(FlyingRewards);

            _redDotSub = RedDots.Subscribe("home", _ => RefreshUi());
            _langSub = EventBus.Subscribe<LanguageChangedEvent>(_ => RefreshUi());
        }

        private void OnCellClicked(int idx)
        {
            if (_selectedCell < 0)
            {
                if (BoardCells[idx] > 0) _selectedCell = idx;
            }
            else if (_selectedCell == idx)
            {
                _selectedCell = -1;
            }
            else
            {
                TryMergeCells(_selectedCell, idx);
                _selectedCell = -1;
            }
            RefreshUi();
        }

        private void RefreshUi()
        {
            if (HudPresenter == null || Inventory == null) return;
            var gems = Inventory.GetBalance("gems");
            var stats = string.Format(CultureInfo.InvariantCulture,
                "Lv.{0} (Hero Lv.{1}) | Score:{2} | Coins:{3} | PaidGems:{4} | Energy:{5} | NoAds:{6}",
                CurrentLevel, HeroUpgradeLevel, BoardScore, Inventory.GetTotal("coins"), gems.Paid,
                Inventory.GetTotal("energy"), Entitlements.HasEntitlement("no_ads") ? "YES" : "NO");
            HudPresenter.Render(Localization.Get("title"), stats, LastStatusMessage, RedDots.GetCount("home/checkin") > 0);

            for (var i = 0; i < 16; i++)
            {
                if (_cellLabels[i] != null)
                    _cellLabels[i].text = BoardCells[i] > 0 ? ("T" + BoardCells[i]) : ".";
                if (_cellButtons[i] != null)
                {
                    var img = _cellButtons[i].GetComponent<Image>();
                    if (img != null)
                        img.color = i == _selectedCell ? new Color(0.85f, 0.65f, 0.2f, 1f) : new Color(0.18f, 0.24f, 0.34f, 1f);
                }
            }
        }

        private static RectTransform CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return go.GetComponent<RectTransform>();
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, TextAnchor align, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var t = go.GetComponent<Text>();
            t.font = _uiFont;
            t.text = content;
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = Color.white;
            return t;
        }

        private (Button, Text) CreateButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = color;
            var btn = go.GetComponent<Button>();
            var txt = CreateText(rt, "Label", label, 24, TextAnchor.MiddleCenter, Vector2.zero, size);
            return (btn, txt);
        }
    }
}
#endif
