namespace Game.Core
{
    public static class TapForgeRules
    {
        public static long StageRewardCoins(int stage) => 20L * (stage < 1 ? 1 : stage);
        public static long UpgradeCostCoins(long currentLevel) => 25L * (currentLevel + 1);
    }
}
