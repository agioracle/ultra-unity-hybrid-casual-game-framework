using System;
using HCGF.Kernel.Collections;

namespace Game.Core
{
    /// <summary>Each fuse fires once. Zero is both a spent fuse and a guard against cycles.</summary>
    public sealed class PulseRound
    {
        private static readonly string[] Layouts =
        {
            "2212222121121122",
            "3211221122312111",
            "2331111221212311"
        };

        private readonly int[] _cells = new int[16];
        private readonly int[] _pending = new int[16];
        private readonly BoundedRingBuffer<int> _trail = new BoundedRingBuffer<int>(4);
        public int Stage { get; }
        public int Shots { get; private set; }
        public int Left { get; private set; } = 16;
        public int Chain { get; private set; }
        public int this[int index] => _cells[index];
        public bool Won => Left == 0;
        public bool Finished => Won || Shots == 0;
        public long Dropped => _trail.DroppedCount;
        public int RecentCount => _trail.Count;
        public int Recent(int index) => _trail[index];

        public PulseRound(int stage)
        {
            if (stage < 1 || stage > Layouts.Length) throw new ArgumentOutOfRangeException(nameof(stage));
            Stage = stage;
            Shots = stage + 1;
            for (int i = 0; i < 16; i++) _cells[i] = Layouts[stage - 1][i] - '0';
        }

        public bool Tap(int index)
        {
            if (Finished || (uint)index >= 16 || _cells[index] == 0) return false;
            Shots--;
            Chain = 0;
            _trail.Clear();
            Hit(index);
            for (int i = 0; i < Chain; i++)
            {
                int cell = _pending[i];
                if (cell >= 4) Hit(cell - 4);
                if (cell % 4 > 0) Hit(cell - 1);
                if (cell % 4 < 3) Hit(cell + 1);
                if (cell < 12) Hit(cell + 4);
            }
            return true;
        }

        private void Hit(int cell)
        {
            if (_cells[cell] == 0 || --_cells[cell] != 0) return;
            _pending[Chain++] = cell;
            _trail.Push(cell);
            Left--;
        }
    }
}
