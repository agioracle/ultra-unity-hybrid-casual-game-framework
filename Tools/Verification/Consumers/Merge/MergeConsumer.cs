using System;
using HCGF.Kernel.Math;
using HCGF.Kit.Grid;

namespace HCGF.Verification.Consumers
{
    /// <summary>Genre 1: Merge (pure C# Grid2D merge board & flood-fill combo scoring).</summary>
    public sealed class MergeConsumerCore
    {
        public Grid2D<int> Grid { get; } = new Grid2D<int>(4, 4);
        public int[] Cells { get; } = new int[16];
        public long Score { get; private set; }

        public bool TryMerge(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= Cells.Length || b >= Cells.Length) return false;
            if (Cells[a] <= 0 || Cells[a] != Cells[b]) return false;
            var nextTier = Cells[a] + 1;
            Cells[a] = 0;
            Cells[b] = nextTier;
            Grid.Set(a % 4, a / 4, 0);
            Grid.Set(b % 4, b / 4, nextTier);
            Score = SafeMath.SaturatingAdd(Score, nextTier * 10L);
            return true;
        }

        public int CountConnectedSameTier(int x, int y)
        {
            Span<GridCoord> buf = stackalloc GridCoord[16];
            return Grid.FloodFill(x, y, (orig, cand) => orig > 0 && orig == cand, buf);
        }
    }
}
