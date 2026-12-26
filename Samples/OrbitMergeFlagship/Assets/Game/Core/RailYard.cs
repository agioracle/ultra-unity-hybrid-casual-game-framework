using System;

namespace Game.Core
{
    // Four sidings, written bottom to top. Only the exposed crate can move.
    public sealed class RailYard
    {
        private readonly string[] _stacks;
        public string Orders { get; }
        public int Shipped { get; private set; }
        public int Moves { get; private set; }
        public int Selected { get; private set; } = -1;
        public bool Won => Shipped == Orders.Length;
        public bool Lost => !Won && Moves == 0 && Array.FindIndex(_stacks, Matches) < 0;
        private bool Matches(string stack) => stack.Length > 0 && stack[stack.Length - 1] == Orders[Shipped];

        public RailYard(int stage)
        {
            if (stage != 1 && stage != 2) throw new ArgumentOutOfRangeException(nameof(stage));
            _stacks = stage == 1 ? new[] { "AB", "C", "D", "" } : new[] { "ACB", "DA", "BC", "D" };
            Orders = stage == 1 ? "ABCD" : "ACBDABCD";
            Moves = stage == 1 ? 2 : 3;
        }

        public int Cell(int index)
        {
            if ((uint)index >= 12) return 0;
            int col = index % 4, height = 2 - index / 4;
            string stack = _stacks[col];
            if (height >= stack.Length) return 0;
            int crate = stack[height] - 'A' + 1;
            return col == Selected && height == stack.Length - 1 ? -crate : crate;
        }

        public string Pick(int col)
        {
            if (Selected == col) { Selected = -1; return "Selection cleared"; }
            if (Selected < 0)
            {
                if (_stacks[col].Length == 0) return "Choose a loaded track";
                Selected = col;
                return "Ship or tap a destination track";
            }
            if (Moves == 0) return "No moves left. Tap again to deselect.";
            if (_stacks[col].Length == 3) return "Track full";
            _stacks[col] += Pop();
            Moves--;
            return "Moved";
        }

        public bool CanShip => !Won && Selected >= 0 && Matches(_stacks[Selected]);
        public void Ship(char order)
        {
            if (!CanShip || order != Orders[Shipped]) throw new InvalidOperationException("Out of order");
            Pop();
            Shipped++;
        }

        private char Pop()
        {
            var stack = _stacks[Selected];
            _stacks[Selected] = stack.Substring(0, stack.Length - 1);
            Selected = -1;
            return stack[stack.Length - 1];
        }
    }
}
