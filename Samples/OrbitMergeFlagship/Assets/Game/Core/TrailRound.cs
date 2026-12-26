using System;

namespace Game.Core
{
    public sealed class TrailRound
    {
        private readonly int[] _tiles = new int[16];
        private readonly int _exit;
        private int _head;
        public int Head => _head;
        public int Count { get; private set; } = 1;
        public int Target { get; }
        public bool Won => _head == _exit;
        public int this[int cell] => _tiles[cell];

        public TrailRound(int start, int exit, int[] walls)
        {
            if ((uint)start >= 16 || (uint)exit >= 16 || start == exit) throw new ArgumentException("Invalid endpoints.");
            _head = start;
            _exit = exit;
            _tiles[start] = 1;
            _tiles[exit] = 3;
            foreach (var wall in walls)
            {
                if ((uint)wall >= 16 || _tiles[wall] != 0) throw new ArgumentException("Invalid wall.");
                _tiles[wall] = 2;
            }
            Target = 16 - walls.Length;
        }

        public string Step(int cell)
        {
            if (Won || (uint)cell >= 16) return "Round complete.";
            if (_tiles[cell] != 0 && cell != _exit) return "Visited or blocked. Restart to try again.";
            if (Math.Abs(_head / 4 - cell / 4) + Math.Abs(_head % 4 - cell % 4) != 1)
                return "Move one tile horizontally or vertically.";
            if (cell == _exit && Count + 1 != Target) return "Save EXIT for last.";
            _tiles[_head] = 4;
            _head = cell;
            _tiles[cell] = 1;
            Count++;
            return "Cover every dot, then reach EXIT.";
        }
    }
}
