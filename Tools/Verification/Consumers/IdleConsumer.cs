using HCGF.Kernel.Time;
using HCGF.Kit.Attributes;

namespace HCGF.Verification.Consumers
{
    /// <summary>Genre 2: Idle (pure C# offline production via OfflineRegenClock + AttributeSet multipliers).</summary>
    public sealed class IdleConsumerCore
    {
        public const int AttrProductionRate = 0;
        public AttributeSet Stats { get; } = new AttributeSet(2);

        public IdleConsumerCore()
        {
            Stats.SetBase(AttrProductionRate, 10f, 1f, 10000f);
        }

        public long CollectOfflineProduction(long stored, long cap, long lastMs, long nowMs, long tickMs)
            => OfflineRegenClock.Compute(stored, cap, lastMs, nowMs, tickMs).Gained;

        public void ApplyBoostBuff(float pctBonus, float durationSec)
            => Stats.AddModifier(AttrProductionRate, sourceId: 100, ModifierOp.PercentAdd, pctBonus, durationSec);
    }
}
