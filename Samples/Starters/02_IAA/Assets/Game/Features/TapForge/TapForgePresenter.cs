using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;
#if UNITY_5_3_OR_NEWER
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#endif

namespace Game.Features.TapForge
{
#if UNITY_5_3_OR_NEWER
    public sealed class TapForgeView : ViewBase
    {
        [SerializeField] private TMP_Text _headerText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _clearStageButton;
        [SerializeField] private Button _watchAdButton;
        [SerializeField] private Button _consentButton;

        public Button ClearStageButton => _clearStageButton;
        public Button WatchAdButton => _watchAdButton;
        public Button ConsentButton => _consentButton;
        public string LastStatus { get; private set; }

        public void Render(int stage, long coins, bool consentGranted, string status)
        {
            LastStatus = status;
            if (_headerText != null) _headerText.text = $"Stage {stage} | Coins {coins} | Consent: {(consentGranted ? "ON" : "OFF")}";
            if (_statusText != null) _statusText.text = status ?? string.Empty;
        }
    }
#else
    public sealed class TapForgeView : IWindowView
    {
        public string LastStatus { get; private set; }
        public void Render(int stage, long coins, bool consentGranted, string status) => LastStatus = status;
        public void SetVisible(bool visible) { }
        public void DestroyView() { }
    }
#endif

    [HcgfWindow(Layer = UILayer.Main, Cache = true, CloseOnBack = false)]
    public sealed class TapForgePresenter : WindowPresenter<TapForgeView>
    {
        private readonly TapForgeUseCase _game;

        public TapForgePresenter(TapForgeUseCase game) => _game = game;

        protected override UniTask OnOpenAsync(CancellationToken ct)
        {
#if UNITY_5_3_OR_NEWER
            BindClick(View.ConsentButton, () =>
            {
                _game.GrantPrivacyConsent(personalized: false);
                Refresh(_game.ConsentGranted ? "Non-personalized ads allowed" : "Consent not saved");
            });
            BindClickAsync(View.ClearStageButton, async token =>
            {
                var res = await _game.ClearStageAsync(token);
                Refresh(res.Succeeded ? "Stage cleared!" : "Clear: " + res.Reason);
            });
            BindClickAsync(View.WatchAdButton, OnWatchRewardedAsync);
#endif
            Refresh("Ready (IAA)");
            return UniTask.CompletedTask;
        }

        public async UniTask OnWatchRewardedAsync(CancellationToken ct)
        {
            var res = await _game.WatchRewardedBonusAsync(ct);
            Refresh(res.Succeeded ? "Ad reward +100 coins!" : "Ad: " + res.Reason);
        }

        private void Refresh(string status) =>
            View?.Render(_game.Stage, _game.Coins, _game.ConsentGranted, status);
    }
}
