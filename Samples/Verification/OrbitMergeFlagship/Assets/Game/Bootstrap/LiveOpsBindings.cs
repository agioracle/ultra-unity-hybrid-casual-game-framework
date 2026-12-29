using Game.Features.BattlePass;
using Game.Features.CheckIn;
using Game.Features.LimitedEvent;
using Game.Features.Offer;
using Game.Features.OrbitMerge;
using Game.Features.Quest;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

namespace Game.Bootstrap
{
    // Only the composition root knows all five feature implementations.
    internal sealed class LiveOpsBindings : ILiveOps
    {
        private readonly CheckInService _check;
        private readonly QuestService _quest;
        private readonly OfficialBattlePassService _pass;
        private readonly LimitedEventService _festival;
        private readonly OfferService _gift;
        private readonly IEntitlementQuery _rights;
        private const string Daily = "orbit.clear";
        private const string Festival = "meteor.launch";

        public static void Register(IServiceRegistrar registrar)
        {
            CheckInFeatureRegistration.Register(registrar);
            QuestFeatureRegistration.Register(registrar);
            BattlePassFeatureRegistration.Register(registrar);
            LimitedEventFeatureRegistration.Register(registrar);
            OfferFeatureRegistration.Register(registrar);
            registrar.RegisterFactory<ILiveOps>(r => new LiveOpsBindings(r));
        }

        private LiveOpsBindings(IServiceResolver r)
        {
            // The templates support progress-only use, but this sample must grant rewards.
            r.Resolve<IRewardFulfillmentPort>();
            _check = r.Resolve<CheckInService>();
            _quest = r.Resolve<QuestService>();
            _pass = r.Resolve<OfficialBattlePassService>();
            _festival = r.Resolve<LimitedEventService>();
            _gift = r.Resolve<OfferService>();
            _rights = r.Resolve<IEntitlementQuery>();
        }

        public int Progress => _quest.GetProgress(Daily, QuestPeriod.Daily);
        public int Points => _pass.Points;
        public int Season => _pass.SeasonId;
        public long Score => _festival.GetScore(Festival);
        public int Days => _check.ClaimedDays;
        public int Gifts => _gift.GetPurchaseCount("daily.gift", 1);
        public string Phase(TimeRange range, long grace) => _festival.EvaluatePhase(range, grace).ToString();
        public OperationResult Check(OperationId id) => _check.ClaimToday(RewardSpec.Local("coins", 10), id);
        public OperationResult Quest(OperationId id) => _quest.Claim(Daily, 2, RewardSpec.Local("coins", 20), id, QuestPeriod.Daily);
        public OperationResult Gift(TimeRange day, OperationId id) =>
            _gift.RedeemOffer("daily.gift", day, 1, RewardSpec.Local("coins", 5), id, resetPeriodDays: 1);
        public OperationResult Tier(bool premium, OperationId id)
        {
            if (premium)
            {
                var sync = _pass.SyncPremiumWithEntitlement(_rights.HasEntitlement);
                if (!sync.Succeeded) return sync;
            }
            return _pass.ClaimTier(1, premium, RewardSpec.Local("coins", premium ? 50 : 30), id);
        }

        public OperationResult Prize(TimeRange range, long grace, OperationId id) =>
            _festival.ClaimMilestone(Festival, range, grace, 2, RewardSpec.Local("coins", 40), id);
        public OperationResult AddQuest() => _quest.AddProgress(Daily, 1, QuestPeriod.Daily);
        public OperationResult AddPoints() => _pass.AddPoints(50);
        public OperationResult AddScore(TimeRange range) => _festival.RecordScore(Festival, range, 1);
    }
}
