using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;

namespace Game.Features.Shop
{
    public sealed class ShopView : IWindowView
    {
        public string LastStatus { get; private set; }
        public void Render(string noAdsPrice, bool hasNoAds, long paidGems, string status) => LastStatus = status;
        public void SetVisible(bool visible) { }
        public void DestroyView() { }
    }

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
            Refresh("Welcome to Shop");
            return UniTask.CompletedTask;
        }

        public async UniTask OnBuyNoAdsAsync(CancellationToken ct)
        {
            var res = await _shop.BuyNoAdsAsync(ct);
            Refresh(res.Succeeded ? "Ads removed!" : "Purchase: " + res.Reason);
        }

        public void OnClose() => _ui.Close<ShopPresenter>();

        private void Refresh(string status) =>
            View?.Render(_shop.NoAdsOffer.DisplayPrice, _shop.HasNoAds, _shop.PaidGems, status);
    }
}
