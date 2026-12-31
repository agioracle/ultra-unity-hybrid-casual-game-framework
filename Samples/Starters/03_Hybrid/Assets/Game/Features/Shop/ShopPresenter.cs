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

namespace Game.Features.Shop
{
#if UNITY_5_3_OR_NEWER
    public sealed class ShopView : ViewBase
    {
        [SerializeField] private TMP_Text _priceText;
        [SerializeField] private TMP_Text _gemsText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _buyNoAdsButton;
        [SerializeField] private Button _buyGemsButton;
        [SerializeField] private Button _restoreButton;
        [SerializeField] private Button _closeButton;

        public Button BuyNoAdsButton => _buyNoAdsButton;
        public Button BuyGemsButton => _buyGemsButton;
        public Button RestoreButton => _restoreButton;
        public Button CloseButton => _closeButton;
        public string LastStatus { get; private set; }

        public void Render(string noAdsPrice, bool hasNoAds, long paidGems, string status)
        {
            LastStatus = status;
            if (_priceText != null) _priceText.text = hasNoAds ? "No-Ads Owned" : $"No-Ads ({noAdsPrice})";
            if (_gemsText != null) _gemsText.text = $"Paid Gems: {paidGems}";
            if (_statusText != null) _statusText.text = status ?? string.Empty;
            if (_buyNoAdsButton != null) _buyNoAdsButton.interactable = !hasNoAds;
        }
    }
#else
    public sealed class ShopView : IWindowView
    {
        public string LastStatus { get; private set; }
        public void Render(string noAdsPrice, bool hasNoAds, long paidGems, string status) => LastStatus = status;
        public void SetVisible(bool visible) { }
        public void DestroyView() { }
    }
#endif

    [HcgfWindow(Layer = UILayer.Popup, Cache = true, CloseOnBack = true)]
    public sealed class ShopPresenter : WindowPresenter<ShopView>
    {
        private readonly ShopUseCase _shop;
        private readonly IUI _ui;

        public ShopPresenter(ShopUseCase shop, IUI ui)
        {
            _shop = shop;
            _ui = ui;
        }

        protected override UniTask OnOpenAsync(CancellationToken ct)
        {
#if UNITY_5_3_OR_NEWER
            BindCommercialClickAsync(View.BuyNoAdsButton, () => _shop.BuyNoAdsAsync(),
                res => Refresh(res.Succeeded ? "Ads removed!" : "Purchase: " + res.Reason));
            BindCommercialClickAsync(View.BuyGemsButton, () => _shop.BuyGemsAsync(),
                res => Refresh(res.Succeeded ? "Gems credited!" : "Purchase: " + res.Reason));
            BindCommercialClickAsync(View.RestoreButton, () => _shop.RestorePurchasesAsync(),
                res => Refresh(res.Succeeded ? "Restored!" : "Restore: " + res.Reason));
            BindClick(View.CloseButton, OnClose);
#endif
            Refresh("Welcome to Shop");
            return UniTask.CompletedTask;
        }

        public async UniTask OnBuyNoAdsAsync(CancellationToken ct)
        {
            var res = await _shop.BuyNoAdsAsync(ct);
            Refresh(res.Succeeded ? "Ads removed!" : "Purchase: " + res.Reason);
        }

        public async UniTask OnBuyGemsAsync(CancellationToken ct)
        {
            var res = await _shop.BuyGemsAsync(ct);
            Refresh(res.Succeeded ? "Gems credited!" : "Purchase: " + res.Reason);
        }

        public async UniTask OnRestoreAsync(CancellationToken ct)
        {
            var res = await _shop.RestorePurchasesAsync(ct);
            Refresh(res.Succeeded ? "Restored!" : "Restore: " + res.Reason);
        }

        public void OnClose() => _ui.Close<ShopPresenter>();

        private void Refresh(string status) =>
            View?.Render(_shop.NoAdsOffer.DisplayPrice, _shop.HasNoAds, _shop.PaidGems, status);
    }
}
