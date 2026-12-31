namespace Game.Core
{
    /// <summary>
    /// Pure C# gameplay rules (noEngineReferences: true). Deterministic and unit-testable outside Unity.
    /// </summary>
    public static class TapForgeRules
    {
        public static long StageRewardCoins(int stage) => 20L * (stage < 1 ? 1 : stage);
        public static long UpgradeCostCoins(long currentLevel) => 25L * (currentLevel + 1);
    }
}
