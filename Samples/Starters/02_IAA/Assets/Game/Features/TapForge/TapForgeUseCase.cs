using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

namespace Game.Features.TapForge
{
    /// <summary>
    /// Stage 2 (IAA) UseCase: keeps 100% of 01_Prototype intact and adds 3 concise IAds + IPrivacy methods.
    /// Frozen quotes, two-phase idempotent fulfillment, fail-closed privacy, and 12-rule interstitial policy run automatically.
    /// </summary>
    [HcgfFeature]
    public sealed class TapForgeUseCase
    {
        private readonly IGameSave _save;
        private readonly IWallet _wallet;
        private readonly IClock _clock;
        private readonly IAds _ads;
        private readonly IPrivacy _consent;

        public TapForgeUseCase(IGameSave save, IWallet wallet, IClock clock, IAds ads, IPrivacy consent)
        {
            _save = save;
            _wallet = wallet;
            _clock = clock;
            _ads = ads;
            _consent = consent;
        }

        public int Stage => _save.Read<TapForgeSave>().Stage + 1;
        public long Coins => _wallet.Get("coins");
        public bool ConsentGranted => _consent.AllowsThirdPartySdks;

        public void GrantPrivacyConsent(bool personalized)
            => _consent.ApplyDecision(personalized ? ConsentState.GrantedPersonalized : ConsentState.GrantedNonPersonalized);

        public async UniTask<OperationResult> ClearStageAsync(CancellationToken ct = default)
        {
            var nextStage = Stage;
            var reward = TapForgeRules.StageRewardCoins(nextStage);
            var res = _save.Commit(tx =>
            {
                tx.Edit<TapForgeSave>().Stage = nextStage;
                tx.Grant("coins", reward, reason: "stage_clear");
            }, idempotencyKey: $"stage:clear:{nextStage}");

            if (res.Succeeded)
                await _ads.TryShowInterstitialAsync("stage_clear", ct: ct);
            return res;
        }

        public UniTask<OperationResult> WatchRewardedBonusAsync(CancellationToken ct = default)
            => _ads.ShowRewardedAsync("double_coins", Reward.Of("coins", 100), ct);
    }
}
