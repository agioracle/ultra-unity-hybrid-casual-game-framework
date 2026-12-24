using HCGF.Kit.Grid;
using HCGF.Kit.Rewind;

namespace HCGF.Verification.Consumers
{
    /// <summary>Genre 4: Puzzle (uses zero-GC HCGF.Kit.Rewind + Grid2D for undo & branch-on-move).</summary>
    public sealed class PuzzleConsumerCore
    {
        public struct BoardSnapshot { public int CursorX; public int CursorY; public int MovesLeft; }
        private readonly RewindBuffer<BoardSnapshot> _rewind = new RewindBuffer<BoardSnapshot>(32);
        public Grid2D<int> Board { get; } = new Grid2D<int>(6, 6);
        public BoardSnapshot Current { get; private set; } = new BoardSnapshot { CursorX = 0, CursorY = 0, MovesLeft = 10 };

        public PuzzleConsumerCore() => _rewind.Record(Current);

        public bool Move(int dx, int dy)
        {
            if (Current.MovesLeft <= 0) return false;
            Current = new BoardSnapshot { CursorX = Current.CursorX + dx, CursorY = Current.CursorY + dy, MovesLeft = Current.MovesLeft - 1 };
            _rewind.Record(Current);
            return true;
        }

        public bool Undo()
        {
            if (!_rewind.TryUndo(out var prev)) return false;
            Current = prev;
            return true;
        }
    }
}
