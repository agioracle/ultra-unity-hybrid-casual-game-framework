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
using HCGF.Commerce.Opportunities;
using HCGF.Commerce.Purchases;
using HCGF.Commerce.Simulation;
using HCGF.Config;
using HCGF.Contracts.Commerce;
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
using HCGF.Kit.Quest;
using HCGF.Runtime.Diagnostics;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;
using HCGF.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HCGF.Samples.OrbitMergeFlagship
{
    /// <summary>
    /// Interactive playable Unity uGUI Flagship Sample exercising all 13 HCGF Ultra product capabilities
    /// live in PlayMode (with live HCGF Studio Simulation & Diagnostics bridge wiring).
    /// </summary>
    public sealed class OrbitMergeFlagshipRunner : MonoBehaviour
    {
        public ManualClock Clock { get; private set; }
        public StructEventBus EventBus { get; private set; }
        public PlayerSessionService Session { get; private set; }
        public InMemoryBucketStore Store { get; private set; }
        public ShardedSaveService Save { get; private set; }
        public LocalClaimLedgerModel Claims { get; private set; }
        public CommercialPendingGrantsModel PendingGrants { get; private set; }
        public FrozenQuoteLedgerModel Quotes { get; private set; }
        public EntitlementLedgerModel Entitlements { get; private set; }
        public PendingOrderLedgerModel Orders { get; private set; }
        public DualLedgerInventoryModel Inventory { get; private set; }
        public CheckInSaveModel CheckInModel { get; private set; }
        public QuestSaveModel QuestModel { get; private set; }
        public AudioPrefsModel AudioPrefs { get; private set; }

        public RuntimeSimulationFaultSource FaultSource { get; private set; }
        public DevSimAdMediationProvider AdProvider { get; private set; }
        public DevSimPurchaseChannel PurchaseChannel { get; private set; }
        public DevSimCloudSaveTransport CloudTransport { get; private set; }
        public CommercialAdService Ads { get; private set; }
        public CommercialPurchaseService Purchases { get; private set; }
        public CloudSyncService Cloud { get; private set; }
        public CheckInService CheckIn { get; private set; }
        public QuestService Quests { get; private set; }
        public LocalizationService Localization { get; private set; }
        public RedDotService RedDots { get; private set; }
        public PopupQueueService Popups { get; private set; }
        public ToastService Toasts { get; private set; }
        public FlyingRewardService FlyingRewards { get; private set; }
        public AudioService Audio { get; private set; }
        public OperationTracer Tracer { get; private set; }
        public DebugCommandRegistry GmCommands { get; private set; }

        public int[] BoardCells { get; } = new int[16];
        public int BoardScore { get; private set; }
        public string LastStatusMessage { get; private set; } = "Ready";
        public bool IsInitialized { get; private set; }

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

        private void Awake()
        {
            InitializeRuntime();
            BuildInteractiveCanvas();
            RefreshUi();
        }

        private void OnDestroy()
        {
            _redDotSub?.Dispose();
            _langSub?.Dispose();
            Ads?.Dispose();
            Audio?.Dispose();
            Popups?.Dispose();
            HcgfLiveDiagnosticsBridge.Reset();
        }

        public void InitializeRuntime()
        {
            if (IsInitialized) return;
            Clock = new ManualClock(86_400_000L * 20, 10_000L);
            EventBus = new StructEventBus();
            Session = new PlayerSessionService();
            Store = new InMemoryBucketStore();
            Claims = new LocalClaimLedgerModel();
            PendingGrants = new CommercialPendingGrantsModel();
            Quotes = new FrozenQuoteLedgerModel();
            Entitlements = new EntitlementLedgerModel();
            Orders = new PendingOrderLedgerModel();
            Inventory = new DualLedgerInventoryModel();
            CheckInModel = new CheckInSaveModel();
            QuestModel = new QuestSaveModel();
            AudioPrefs = new AudioPrefsModel();
            FaultSource = new RuntimeSimulationFaultSource();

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

            RedDots = new RedDotService();
            Popups = new PopupQueueService();
            Toasts = new ToastService();
            FlyingRewards = new FlyingRewardService();
            Tracer = new OperationTracer(Clock);
            GmCommands = new DebugCommandRegistry();

            Inventory.ConfigureOfflineRegen(new RegenResourceConfig("energy", 30, 60_000));
            Session.SignIn(new PlatformScope("com.studio.orbitmerge", "app", PlayerId.Parse("flagship_p1")), true);
            Save = new ShardedSaveService(Store, Session, new ISaveableModel[]
            {
                Claims, PendingGrants, Quotes, Entitlements, Orders, Inventory, CheckInModel, QuestModel, AudioPrefs
            }, null, EventBus);
            Save.LoadForCurrentSession();

            var fulfill = new EconomyFulfillmentPort(Inventory, Clock);
            var reconciler = new TwoPhaseCommercialReconciler(Save, PendingGrants, Claims, fulfill);
            AdProvider = new DevSimAdMediationProvider(FaultSource);
            PurchaseChannel = new DevSimPurchaseChannel(FaultSource);
            CloudTransport = new DevSimCloudSaveTransport(FaultSource);

            Ads = new CommercialAdService(AdProvider, Save, Claims, Quotes, Entitlements,
                clock: Clock, eventBus: EventBus, tracer: Tracer, fulfillment: fulfill, faults: FaultSource);
            Ads.TutorialCompleted = true;
            Ads.CurrentPlayerLevel = 5;

            Purchases = new CommercialPurchaseService(PurchaseChannel, new LocalSimBffClient(), Session, Save,
                Orders, Entitlements, reconciler, tracer: Tracer, faults: FaultSource);
            Cloud = new CloudSyncService(CloudTransport, Session, FaultSource);
            CheckIn = new CheckInService(CheckInModel, Save, Claims, Clock, fulfill);
            Quests = new QuestService(QuestModel, Save, Claims, fulfill);
            Audio = new AudioService(AudioPrefs, Save, Clock, null, EventBus);

            GmCommands.Register("Flagship", "GrantDebugCoins", () =>
            {
                using (var b = Save.BeginBatch(SaveBucket.HotProgress))
                {
                    Inventory.Grant(b, "coins", 1000, false, "gm", OperationId.Compose("gm", Guid.NewGuid().ToString("N")), Clock.UtcNowMilliseconds);
                    Save.Commit(b);
                }
                Notify("GM +1000 Coins");
            });

            // Wire live HCGF Studio Hub Simulation & Diagnostics Bridge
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

            // Seed 2 starter pieces so player can merge immediately
            BoardCells[0] = 1;
            BoardCells[1] = 1;
            RedDots.SetCount("home/checkin", CheckIn.CanClaimToday() ? 1 : 0);
            IsInitialized = true;
        }

        public bool TryMergeCells(int from, int to)
        {
            if (from < 0 || from >= 16 || to < 0 || to >= 16 || from == to) return false;
            if (BoardCells[from] <= 0 || BoardCells[from] != BoardCells[to]) return false;
            BoardCells[to]++;
            BoardCells[from] = 0;
            BoardScore += BoardCells[to] * 10;
            Quests.AddProgress("merge_1", 1);
            Audio.PlaySfx("sfx/merge");
            Notify($"Merged -> Tier {BoardCells[to]} (Score={BoardScore})");
            return true;
        }

        public void SpawnPiece()
        {
            for (var i = 0; i < BoardCells.Length; i++)
            {
                if (BoardCells[i] == 0)
                {
                    BoardCells[i] = 1;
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
            var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"score={BoardScore};coins={Inventory.GetTotal("coins")}"));
            var res = await Cloud.PushWithCasAsync(payload, CloudConflictStrategy.PreferLocalOverwrite);
            Notify(res.Succeeded ? $"Cloud CAS synced (v{res.Value})" : $"Cloud CAS failed ({res.Reason})");
            return res;
        }

        public void ToggleLanguage()
        {
            Localization.SetLanguage(Localization.CurrentLanguage == "en" ? "zh-CN" : "en");
            Notify("Language: " + Localization.CurrentLanguage);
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

            // Background panel
            var bg = CreatePanel(hudRoot, "Background", new Color(0.09f, 0.12f, 0.18f, 1f));
            Stretch(bg);

            // Header Title + HUD Stats
            _titleLabel = CreateText(hudRoot, "Title", "", 34, TextAnchor.MiddleCenter, new Vector2(0, 820), new Vector2(980, 60));
            _hudLabel = CreateText(hudRoot, "HudStats", "", 24, TextAnchor.MiddleCenter, new Vector2(0, 750), new Vector2(980, 50));
            _statusLabel = CreateText(hudRoot, "Status", LastStatusMessage, 22, TextAnchor.MiddleCenter, new Vector2(0, -820), new Vector2(980, 60));

            // 4x4 Merge Board Grid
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

            // Action Buttons (2 columns)
            var actions = new (string key, Action handler)[]
            {
                ("Spawn Piece", SpawnPiece),
                ("Daily Check-In", () => TriggerDailyCheckIn()),
                ("Claim Quest", () => TriggerClaimQuest()),
                ("Rewarded Ad (2x)", () => TriggerRewardedAdAsync().Forget()),
                ("Interstitial (Trace)", () => TriggerInterstitialAsync().Forget()),
                ("Buy NoAds IAP", () => TriggerNoAdsIapAsync().Forget()),
                ("Offline Energy +3m", () => TriggerOfflineRegen3Min()),
                ("Cloud Save CAS", () => TriggerCloudSaveCasAsync().Forget()),
                ("Switch EN / 中文", ToggleLanguage),
                ("GM +1000 Coins", () => GmCommands.TryInvoke("GrantDebugCoins"))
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

            // Toast & FlyingReward Overlays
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
            if (_titleLabel == null) return;
            _titleLabel.text = Localization.Get("title");
            var gems = Inventory.GetBalance("gems");
            _hudLabel.text = string.Format(CultureInfo.InvariantCulture,
                "Score:{0} | Coins:{1} | PaidGems:{2} | Energy:{3} | NoAds:{4} | RedDot:{5}",
                BoardScore, Inventory.GetTotal("coins"), gems.Paid, Inventory.GetTotal("energy"),
                Entitlements.HasEntitlement("no_ads") ? "YES" : "NO", RedDots.GetCount("home"));
            _statusLabel.text = LastStatusMessage;
            if (_checkInBadgeLabel != null)
            {
                var badge = RedDots.GetCount("home/checkin") > 0 ? " [●]" : "";
                _checkInBadgeLabel.text = Localization.Get("checkin") + badge;
            }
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

        private sealed class LocalSimBffClient : IBffPurchaseClient
        {
            public UniTask<OperationResult<string>> PrecreateOrderAsync(string o, string p, string s, CancellationToken ct)
                => UniTask.FromResult(OperationResult<string>.Completed("sim_ord_" + p));
            public UniTask<OperationResult<VerifiedOrderGrant>> VerifyReceiptAsync(string o, string oid, string pid, string tok, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant
                {
                    OrderId = oid,
                    EntitlementId = pid == "no_ads_pack" ? "no_ads" : null,
                    LocalRewards = RewardSpec.Local("gems", 100)
                }));
            public UniTask<OperationResult<VerifiedOrderGrant>> PollOrderStatusAsync(string o, string oid, CancellationToken ct)
                => UniTask.FromResult(OperationResult<VerifiedOrderGrant>.Completed(new VerifiedOrderGrant { OrderId = oid }));
        }
    }
}
#endif
