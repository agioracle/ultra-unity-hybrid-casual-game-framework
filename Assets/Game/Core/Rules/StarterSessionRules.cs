using HCGF.Kernel.Math;

namespace Game.Core.Rules
{
    public readonly struct ClearRewardOutcome
    {
        public int NextLevel { get; }
        public long RewardCoins { get; }

        public ClearRewardOutcome(int nextLevel, long rewardCoins)
        {
            NextLevel = nextLevel;
            RewardCoins = rewardCoins;
        }
    }

    /// <summary>
    /// Pure C# domain rule inside Game.Core (noEngineReferences: true, zero Unity/DI/SDK coupling).
    /// </summary>
    public sealed class StarterSessionRules
    {
        public ClearRewardOutcome EvaluateLevelClear(int currentLevel)
        {
            var safeLevel = currentLevel < 1 ? 1 : currentLevel;
            var reward = SafeMath.SaturatingAdd(50, (long)safeLevel * 25);
            return new ClearRewardOutcome(safeLevel + 1, reward);
        }
    }
}
