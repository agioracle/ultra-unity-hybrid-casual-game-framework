#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Audio;
using HCGF.Commerce.Purchases;
using HCGF.Config;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Debug;
using HCGF.Feedback;
using HCGF.Kernel.Results;
using HCGF.Kit.Economy;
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
    /// Thin Unity uGUI Passive MVP presentation shell delegating all game, economy, liveops, and commercial
    /// logic to the unified pure-C# OrbitMergeFlagshipSession injected via OrbitMergeFlagshipLifetimeScope.
    /// </summary>
    public sealed class OrbitMergeFlagshipRunner : MonoBehaviour, IOrbitMergeHudView
    {
        public OrbitMergeFlagshipSession Game { get; private set; }
        public UIService Ui { get; private set; }
        public ToastService Toasts { get; private set; }
        public FlyingRewardService FlyingRewards { get; private set; }
        public AudioService Audio { get; private set; }

        public IConfigService Config => Game?.Config;
        public RedDotService RedDots => Game?.RedDots;
        public EntitlementLedgerModel Entitlements => Game?.Entitlements;
        public DualLedgerInventoryModel Inventory => Game?.Inventory;
        public LocalizationService Localization => Game?.Localization;
        public DebugCommandRegistry GmCommands => Game?.GmCommands;
        public int BoardScore => Game?.BoardScore ?? 0;
        public int CurrentLevel => Game?.CurrentLevel ?? 1;
        public int HeroUpgradeLevel => Game?.HeroUpgradeLevel ?? 1;
        public string LastStatusMessage => Game?.LastStatusMessage ?? "Ready";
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
            OrbitMergeFlagshipSession game,
            UIService ui,
            ToastService toasts,
            FlyingRewardService flyingRewards,
            AudioService audio)
        {
            Game = game;
            Ui = ui;
            Toasts = toasts;
            FlyingRewards = flyingRewards;
            Audio = audio;
        }

        private void Start() => InitializeFlagship();

        public void InitializeFlagship()
        {
            if (IsInitialized || Game == null) return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Game.FaultSource.AttachToLiveDiagnosticsBridge();
            HcgfLiveDiagnosticsBridge.QueryOperationTraces = filter =>
            {
                var recent = Game.Tracer.GetRecent();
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
                var count = Game.Inventory.LedgerCount;
                var list = new List<string>(count);
                for (var i = 0; i < count; i++)
                {
                    var tx = Game.Inventory.GetLedgerEntry(i);
                    list.Add($"[{tx.TimestampUtcMs}] {tx.ItemId} free={tx.DeltaFree:+#;-#;0} paid={tx.DeltaPaid:+#;-#;0} src={tx.Source} op={tx.OperationId}");
                }
                return list;
            };
#endif

            BuildInteractiveCanvas();

            HudPresenter = new OrbitMergeHudPresenter();
            HudPresenter.AttachView(this);
            Ui.RegisterFactory(() => HudPresenter);
            Ui.OpenAsync<OrbitMergeHudPresenter, OrbitMergeHudArgs>(new OrbitMergeHudArgs(LastStatusMessage)).Forget();

            Game.Ads.RecoverPendingQuotes();
            Game.Purchases.RecoverPendingAsync().Forget();

            IsInitialized = true;
            RefreshUi();
        }

        private void OnDestroy()
        {
            _redDotSub?.Dispose();
            _langSub?.Dispose();
            Audio?.Dispose();
            Ui?.Dispose();
            Game?.Dispose();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.Reset();
#endif
        }

        public bool TryMergeCells(int from, int to)
        {
            var ok = Game.TryMergeCells(from, to);
            if (ok) Audio?.PlaySfx("sfx/merge");
            Notify();
            return ok;
        }

        public OperationResult TryUpgradeHero()
        {
            var res = Game.TryUpgradeHero();
            Notify();
            return res;
        }

        public void SpawnPiece()
        {
            Game.SpawnPiece();
            Notify();
        }

        public OperationResult TriggerDailyCheckIn()
        {
            var res = Game.TriggerDailyCheckIn();
            if (res.Succeeded)
                FlyingRewards?.PlayBurst(new FlyingRewardSpec(new Vec2(0, 0), new Vec2(0, 260), ColorRgba32.White, 5, "icons/coin"));
            Notify();
            return res;
        }

        public OperationResult TriggerClaimQuest()
        {
            var res = Game.TriggerClaimQuest();
            Notify();
            return res;
        }

        public async UniTask<OperationResult> TriggerRewardedAdAsync()
        {
            var res = await Game.TriggerRewardedAdAsync();
            Notify();
            return res;
        }

        public async UniTask<OperationResult> TriggerInterstitialAsync(bool advanceCooldown = false)
        {
            var res = await Game.TriggerInterstitialAsync(advanceCooldown);
            Notify();
            return res;
        }

        public async UniTask<OperationResult> TriggerNoAdsIapAsync()
        {
            var res = await Game.TriggerNoAdsIapAsync();
            Notify();
            return res;
        }

        public long TriggerOfflineRegen3Min()
        {
            var gained = Game.TriggerOfflineRegen3Min();
            Notify();
            return gained;
        }

        public async UniTask<OperationResult<long>> TriggerCloudSaveCasAsync()
        {
            var res = await Game.TriggerCloudSaveCasAsync();
            Notify();
            return res;
        }

        public void ToggleLanguage()
        {
            Game.ToggleLanguage();
            Notify();
        }

        public void SetVisible(bool visible) { }
        public void DestroyView() { }

        public void RenderHud(string title, string stats, string status, bool checkInBadge)
        {
            if (_titleLabel != null) _titleLabel.text = title;
            if (_hudLabel != null) _hudLabel.text = stats;
            if (_statusLabel != null) _statusLabel.text = status;
            if (_checkInBadgeLabel != null)
                _checkInBadgeLabel.text = Game.Localization.Get("checkin") + (checkInBadge ? " [●]" : "");
        }

        private void Notify()
        {
            Toasts?.Show(LastStatusMessage, 1.5f);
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

            _redDotSub = Game.RedDots.Subscribe("home", _ => RefreshUi());
            _langSub = Game.EventBus.Subscribe<LanguageChangedEvent>(_ => RefreshUi());
        }

        private void OnCellClicked(int idx)
        {
            if (_selectedCell < 0)
            {
                if (Game.GetCell(idx) > 0) _selectedCell = idx;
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
            if (HudPresenter == null || Game == null) return;
            var gems = Game.Inventory.GetBalance("gems");
            var stats = string.Format(CultureInfo.InvariantCulture,
                "Lv.{0} (Hero Lv.{1}) | Score:{2} | Coins:{3} | PaidGems:{4} | Energy:{5} | NoAds:{6}",
                CurrentLevel, HeroUpgradeLevel, BoardScore, Game.Inventory.GetTotal("coins"), gems.Paid,
                Game.Inventory.GetTotal("energy"), Game.Entitlements.HasEntitlement("no_ads") ? "YES" : "NO");
            HudPresenter.Render(Game.Localization.Get("title"), stats, LastStatusMessage, Game.RedDots.GetCount("home/checkin") > 0);

            for (var i = 0; i < 16; i++)
            {
                var cell = Game.GetCell(i);
                if (_cellLabels[i] != null)
                    _cellLabels[i].text = cell > 0 ? ("T" + cell) : ".";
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
