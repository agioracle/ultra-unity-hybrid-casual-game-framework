using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.UI;

namespace Game.Features.TapForge
{
    public sealed class TapForgeView : IWindowView
    {
        public string LastStatus { get; private set; }
        public void Render(int stage, long coins, bool consentGranted, string status) => LastStatus = status;
        public void SetVisible(bool visible) { }
        public void DestroyView() { }
    }

    [HcgfWindow(Layer = UILayer.Main, Cache = true, CloseOnBack = false)]
    public sealed class TapForgePresenter : WindowPresenter<TapForgeView>
    {
        private readonly TapForgeUseCase _game;

        public TapForgePresenter(TapForgeUseCase game) => _game = game;

        protected override UniTask OnOpenAsync(CancellationToken ct)
        {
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
