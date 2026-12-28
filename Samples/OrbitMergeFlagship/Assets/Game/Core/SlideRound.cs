using System;

namespace Game.Core
{
    // Every scramble starts at the goal and follows legal moves of the empty square.
    public sealed class SlideRound
    {
        private static readonly int[] Scramble = { 7, 4, 3, 0, 1, 2, 5, 8, 7, 6, 3 };
        private static readonly int[] Budgets = { 4, 8, 11 };
        private readonly int[] _cells = new int[9];
        private readonly int[] _history = new int[Scramble.Length];
        private int _gap;
        public int Stage { get; private set; } = 1;
        public int Moves { get; private set; }
        public int Budget => Budgets[Stage - 1];
        public int this[int index] => _cells[index];
        public bool Won { get; private set; }
        public bool Failed => !Won && Moves == Budget;

        public SlideRound() => Retry();

        public void Retry()
        {
            for (int i = 0; i < 8; i++) _cells[i] = i + 1;
            _cells[8] = 0;
            _gap = 8;
            for (int i = 0; i < Budget; i++) Swap(Scramble[i]);
            Moves = 0;
            Won = false;
        }

        public bool CanMove(int i) => !Won && !Failed && (uint)i < 9 &&
            Math.Abs(i / 3 - _gap / 3) + Math.Abs(i % 3 - _gap % 3) == 1;

        public void Move(int i)
        {
            if (!CanMove(i)) return;
            _history[Moves++] = _gap;
            Swap(i);
            if (_gap != 8) return;
            for (int n = 0; n < 8; n++) if (_cells[n] != n + 1) return;
            Won = true;
        }

        public void Undo()
        {
            if (!Won && Moves > 0) Swap(_history[--Moves]);
        }

        public void Next()
        {
            if (!Won) return;
            Stage = Stage % Budgets.Length + 1;
            Retry();
        }

        private void Swap(int i)
        {
            _cells[_gap] = _cells[i];
            _cells[i] = 0;
            _gap = i;
        }
    }
}
