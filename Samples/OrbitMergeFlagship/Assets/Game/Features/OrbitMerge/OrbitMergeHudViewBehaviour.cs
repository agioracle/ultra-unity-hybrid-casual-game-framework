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

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            if (_mergeButton != null) _mergeButton.onClick.AddListener(() => MergeClicked?.Invoke());
            if (_undoButton != null) _undoButton.onClick.AddListener(() => UndoClicked?.Invoke());
            if (_consentButton != null) _consentButton.onClick.AddListener(() => ConsentClicked?.Invoke());
            if (_rewardedAdButton != null) _rewardedAdButton.onClick.AddListener(() => RewardedAdClicked?.Invoke());
            if (_interstitialButton != null) _interstitialButton.onClick.AddListener(() => InterstitialClicked?.Invoke());
            if (_buyNoAdsButton != null) _buyNoAdsButton.onClick.AddListener(() => BuyNoAdsClicked?.Invoke());
            if (_cloudSyncButton != null) _cloudSyncButton.onClick.AddListener(() => CloudSyncClicked?.Invoke());
            if (_toggleLangButton != null) _toggleLangButton.onClick.AddListener(() => ToggleLangClicked?.Invoke());
        }

        public void Render(in OrbitMergeHudState state)
        {
            if (_headerLabel != null)
                _headerLabel.text = $"{state.Title} [{state.Language}]";
            if (_statsLabel != null)
                _statsLabel.text = $"Score: {state.Score}/{state.TargetScore} | Coins: {state.Coins} | PaidGems: {state.PaidGems} | NoAds: {state.HasNoAds} | Consent: {state.ConsentGranted}";
            if (_statusLabel != null)
                _statusLabel.text = state.Status ?? string.Empty;
            if (_undoButton != null)
                _undoButton.interactable = state.CanUndo;

            if (_cellLabels != null && state.Cells != null)
            {
                var n = Math.Min(_cellLabels.Length, state.Cells.Length);
                for (var i = 0; i < n; i++)
                    if (_cellLabels[i] != null)
                        _cellLabels[i].text = state.Cells[i] > 0 ? "T" + state.Cells[i] : ".";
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
