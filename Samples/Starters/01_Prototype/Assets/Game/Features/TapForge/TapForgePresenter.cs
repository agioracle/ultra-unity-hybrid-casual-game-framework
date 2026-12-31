using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;
using HCGF.UI;

namespace Game.Features.TapForge
{
    /// <summary>
    /// Auto-wired v2 WindowPresenter. Address defaults to "ui/tapforge".
    /// </summary>
    [HcgfWindow(Layer = UILayer.Main, Cache = true, CloseOnBack = false)]
    public sealed class TapForgePresenter : WindowPresenter<TapForgeView>
    {
        private readonly TapForgeUseCase _game;

        public TapForgePresenter(TapForgeUseCase game) => _game = game;

        protected override UniTask OnOpenAsync(CancellationToken ct)
        {
#if UNITY_5_3_OR_NEWER
            BindClick(View.ClearStageButton, () => Refresh(_game.ClearStage().Succeeded ? "Stage cleared!" : "Save busy"));
            BindClick(View.DailyBonusButton, () => Refresh(_game.ClaimDailyBonus().Succeeded ? "+50 daily coins!" : "Already claimed"));
            BindClick(View.UpgradeButton, () => Refresh(_game.UpgradeForge().Succeeded ? "Forge upgraded!" : "Not enough coins"));
#endif
            Refresh("Ready to forge");
            return UniTask.CompletedTask;
        }

        private void Refresh(string status) =>
            View?.Render(_game.Stage, _game.Coins, _game.ForgeLevel, _game.CanClaimDaily, status);
    }
}
