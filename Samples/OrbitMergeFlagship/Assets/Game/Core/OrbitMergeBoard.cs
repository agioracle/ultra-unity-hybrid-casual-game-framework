using System;
using HCGF.Kernel.Collections;

namespace Game.Core
{
    public struct BoardSnapshot
    {
        public int Score;
        public int Merges;
        public int C0, C1, C2, C3, C4, C5, C6, C7, C8, C9, C10, C11, C12, C13, C14, C15;
    }

    /// <summary>
    /// Pure C# 4x4 Orbit Merge core board logic (zero UnityEngine, zero VContainer, zero R3).
    /// Demonstrates deterministic merge rules + zero-GC RewindBuffer undo.
    /// </summary>
    public sealed class OrbitMergeBoard
    {
        public const int Width = 4;
        public const int Height = 4;
        public const int CellCount = Width * Height;

        private readonly int[] _cells = new int[CellCount];
        private readonly RewindBuffer<BoardSnapshot> _rewind = new RewindBuffer<BoardSnapshot>(32);

        public int Score { get; private set; }
        public int TotalMerges { get; private set; }
        public bool CanUndo => _rewind.Count > 1;

        public OrbitMergeBoard()
        {
            ResetSeed();
        }

        public void ResetSeed()
        {
            Array.Clear(_cells, 0, _cells.Length);
            Score = 0;
            TotalMerges = 0;
            _cells[0] = 1;
            _cells[1] = 1;
            _cells[2] = 1;
            _cells[3] = 2;
            _rewind.Clear();
            _rewind.Record(Capture());
        }

        public int GetCell(int idx) => idx >= 0 && idx < CellCount ? _cells[idx] : 0;

        public void SetCell(int idx, int tier)
        {
            if (idx >= 0 && idx < CellCount)
                _cells[idx] = tier < 0 ? 0 : tier;
        }

        public void LoadState(int score, int merges, int[] cells)
        {
            Score = Math.Max(0, score);
            TotalMerges = Math.Max(0, merges);
            Array.Clear(_cells, 0, _cells.Length);
            if (cells != null)
            {
                var n = Math.Min(CellCount, cells.Length);
                for (var i = 0; i < n; i++) _cells[i] = Math.Max(0, cells[i]);
            }
            _rewind.Clear();
            _rewind.Record(Capture());
        }

        public bool TryMerge(int fromIdx, int toIdx, out int nextTier, out int pointsEarned)
        {
            nextTier = 0;
            pointsEarned = 0;
            if (fromIdx < 0 || fromIdx >= CellCount || toIdx < 0 || toIdx >= CellCount || fromIdx == toIdx)
                return false;
            var a = _cells[fromIdx];
            var b = _cells[toIdx];
            if (a <= 0 || a != b) return false;

            nextTier = b + 1;
            pointsEarned = nextTier * 15;
            _cells[toIdx] = nextTier;
            _cells[fromIdx] = 0;
            Score += pointsEarned;
            TotalMerges++;
            SpawnIfFree();
            _rewind.Record(Capture());
            return true;
        }

        public bool TryMergeFirstMatchingPair(out int nextTier, out int pointsEarned)
        {
            for (var i = 0; i < CellCount; i++)
            {
                if (_cells[i] <= 0) continue;
                for (var j = i + 1; j < CellCount; j++)
                {
                    if (_cells[i] == _cells[j])
                        return TryMerge(i, j, out nextTier, out pointsEarned);
                }
            }
            // Spawn a pair so the board never soft-locks in casual play
            SpawnIfFree();
            nextTier = 0;
            pointsEarned = 0;
            return false;
        }

        public bool TryUndo()
        {
            if (!_rewind.TryUndo(out var prev)) return false;
            Restore(in prev);
            return true;
        }

        private void SpawnIfFree()
        {
            for (var i = 0; i < CellCount; i++)
            {
                if (_cells[i] == 0)
                {
                    _cells[i] = 1;
                    return;
                }
            }
        }

        private BoardSnapshot Capture() => new BoardSnapshot
        {
            Score = Score,
            Merges = TotalMerges,
            C0 = _cells[0], C1 = _cells[1], C2 = _cells[2], C3 = _cells[3],
            C4 = _cells[4], C5 = _cells[5], C6 = _cells[6], C7 = _cells[7],
            C8 = _cells[8], C9 = _cells[9], C10 = _cells[10], C11 = _cells[11],
            C12 = _cells[12], C13 = _cells[13], C14 = _cells[14], C15 = _cells[15]
        };

        private void Restore(in BoardSnapshot s)
        {
            Score = s.Score;
            TotalMerges = s.Merges;
            _cells[0] = s.C0; _cells[1] = s.C1; _cells[2] = s.C2; _cells[3] = s.C3;
            _cells[4] = s.C4; _cells[5] = s.C5; _cells[6] = s.C6; _cells[7] = s.C7;
            _cells[8] = s.C8; _cells[9] = s.C9; _cells[10] = s.C10; _cells[11] = s.C11;
            _cells[12] = s.C12; _cells[13] = s.C13; _cells[14] = s.C14; _cells[15] = s.C15;
        }
    }
}
