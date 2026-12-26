using System;
using HCGF.Algorithms.UtilityAI;

namespace Game.Core
{
    // A short side game. The opponent scores legal cells, prioritizing wins over blocks.
    public sealed class LineDuel
    {
        public const int Size = 4;
        private readonly int[] _cells = new int[Size * Size];
        private readonly UtilityAiAgent<LineDuel> _opponent;
        public int Moves { get; private set; }
        public int Winner { get; private set; }
        public bool Finished => Winner != 0 || Moves == _cells.Length;
        public int this[int index] => _cells[index];

        public LineDuel()
        {
            var actions = new IUtilityAction<LineDuel>[_cells.Length];
            for (var i = 0; i < actions.Length; i++) actions[i] = new Move(i);
            _opponent = new UtilityAiAgent<LineDuel>(actions, hysteresisBonus: 0f);
        }

        public bool Play(int index)
        {
            if (Finished || index < 0 || index >= _cells.Length || _cells[index] != 0) return false;
            Place(index, 1);
            if (!Finished)
            {
                var board = this;
                _opponent.Tick(ref board, 0);
            }
            return true;
        }

        private void Place(int index, int player)
        {
            _cells[index] = player;
            Moves++;
            if (CompletesLine(index, player)) Winner = player;
        }

        private bool CompletesLine(int index, int player) =>
            Count(index, 1, 0, player) + Count(index, -1, 0, player) >= 2 ||
            Count(index, 0, 1, player) + Count(index, 0, -1, player) >= 2 ||
            Count(index, 1, 1, player) + Count(index, -1, -1, player) >= 2 ||
            Count(index, -1, 1, player) + Count(index, 1, -1, player) >= 2;

        private int Count(int index, int dx, int dy, int player)
        {
            int x = index % Size, y = index / Size, count = 0;
            while (count < 2)
            {
                x += dx;
                y += dy;
                if (x < 0 || y < 0 || x >= Size || y >= Size || _cells[y * Size + x] != player) break;
                count++;
            }
            return count;
        }

        private sealed class Move : IUtilityAction<LineDuel>, IUtilityConsideration<LineDuel>
        {
            private readonly int _index;
            public string Id { get; }
            public float Weight => 1;
            public IUtilityConsideration<LineDuel>[] Considerations { get; }

            public Move(int index)
            {
                _index = index;
                Id = "play_" + index;
                Considerations = new IUtilityConsideration<LineDuel>[] { this };
            }

            public float Evaluate(in LineDuel board)
            {
                if (board[_index] != 0) return 0;
                if (board.CompletesLine(_index, 2)) return 1;
                if (board.CompletesLine(_index, 1)) return 0.9f;
                var distance = Math.Abs(_index % Size - 1.5f) + Math.Abs(_index / Size - 1.5f);
                return 0.6f - distance * 0.1f;
            }

            public void Enter(ref LineDuel board) { }
            public void Exit(ref LineDuel board) { }
            public void Tick(ref LineDuel board, float dt) => board.Place(_index, 2);
        }
    }
}
