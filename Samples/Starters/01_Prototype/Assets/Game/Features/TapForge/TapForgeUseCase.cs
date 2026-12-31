using Game.Core;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

namespace Game.Features.TapForge
{
    /// <summary>
    /// Stage 1 (Prototype) UseCase: auto-wired via [HcgfFeature].
    /// Uses IGameSave + IWallet from Day 1 so upgrading to IAA / Hybrid requires ZERO rewrites.
    /// </summary>
    [HcgfFeature]
    public sealed class TapForgeUseCase
    {
        private readonly IGameSave _save;
        private readonly IWallet _wallet;
        private readonly IClock _clock;

        public TapForgeUseCase(IGameSave save, IWallet wallet, IClock clock)
        {
            _save = save;
            _wallet = wallet;
            _clock = clock;
        }

        public int Stage => _save.Read<TapForgeSave>().Stage + 1;
        public long Coins => _wallet.Get("coins");
        public long ForgeLevel => _wallet.Get("forge.level");
        public bool CanClaimDaily => _clock.UtcDayIndex() > _save.Read<TapForgeSave>().LastDailyClaimDay;

        public OperationResult ClearStage()
        {
            var nextStage = Stage;
            var reward = TapForgeRules.StageRewardCoins(nextStage);
            return _save.Commit(tx =>
            {
                tx.Edit<TapForgeSave>().Stage = nextStage;
                tx.Grant("coins", reward, reason: "stage_clear");
            }, idempotencyKey: $"stage:clear:{nextStage}");
        }

        public OperationResult ClaimDailyBonus()
        {
            var today = _clock.UtcDayIndex();
            if (!CanClaimDaily)
                return OperationResult.Rejected(ErrorCode.ConditionNotMet);

            return _save.Commit(tx =>
            {
                tx.Edit<TapForgeSave>().LastDailyClaimDay = today;
                tx.Grant("coins", 50, reason: "daily_bonus");
            }, idempotencyKey: $"daily:{today}");
        }

        public OperationResult UpgradeForge()
        {
            var nextLevel = ForgeLevel + 1;
            var cost = TapForgeRules.UpgradeCostCoins(ForgeLevel);
            return _wallet.Exchange(
                costItemId: "coins", costAmount: cost,
                rewardItemId: "forge.level", rewardAmount: 1,
                reason: "forge_upgrade",
                idempotencyKey: $"forge:lv:{nextLevel}");
        }
    }
}
