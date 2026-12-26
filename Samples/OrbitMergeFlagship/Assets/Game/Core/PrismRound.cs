using System;

namespace Game.Core
{
    // Ray directions run clockwise from east. A cell can be crossed on both axes.
    public sealed class PrismRound
    {
        public const int Source = 1, Slash = 2, Backslash = 3, Star = 4, Exit = 5, Wall = 6;
        private readonly int[] _tiles = new int[16];
        private int _lit;
        public int Stage { get; }
        public int Bounces { get; private set; }
        public int Collected { get; private set; }
        public int Total { get; }
        public int Shots { get; private set; } = 2;
        public bool Won { get; private set; }
        public bool Finished => Won || Shots == 0;
        public int this[int index] => _tiles[index];
        public bool Lit(int index) => (_lit & (1 << index)) != 0;

        public PrismRound(int stage)
        {
            Stage = stage;
            string map;
            switch (stage)
            {
                case 1: map = @">*/." + @"#.*." + @"..\/" + @"#..X"; break;
                case 2: map = @">//\" + @"#**." + @"./\*" + @".#.X"; break;
                case 3: map = @">.*/" + @"\\#*" + @"\/*\" + @"./*X"; break;
                default: throw new ArgumentOutOfRangeException(nameof(stage));
            }
            for (int i = 0; i < 16; i++)
            {
                _tiles[i] = @".>/\*X#".IndexOf(map[i]);
                if (_tiles[i] == Star) Total++;
            }
        }

        public bool Rotate(int index)
        {
            if (Finished || (uint)index >= 16 || (_tiles[index] != Slash && _tiles[index] != Backslash))
                return false;
            _tiles[index] = _tiles[index] == Slash ? Backslash : Slash;
            _lit = Collected = Bounces = 0;
            return true;
        }

        public bool Fire()
        {
            if (Finished) return false;
            Shots--;
            Collected = Bounces = 0;
            _lit = 1;
            int cell = 0, direction = 0;
            ulong seen = 0;
            while (true)
            {
                ulong bit = 1UL << (4 * cell + direction);
                if ((seen & bit) != 0) break;
                seen |= bit;
                if ((direction == 0 && cell % 4 == 3) || (direction == 2 && cell % 4 == 0)) break;
                cell += direction == 0 ? 1 : direction == 1 ? 4 : direction == 2 ? -1 : -4;
                if ((uint)cell >= 16 || cell == 0 || _tiles[cell] == Wall) break;
                if (_tiles[cell] == Star && !Lit(cell)) Collected++;
                _lit |= 1 << cell;
                if (_tiles[cell] == Exit)
                {
                    Won = Collected == Total && (Stage < 3 || Bounces >= 8);
                    break;
                }
                if (_tiles[cell] == Slash || _tiles[cell] == Backslash)
                {
                    direction ^= _tiles[cell] == Slash ? 3 : 1;
                    Bounces++;
                }
            }
            return true;
        }
    }
}
