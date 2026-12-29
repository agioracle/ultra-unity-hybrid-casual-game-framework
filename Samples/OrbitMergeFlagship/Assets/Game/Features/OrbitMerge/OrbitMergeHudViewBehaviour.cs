using Game.Features.Shared;
using Game.Core;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.OrbitMerge
{
    /// <summary>
    /// Passive uGUI + TextMeshPro HUD View for the standalone OrbitMergeFlagship sample.
    /// Zero business logic: forwards button clicks and renders OrbitMergeHudState snapshots.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class OrbitMergeHudViewBehaviour : MonoBehaviour, IOrbitMergeHudView
    {
        [SerializeField] private TMP_Text _headerLabel;
        [SerializeField] private TMP_Text _statsLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private TMP_Text[] _cellLabels = Array.Empty<TMP_Text>();
        [SerializeField] private Button _mergeButton;
        [SerializeField] private Button _undoButton;
        [SerializeField] private Button _consentButton;
        [SerializeField] private Button _rewardedAdButton;
        [SerializeField] private Button _interstitialButton;
        [SerializeField] private Button _buyNoAdsButton;
        [SerializeField] private Button _cloudSyncButton;
        [SerializeField] private Button _toggleLangButton;

        [SerializeField] private Button _modeButton;
        [SerializeField] private Button[] _cellButtons;
        [SerializeField] private Button _memoryButton;
        [SerializeField] private Button _lightsButton;
        [SerializeField] private Button _liveButton;
        public Button LiveButton => _liveButton;
        private TMP_Text _liveLabel;
        [SerializeField] private Button _meteorButton;
        public Button MeteorButton => _meteorButton;
        private TMP_Text _meteorLabel;
        [SerializeField] private Button _cargoButton;
        [SerializeField] private Button _redoButton;
        [SerializeField] private Button _vibrationButton, _strengthButton, _inboxButton, _newsButton;
        [SerializeField] private Button _queueButton, _flushButton;
        public Button QueueButton => _queueButton;
        public Button FlushButton => _flushButton;
        public Button VibrationButton => _vibrationButton;
        public Button StrengthButton => _strengthButton;
        public Button InboxButton => _inboxButton;
        public Button NewsButton => _newsButton;
        public event Action<PreferenceAction> PreferenceClicked;
        private TMP_Text _vibrationLabel, _strengthLabel, _inboxLabel, _newsLabel, _consentLabel;
        public Button CargoButton => _cargoButton;
        public Button RedoButton => _redoButton;
        public event Action RedoClicked;
        private TMP_Text _cargoLabel;
        public Button MemoryButton => _memoryButton;
        public Button LightsButton => _lightsButton;
        private TMP_Text _memoryLabel;
        private TMP_Text _lightsLabel;
        private TMP_Text _modeLabel;
        private TMP_Text _primaryLabel, _cloudLabel, _undoLabel;
        private bool _orderLab, _showDebugEntries, _showEventActions, _configEntries;
        private static readonly string[] EventActions = {
            "Allow", "Deny", "Track", "Check", "Bad", "Filter", "Queue", "Burst",
            "Pause", "Reload", "FailIO", "Quit", "Fault", "Send", "Revoke", "Reset"
        };
        private static readonly string[] SummitActions = { "Hint", "Climb", "Rules", "Retry" };
        private static readonly string[] OrderActions = {
            "Catalog", "Bundle", "Replay", "Alias", "DropAck", "Recover", "Reload", "Mixed",
            "Other", "SwapSKU", "Empty", "Cancel", "WX", "TT", "Poll", "Reset"
        };
        private static readonly string[] AdActions = {
            "Allow", "Deny", "Banner", "Hide", "Cancel", "Failed", "NoFill", "Lost",
            "Watch", "Dup Rev", "Replay", "Quote", "NoAds", "Retry", "Offline", "Reset"
        };
        private static readonly string[] DebugActions = {
            "Bind", "Run", "Swap", "Drop", "+10s", "-120s", "Wall+1", "Anchor",
            "+Day", "-Day", "Clear", "Claim", "Clocks", "Modules", "BFF", "Reset"
        };
        private TMP_Text _languageLabel;
        private string _languageText;
        private TMP_Text _queueLabel, _flushLabel;
        private bool _trailActive, _showPressure;
        private static readonly string[] TrailTiles = { ".", "YOU", "#", "EXIT", "" };
        private static readonly string[] VaultActions =
        {
            "Reset AB", "Reload", "Audit", "Sync",
            "-90s", "+30s", "+60s", "+300s",
            "Free 1st", "Paid 1st", "Free only", "Paid only",
            "Gift 4", "Recall", "Key", "Prune"
        };
        private static readonly string[] ForgeLabels =
        {
            "+2 E", "4 dmg", "+5 def", "10 dmg",
            "1", "2", "3", "Hit",
            "Charge", "Cut -1", "Shield", "Fire -3",
            "Back", "Clear", "Fight", "Stop"
        };
        private static readonly string[] Slots = { "-", "Charge", "Cut", "Shield", "Fire" };
        private bool _saveLab, _sessionLab, _summitLab, _devicePanel;
        private static readonly string[] RailActions = { "Ship", "Switch", "Fault", "Retry" };
        private static readonly string[] RailTiles = { ".", "A", "B", "C", "D" };
        private static readonly Color[] RailColors = { Color.gray, Color.cyan, Color.yellow, Color.green, new Color(1f,.55f,.48f) };
        private static readonly string[] SessionActions =
        {
            "A", "B", "Out", "Close",
            "Hold", "Finish", "Wait", "Deliver",
            "Run", "Scene", "UI", "End",
            "Watch", "Check", "Exit", "Reset"
        };
        private bool _showLabEntries, _vaultPanel;
        private TMP_Text _buyLabel;
        private string _buyText;
        private static readonly string[] SaveActions =
        {
            "Seed", "Upgrade", "+10", "Reload",
            "Damage", "Full", "Fail", "Unsure",
            "Retry", "Device", "Archive", "Ledger",
            "User A", "User B", "Reset", "Inspect"
        };
        private TMP_Text _interLabel;
        private string _interText;
        private TMP_Text _rewardLabel;
        private string _rewardText;
        public PrivacyChoiceView CreatePrivacyChoice(RectTransform parent) => new PrivacyChoiceView(parent, _headerLabel.font);
        public GuideView CreateGuide(RectTransform parent) => new GuideView(parent, _headerLabel.font);
        public event Action SamplesClicked;
        public event Action GuideClicked;
        public event Action ProbeClicked;
        public Button ModeButton => _modeButton;
        public Transform CellAnchor(int index) => _cellButtons[index].transform;
        public Button CellButton(int index) => _cellButtons[index];
        public event Action<BoardMode> ModeClicked;
        public event Action<int> CellClicked;
        private CanvasGroup _group;

        public event Action MergeClicked;
        public event Action UndoClicked;
        public event Action ConsentClicked;
        public event Action RewardedAdClicked;
        public event Action InterstitialClicked;
        public event Action BuyNoAdsClicked;
        public event Action CloudSyncClicked;
        public event Action ToggleLangClicked;

        public Button MergeButton => _mergeButton;
        public Button UndoButton => _undoButton;
        public Button ConsentButton => _consentButton;
        public Button RewardedAdButton => _rewardedAdButton;
        public Button InterstitialButton => _interstitialButton;
        public Button BuyNoAdsButton => _buyNoAdsButton;
        public Button CloudSyncButton => _cloudSyncButton;
        public Button ToggleLangButton => _toggleLangButton;
        public string RenderedStatsText => _statsLabel != null ? _statsLabel.text : string.Empty;
        public string RenderedStatusText => _statusLabel != null ? _statusLabel.text : string.Empty;

        public void WireReferences(
            TMP_Text header, TMP_Text stats, TMP_Text status, TMP_Text[] cells,
            Button mergeBtn, Button undoBtn, Button consentBtn, Button rvBtn,
            Button interBtn, Button buyBtn, Button cloudBtn, Button langBtn)
        {
            _headerLabel = header;
            _statsLabel = stats;
            _statusLabel = status;
            _cellLabels = cells ?? Array.Empty<TMP_Text>();
            _mergeButton = mergeBtn;
            _undoButton = undoBtn;
            _consentButton = consentBtn;
            _rewardedAdButton = rvBtn;
            _interstitialButton = interBtn;
            _buyNoAdsButton = buyBtn;
            _cloudSyncButton = cloudBtn;
            _toggleLangButton = langBtn;
        }

        private void OnRectTransformDimensionsChange() => FitControls();

        private void FitControls()
        {
            // The host menu can overlap the safe area. Keep all rows together and
            // use existing headroom on tall screens before reducing button sizes.
            var hud = (RectTransform)transform;
            var size = hud.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            const float halfRows = 862 + 44; // outer row centre + half a button
            // Reserve the upper eighth of usable height even when the host
            // reports the whole canvas as safe. Don't shrink this margin with the HUD.
            var menu = size.y / 8f;
            var scale = Mathf.Min(1f, size.x / 1080f);
            scale = Mathf.Min(scale, (size.y - menu) / (2 * halfRows + 48));
            var shift = Mathf.Min(0, size.y * .5f - menu - halfRows * scale);
            hud.localScale = new Vector3(scale, scale, 1);
            hud.anchoredPosition = new Vector2(0, shift);
        }

        private void Awake()
        {
            FitControls();
            _group = GetComponent<CanvasGroup>();
            var heading = _headerLabel.rectTransform;
            heading.sizeDelta = new Vector2(714, 84);
            heading.anchoredPosition = new Vector2(126, 760);
            _headerLabel.enableAutoSizing = true;
            _headerLabel.fontSizeMin = 26;
            _headerLabel.fontSizeMax = 42;
            var menu = SampleWidgets.Box(transform, "OpenSamples", -366, 760, 230, 88,
                new Color(.025f, .44f, .39f));
            var menuLabel = SampleWidgets.Label(menu, "SamplesLabel", _headerLabel.font, 0, 224, 84);
            menuLabel.fontSize = 41;
            menuLabel.text = "Samples";
            menu.gameObject.AddComponent<Button>().onClick.AddListener(() => SamplesClicked?.Invoke());

            TMP_Text BindControl(Button button, PreferenceAction action)
            {
                button.onClick.AddListener(() => PreferenceClicked?.Invoke(action));
                return button.GetComponentInChildren<TMP_Text>();
            }
            _queueLabel = _queueButton.GetComponentInChildren<TMP_Text>();
            _queueButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Vault);
                else if (_showDebugEntries) ModeClicked?.Invoke(BoardMode.Summit);
                else if (_sessionLab || _saveLab) ModeClicked?.Invoke(BoardMode.Rail);
                else if (_showEventActions || _configEntries || _devicePanel || _vaultPanel) CellClicked?.Invoke(16);
                else PreferenceClicked?.Invoke(PreferenceAction.QueueEvent);
            });
            _flushLabel = _flushButton.GetComponentInChildren<TMP_Text>();
            _flushButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Trail);
                else if (_showDebugEntries) ModeClicked?.Invoke(BoardMode.EventLab);
                else if (_saveLab) CellClicked?.Invoke(18);
                else if (_showEventActions || _configEntries || _vaultPanel) CellClicked?.Invoke(17);
                else PreferenceClicked?.Invoke(PreferenceAction.FlushEvents);
            });
            _vibrationLabel = BindControl(_vibrationButton, PreferenceAction.Vibration);
            _strengthLabel = BindControl(_strengthButton, PreferenceAction.Strength);
            _inboxLabel = _inboxButton.GetComponentInChildren<TMP_Text>();
            _inboxButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Device);
                else if (_saveLab) ModeClicked?.Invoke(BoardMode.Pulse);
                else if (_showDebugEntries) CellClicked?.Invoke(16);
                else PreferenceClicked?.Invoke(PreferenceAction.Inbox);
            });
            _newsLabel = _newsButton.GetComponentInChildren<TMP_Text>();
            _newsButton.onClick.AddListener(() =>
            {
                if (_saveLab) ModeClicked?.Invoke(BoardMode.Prism);
                else if (_showDebugEntries) ProbeClicked?.Invoke();
                else PreferenceClicked?.Invoke(PreferenceAction.News);
            });
            _consentLabel = _consentButton.GetComponentInChildren<TMP_Text>();
            _liveLabel = _liveButton.GetComponentInChildren<TMP_Text>();
            _liveButton.onClick.AddListener(() => ModeClicked?.Invoke(BoardMode.Live));
            _meteorLabel = _meteorButton.GetComponentInChildren<TMP_Text>();
            _meteorButton.onClick.AddListener(() => ModeClicked?.Invoke(BoardMode.Meteor));
            _cargoLabel = _cargoButton.GetComponentInChildren<TMP_Text>();
            _cargoButton.onClick.AddListener(() => ModeClicked?.Invoke(BoardMode.Cargo));
            _redoButton.onClick.AddListener(() => RedoClicked?.Invoke());
            _modeLabel = _modeButton.GetComponentInChildren<TMP_Text>();
            _undoLabel = _undoButton.GetComponentInChildren<TMP_Text>();
            _cloudLabel = _cloudSyncButton.GetComponentInChildren<TMP_Text>();
            _primaryLabel = _mergeButton.GetComponentInChildren<TMP_Text>();
            _memoryLabel = _memoryButton.GetComponentInChildren<TMP_Text>();
            _lightsLabel = _lightsButton.GetComponentInChildren<TMP_Text>();
            _modeButton.onClick.AddListener(() => ModeClicked?.Invoke(BoardMode.Duel));
            _memoryButton.onClick.AddListener(() => ModeClicked?.Invoke(BoardMode.Memory));
            _lightsButton.onClick.AddListener(() => ModeClicked?.Invoke(BoardMode.Lights));
            for (var i = 0; i < _cellButtons.Length; i++)
            {
                var index = i;
                _cellButtons[i].onClick.AddListener(() => CellClicked?.Invoke(index));
            }
            if (_mergeButton != null) _mergeButton.onClick.AddListener(() => MergeClicked?.Invoke());
            if (_undoButton != null) _undoButton.onClick.AddListener(() =>
            {
                if (_configEntries) CellClicked?.Invoke(18);
                else if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Config);
                else if (_saveLab || _trailActive) CellClicked?.Invoke(16);
                else UndoClicked?.Invoke();
            });
            if (_consentButton != null) _consentButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Forge);
                else if (_summitLab) CellClicked?.Invoke(16);
                else ConsentClicked?.Invoke();
            });
            _rewardLabel = _rewardedAdButton.GetComponentInChildren<TMP_Text>();
            _rewardText = _rewardLabel.text;
            _rewardedAdButton.onClick.AddListener(() =>
            {
                if (_showDebugEntries) CellClicked?.Invoke(18);
                else if (_showLabEntries) GuideClicked?.Invoke();
                else if (_saveLab || _orderLab) CellClicked?.Invoke(20);
                else if (_summitLab) CellClicked?.Invoke(18);
                else RewardedAdClicked?.Invoke();
            });
            _interLabel = _interstitialButton.GetComponentInChildren<TMP_Text>();
            _interText = _interLabel.text;
            _interstitialButton.onClick.AddListener(() =>
            {
                if (_showDebugEntries) CellClicked?.Invoke(17);
                else if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Beacon);
                else if (_orderLab) CellClicked?.Invoke(18);
                else if (_summitLab) CellClicked?.Invoke(17);
                else InterstitialClicked?.Invoke();
            });
            _buyLabel = _buyNoAdsButton.GetComponentInChildren<TMP_Text>();
            _buyText = _buyLabel.text;
            _buyNoAdsButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.SaveLab);
                else if (_saveLab || _orderLab) CellClicked?.Invoke(19);
                else if (_summitLab) CellClicked?.Invoke(19);
                else BuyNoAdsClicked?.Invoke();
            });
            if (_cloudSyncButton != null) _cloudSyncButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.Sound);
                else if (_showDebugEntries) ModeClicked?.Invoke(BoardMode.OrderLab);
                else if (_showEventActions) CellClicked?.Invoke(18);
                else if (_saveLab || _trailActive || _orderLab) CellClicked?.Invoke(17);
                else CloudSyncClicked?.Invoke();
            });
            _languageLabel = _toggleLangButton.GetComponentInChildren<TMP_Text>();
            _languageText = _languageLabel.text;
            _toggleLangButton.onClick.AddListener(() =>
            {
                if (_showLabEntries) ModeClicked?.Invoke(BoardMode.DebugLab);
                else if (_showDebugEntries) ModeClicked?.Invoke(BoardMode.AdLab);
                else if (_showEventActions) CellClicked?.Invoke(19);
                else if (_saveLab) ModeClicked?.Invoke(BoardMode.SessionLab);
                else if (_sessionLab || _orderLab) CellClicked?.Invoke(16);
                else if (_showPressure) CellClicked?.Invoke(18);
                else ToggleLangClicked?.Invoke();
            });
        }

        public void SetStageHeading(string title, string stats, string action)
        {
            if (_headerLabel != null) _headerLabel.text = title;
            if (_statsLabel != null) _statsLabel.text = stats;
            _primaryLabel.text = action;
        }

        public void SetStageCell(int index, string label, int size, Color color, bool enabled)
        {
            var text = _cellLabels[index];
            text.fontSize = size;
            text.text = label;
            text.color = color;
            _cellButtons[index].interactable = enabled;
        }

        public void SetDuelHeading(string title, string players)
        {
            if (_headerLabel != null) _headerLabel.text = title;
            if (_statsLabel != null) _statsLabel.text = players;
        }

        public void SetDuelCell(int index, string mark, bool enabled)
        {
            var label = _cellLabels[index];
            label.fontSize = 50;
            label.color = Color.white;
            label.text = mark;
            _cellButtons[index].interactable = enabled;
        }

        // Cache formatted values, not snapshots. Other panels temporarily replace these labels.
        private string _inboxText, _newsText, _strengthText;
        private int _inboxCount, _newsCount, _strengthIndex;
        private static readonly string[] SnakeTiles = { ".", "H", "o", "F" };
        private static readonly string[] CargoTiles = { ".", "P", "B", "D", "#" };
        private static readonly string[] MergeTiles = { ".", "T1", "T2", "T3", "T4", "T5", "T6", "T7", "T8", "T9", "T10", "T11", "T12" };

        private OrbitMergeHudState _lastRender;
        private string _mergeStats;
        public System.Collections.Generic.IReadOnlyList<int> RenderedCells => _lastRender.Cells;
        public int BoardRenderCount { get; private set; }

        public void Render(in OrbitMergeHudState state)
        {
            _vibrationLabel.text = state.Vibrate ? "Buzz: On" : "Buzz: Off";
            if (_strengthText == null || _strengthIndex != (int)state.Strength)
            {
                _strengthIndex = (int)state.Strength;
                _strengthText = state.Strength.ToString();
            }
            _strengthLabel.text = _strengthText;
            if (_inboxText == null || _inboxCount != state.Inbox)
            {
                _inboxCount = state.Inbox;
                _inboxText = $"Inbox {state.Inbox}";
            }
            if (_newsText == null || _newsCount != state.News)
            {
                _newsCount = state.News;
                _newsText = $"News {state.News}";
            }
            _inboxLabel.text = _inboxText;
            _newsLabel.text = _newsText;
            _inboxButton.image.color = state.Inbox > 0 ? new Color(.61f,.18f,.26f) : new Color(.16f,.24f,.34f);
            _newsButton.image.color = state.News > 0 ? new Color(.61f,.18f,.26f) : new Color(.16f,.24f,.34f);
            var forge = state.Mode == BoardMode.Forge;
            _consentLabel.text = state.Mode == BoardMode.Live ? "Forge Duel" : state.ConsentGranted ? "Withdraw Consent" : "Privacy";
            var config = state.Mode == BoardMode.Config;
            var sound = state.Mode == BoardMode.Sound;
            var live = state.Mode == BoardMode.Live;
            var saveLab = state.Mode == BoardMode.SaveLab;
            _saveLab = saveLab;
            _sessionLab = state.Mode == BoardMode.SessionLab;
            var prism = state.Mode == BoardMode.Prism;
            if (saveLab)
            {
                _newsLabel.text = "Prism";
                _newsButton.image.color = _queueButton.image.color;
            }
            var pulse = state.Mode == BoardMode.Pulse;
            var rail = state.Mode == BoardMode.Rail;
            var debugLab = state.Mode == BoardMode.DebugLab;
            _showDebugEntries = debugLab;
            if (debugLab)
            {
                _newsLabel.text = "Cancel UI";
                _newsButton.image.color = _queueButton.image.color;
            }
            var eventLab = state.Mode == BoardMode.EventLab;
            _showEventActions = eventLab;
            _configEntries = config;
            var summit = state.Mode == BoardMode.Summit;
            _summitLab = summit;
            if (summit) _consentLabel.text = "Sim Mode";
            var orderLab = _orderLab = state.Mode == BoardMode.OrderLab;
            var adLab = state.Mode == BoardMode.AdLab;
            _showPressure = sound || (state.Mode == BoardMode.Trail && state.CanUndo);
            _languageLabel.text = orderLab ? "Sync Refunds" : _showPressure ? "Low Mem" : _sessionLab ? "Reenter" : saveLab ? "Sessions" : eventLab ? "Inspect" : live ? "Debug Lab" : debugLab ? "Ad Lab" : _languageText;
            _consentButton.interactable = _interstitialButton.interactable =
                _buyNoAdsButton.interactable = _rewardedAdButton.interactable = !adLab && !orderLab && !eventLab && !_sessionLab && !rail && !pulse && !prism;
            var trail = state.Mode == BoardMode.Trail;
            _trailActive = trail && state.CanUndo;
            _mergeButton.interactable = !trail || !state.TrailTransition;
            _vaultPanel = state.Mode == BoardMode.Vault;
            _flushLabel.text = _vaultPanel ? "User B" : saveLab ? "Race" : config ? "BFF 503" : eventLab ? "Revenue" : debugLab ? "Events" : live ? "Trail" : "Flush";
            var vault = _vaultPanel;
            _devicePanel = state.Mode == BoardMode.Device;
            _queueLabel.text = vault ? "User A" : _devicePanel ? "Open Bar" : config ? "Fetch" : _sessionLab || saveLab ? "Rail Yard" : eventLab ? "Trace" : debugLab ? "Summit" : live ? "Vault" : "Queue";
            var device = _devicePanel;
            if (live || saveLab || debugLab)
            {
                _inboxLabel.text = live ? "Device" : debugLab ? "Boot" : "Pulse";
                _inboxButton.image.color = _queueButton.image.color;
            }
            var panel = rail || _sessionLab || eventLab || summit || orderLab || adLab || device || vault || debugLab || live || sound || config || saveLab;
            if (orderLab) _buyNoAdsButton.interactable = true;
            var ownedPack = state.HasNoAds && !orderLab && !summit && !live && !saveLab;
            if (ownedPack) _buyNoAdsButton.interactable = false;
            _buyLabel.text = orderLab ? "Reserve Pack" : summit ? "Sim Shop +3" : live ? "Save Lab" : saveLab ? "Restore Board" :
                ownedPack ? "No-Ads Owned" : _buyText;
            _showLabEntries = live;
            var beacon = state.Mode == BoardMode.Beacon;
            if (orderLab) _interstitialButton.interactable = _rewardedAdButton.interactable = true;
            _interLabel.text = debugLab ? "Profile" : summit ? "Free +1" : orderLab ? "Resume Grant" : live ? "Beacon" : _interText;
            _rewardLabel.text = orderLab ? "Full on ACK" : debugLab ? "Buffer" : summit ? "Sim Ad +2" : saveLab ? "Host Slots" : live ? "Popup Tour" : _rewardText;
            _undoLabel.text = trail ? "Unload" : saveLab ? "Move A to B" : beacon ? (state.BeaconPaused ? "Resume" : "Pause") : live ? "Config Lab" : config ? "Test Refs" : "Undo (Rewind)";
            _cloudLabel.text = orderLab ? "Check Wallet" : eventLab ? "Host / RAM" : debugLab ? "Order Lab" : _trailActive ? "Trim Pool" : saveLab ? "Cloud Move" : live ? "Sound Lab" : "Cloud Sync CAS";
            _liveLabel.text = live ? "Merge" : "Live Ops";
            var snake = state.Mode == BoardMode.Snake;
            var meteor = state.Mode == BoardMode.Meteor;
            _meteorLabel.text = meteor ? "Merge" : "Meteor";
            var cargo = state.Mode == BoardMode.Cargo;
            _cargoLabel.text = cargo ? "Merge" : "Cargo";
            _redoButton.gameObject.SetActive(cargo);
            _rewardedAdButton.gameObject.SetActive(!cargo);
            var merge = state.Mode == BoardMode.Merge;
            bool memory = state.Mode == BoardMode.Memory, lights = state.Mode == BoardMode.Lights;
            _modeLabel.text = state.Mode == BoardMode.Duel ? "Merge" : "Line Duel";
            _memoryLabel.text = memory ? "Merge" : "Memory";
            _lightsLabel.text = lights ? "Merge" : "Lights Out";
            if (state.StageNumber == 0) _primaryLabel.text = trail ? (_trailActive ? "Restart" : "Back to Merge") : forge ? (state.Finished ? "Continue" : "Restart") : panel ? "Back to Merge" : meteor ? (state.Finished ? "Continue" : "Restart") : merge ? "Merge Pair" : cargo ? (state.Finished ? "Next Level" : "Restart") : "New Round";
            _undoButton.gameObject.SetActive(_trailActive || merge || cargo || live || beacon || saveLab || config);
            _cloudSyncButton.gameObject.SetActive(orderLab || eventLab || debugLab || _trailActive || merge || live || saveLab);
            if (_statusLabel != null)
                _statusLabel.text = state.Status ?? string.Empty;
            var previous = _lastRender;
            _lastRender = state;
            if (state.Mode == BoardMode.Duel || state.StageNumber > 0) return;
            if (_headerLabel != null)
                _headerLabel.text = rail ? "Rail Yard   /   Tap top then track or Ship" : _sessionLab ? "Sessions   /   Local accounts" : eventLab ? "Events   /   Local observers only" : summit ? "Summit   /   Reach 15   /   Practice gear" : orderLab ? "Order Lab   /   Test store only" : adLab ? "Ad Lab   /   Simulation only" : device ? "Device   /   Number Rush" : trail ? "Trail   /   Load or Slide" : vault ? "Vault   /   Simulated fuel   /   Spend 2" : forge ? "Forge Duel   /   Plan three skills" : debugLab ? "Debug Lab   /   Simulated time" : saveLab ? "Save Lab   /   Slots + Cloud Race" : beacon ? "Beacon   /   Chase the signal" : config ? "Config Lab   /   Meteor" : sound ? "Sound Lab   /   Local assets" : live ? "Live Ops   /   Local demo" : snake ? "Snake   /   Step by step" : meteor ? "Meteor Defense" : cargo ? "Cargo   /   Push the box" :
                    $"{state.Title} [{state.Language}]   /   Home {state.Unread}";
            if (_statsLabel != null)
            {
                if (merge && (_mergeStats == null || previous.Mode != state.Mode ||
                    previous.Score != state.Score || previous.TargetScore != state.TargetScore ||
                    previous.Coins != state.Coins || previous.PaidGems != state.PaidGems ||
                    previous.HasNoAds != state.HasNoAds || previous.ConsentGranted != state.ConsentGranted))
                    _mergeStats = $"Score: {state.Score}/{state.TargetScore} | Coins: {state.Coins} | PaidGems: {state.PaidGems} | NoAds: {state.HasNoAds} | Consent: {state.ConsentGranted}";
                _statsLabel.text = merge ? _mergeStats : state.RoundStats;
            }
            if (_undoButton != null)
                _undoButton.interactable = beacon ? !state.Finished : saveLab || live || config || state.CanUndo;

            if (_cellLabels != null && state.Cells != null)
            {
                if (previous.Mode == state.Mode && previous.Finished == state.Finished &&
                    previous.BeaconPaused == state.BeaconPaused && ReferenceEquals(previous.Cells, state.Cells))
                    return;
                BoardRenderCount++;
                var n = Math.Min(_cellLabels.Length, state.Cells.Count);
                for (var i = 0; i < n; i++)
                {
                    var cell = state.Cells[i];
                    if (summit)
                    {
                        _cellLabels[i].fontSize = 33;
                        _cellLabels[i].text = i >= 12 ? SummitActions[i - 12] :
                            (i < 4 ? "Walk" : i < 8 ? "R" + SummitRoutes.Cost(i) : "F1") + "\n+" + SummitRoutes.Gain(i);
                        _cellLabels[i].color = cell == 3 ? Color.green : cell == 2 ? Color.yellow :
                            cell == 0 ? Color.gray : i < 12 ? Color.cyan : Color.white;
                        _cellButtons[i].interactable = cell == 1 || cell == 2;
                        continue;
                    }
                    if (trail)
                    {
                        _cellLabels[i].fontSize = 34;
                        _cellLabels[i].text = cell < 0 ? (i == 0 ? "Load" : i == 1 ? "Abort" : i == 2 ? "Slide" : "") : TrailTiles[cell];
                        _cellLabels[i].color = cell == 1 || cell == 3 ? Color.yellow : cell == 2 ? Color.gray :
                            cell == 4 || cell < 0 ? Color.cyan : Color.white;
                        _cellButtons[i].interactable = cell < 0 ? i < 3 : !state.Finished && (cell == 0 || cell == 3);
                        continue;
                    }
                    if (rail)
                    {
                        _cellButtons[i].interactable = true;
                        _cellLabels[i].fontSize = i >= 12 ? 31 : 48;
                        _cellLabels[i].text = i >= 12 ? (i == 15 && cell == 1 ? "Next" : RailActions[i - 12]) :
                            cell < 0 ? "[" + RailTiles[-cell] + "]" : RailTiles[cell];
                        _cellLabels[i].color = i >= 12 ? (i == 12 ? Color.cyan : Color.white) : RailColors[Mathf.Abs(cell)];
                        continue;
                    }
                    if (forge)
                    {
                        _cellLabels[i].fontSize = 31;
                        _cellLabels[i].text = i >= 4 && i < 7 ? Slots[cell] :
                            i == 7 ? "Hit " + cell : ForgeLabels[i];
                        _cellLabels[i].color = i == 7 || i == 15 ? new Color(1f,.5f,.42f) :
                            i == 14 || (i >= 4 && i < 7 && cell > 0) ? Color.yellow :
                            i >= 8 && i < 12 ? Color.cyan : Color.white;
                        _cellButtons[i].interactable = i >= 8 && !state.Finished;
                        continue;
                    }
                    _cellLabels[i].fontSize = panel || beacon ? 32 : 50;
                    _cellButtons[i].interactable = device ? cell > 0 : beacon ? !state.Finished && !state.BeaconPaused : panel || !merge && !state.Finished && (meteor ? i >= 12 : snake || cargo);
                    _cellLabels[i].color = beacon ? (cell == 1 ? Color.yellow : cell == 2 ? Color.cyan : Color.gray) : panel ? (i < 4 ? Color.cyan : i >= 8 && i < 12 ? Color.yellow : Color.white) :
                        snake ? (cell == 3 ? Color.yellow : cell == 1 ? Color.cyan : cell == 2 ? Color.green : Color.gray) :
                        meteor ? (cell > 0 ? new Color(1f, .56f, .28f) : cell < 0 ? Color.cyan : Color.gray) :
                        Color.white;
                    _cellLabels[i].text = _sessionLab ? SessionActions[i] : eventLab ? EventActions[i] : orderLab ? OrderActions[i] : adLab ? AdActions[i] : device ? (i < 8 ? DevicePanel.Actions[i] : cell == 0 ? "" : cell.ToString()) : vault ? VaultActions[i] : debugLab ? DebugActions[i] : saveLab ? SaveActions[i] : beacon ? (cell == 1 ? "GO" : cell == 2 ? "NEXT" : ".") : config ? ConfigPanel.Labels[i] : sound ? SoundPanel.Labels[i] : live ? LiveOpsPanel.Labels[i] : snake ? SnakeTiles[cell] : meteor ? (cell < 0 ? "^" : cell == 0 ? "." : cell.ToString()) :
                        cargo ? CargoTiles[cell] :
                        cell <= 0 ? "." : cell < MergeTiles.Length ? MergeTiles[cell] : "T" + cell;
                }
            }
        }

        public void SetVisible(bool visible)
        {
            if (_group == null) _group = GetComponent<CanvasGroup>();
            if (_group != null)
            {
                _group.alpha = visible ? 1f : 0f;
                _group.interactable = visible;
                _group.blocksRaycasts = visible;
            }
        }

        public void DestroyView()
        {
            if (this != null && gameObject != null) Destroy(gameObject);
        }
    }
}
