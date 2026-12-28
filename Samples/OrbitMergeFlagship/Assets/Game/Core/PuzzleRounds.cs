using HCGF.Kernel.Random;

namespace Game.Core
{
    public enum BoardMode { Merge, Duel, Memory, Lights, Cargo, Meteor, Live, Snake, Sound, Config, Beacon, SaveLab, DebugLab, Forge, Vault, Trail, Device, AdLab, OrderLab, Summit, EventLab, SessionLab, Rail, Pulse, Prism }

    public interface ISnakeBody
    {
        int Length { get; }
        int Reused { get; }
        int this[int index] { get; }
        void Append(int cell);
        void DropTail();
        void Clear();
    }

    // The oldest segment is the tail. A move may enter the tail as it leaves.
    public sealed class SnakeRound
    {
        private static readonly int[] Fruit = { 2, 7, 9, 12, 14 };
        private readonly ISnakeBody _body;
        private int _fruit;
        public int Eaten { get; private set; }
        public bool Won => Eaten == Fruit.Length;
        public bool Finished { get; private set; }
        public int this[int cell] => cell == _fruit ? 3 : cell == _body[_body.Length - 1] ? 1 : Contains(cell, 0) ? 2 : 0;

        public SnakeRound(ISnakeBody body)
        {
            _body = body;
            body.Clear();
            body.Append(0);
            body.Append(1);
            _fruit = Fruit[0];
        }

        private bool Contains(int cell, int start)
        {
            for (int i = start; i < _body.Length; i++)
                if (_body[i] == cell) return true;
            return false;
        }

        public bool Step(int cell)
        {
            if (Finished || (uint)cell >= 16) return false;
            int head = _body[_body.Length - 1];
            if (System.Math.Abs(head / 4 - cell / 4) + System.Math.Abs(head % 4 - cell % 4) != 1)
                return false;
            if (Contains(cell, 1)) { Finished = true; return true; }
            bool grows = cell == _fruit;
            if (!grows) _body.DropTail();
            _body.Append(cell);
            if (grows)
            {
                Eaten++;
                Finished = Won;
                _fruit = Won ? -1 : Fruit[Eaten];
                while (!Won && Contains(_fruit, 0)) _fruit = (_fruit + 1) % 16;
            }
            return true;
        }
    }

    // Each configured volley advances the formation. A cannon targets the closest rock in its lane.
    public sealed class MeteorDefense
    {
        private readonly int[] _field = new int[12];
        private readonly int _shift;
        private int _spawned;
        public int Shots { get; private set; }
        public int Destroyed { get; private set; }
        public bool Won => Destroyed == 8;
        public bool Finished { get; private set; }
        public int this[int index] => index >= 12 ? -1 : _field[index];

        public int Interval { get; }
        public int UntilDrop => Interval - Shots % Interval;

        public MeteorDefense(int stage, int interval = 2)
        {
            if (interval < 2 || interval > 6) throw new System.ArgumentOutOfRangeException(nameof(interval));
            Interval = interval;
            _shift = (stage - 1) & 3;
            Spawn();
        }

        private void Spawn()
        {
            if (_spawned == 4) return;
            _field[(_spawned + _shift) & 3] = 2;
            _field[(_spawned + _shift + 1) & 3] = 1;
            _spawned++;
        }

        public bool Fire(int button)
        {
            if (Finished || button < 12 || button > 15) return false;
            for (int i = button - 4; i >= 0; i -= 4)
            {
                if (_field[i] == 0) continue;
                if (--_field[i] == 0) Destroyed++;
                break;
            }
            Shots++;
            if (Won) Finished = true;
            if (Finished || Shots % Interval != 0) return true;
            for (int i = 8; i < 12; i++)
                if (_field[i] != 0) { Finished = true; return true; }
            System.Array.Copy(_field, 0, _field, 4, 8);
            System.Array.Clear(_field, 0, 4);
            Spawn();
            return true;
        }
    }

    public interface IMoveHistory
    {
        bool CanUndo { get; }
        bool CanRedo { get; }
        void Record(System.Action apply, System.Action revert);
        bool Undo();
        bool Redo();
        void Clear();
    }

    // Push a crate onto a dock. Only the two moving pieces belong in history.
    public sealed class CargoRound
    {
        private readonly IMoveHistory _history;
        private readonly int _dock, _wall;
        private int _player, _crate;
        public int Steps { get; private set; }
        public bool Finished => _crate == _dock;
        public int this[int i] => i == _player ? 1 : i == _crate ? 2 : i == _dock ? 3 : i == _wall ? 4 : 0;

        public CargoRound(IMoveHistory history, int level)
        {
            _history = history;
            _history.Clear();
            (_player, _crate, _dock, _wall) = level == 1 ? (4, 5, 7, 10) : (8, 9, 2, 5);
        }

        private static bool Adjacent(int a, int b) => (uint)b < 16 &&
            System.Math.Abs(a % 4 - b % 4) + System.Math.Abs(a / 4 - b / 4) == 1;

        public bool Move(int target)
        {
            if (Finished || !Adjacent(_player, target) || target == _wall) return false;
            int from = _player, box = _crate, next = box;
            if (target == box)
            {
                next = box + (target - from);
                if (!Adjacent(box, next) || next == _wall) return false;
            }
            _history.Record(
                () => { _player = target; _crate = next; Steps++; },
                () => { _player = from; _crate = box; Steps--; });
            return true;
        }
    }

    // Matched pairs stay visible. A missed pair remains visible until the next choice.
    public sealed class MemoryPairs
    {
        private readonly int[] _cards = new int[16];
        private readonly bool[] _matched = new bool[16];
        private int _first = -1, _second = -1;
        public int Pairs { get; private set; }
        public int Attempts { get; private set; }
        public bool Finished => Pairs == 8;

        public MemoryPairs(ulong seed)
        {
            var rng = new DeterministicRng(seed);
            for (int i = 0; i < 16; i++) _cards[i] = 1 + i / 2;
            for (int i = 15; i > 0; i--)
            {
                int j = rng.NextInt(0, i + 1);
                (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
            }
        }

        public int this[int index] => _matched[index] || index == _first || index == _second ? _cards[index] : 0;

        public bool Flip(int index)
        {
            if (index < 0 || index >= 16 || _matched[index]) return false;
            if (_second >= 0) _first = _second = -1;
            if (_first == index) return false;
            if (_first < 0) _first = index;
            else
            {
                Attempts++;
                if (_cards[_first] == _cards[index])
                {
                    _matched[_first] = _matched[index] = true;
                    _first = -1;
                    Pairs++;
                }
                else _second = index;
            }
            return true;
        }
    }

    // Generate only reachable configurations by applying reversible moves to a dark board.
    public sealed class SwitchGrid
    {
        private int _lights;
        public int Moves { get; private set; }
        public bool Finished => _lights == 0;
        public int this[int index] => (_lights >> index) & 1;

        public SwitchGrid(int level)
        {
            if (level == 1) { Toggle(0); Toggle(10); }
            else
            {
                var rng = new DeterministicRng((ulong)level);
                for (int i = 0; i < 3 + System.Math.Min(level, 8); i++) Toggle(rng.NextInt(0, 16));
                if (Finished) Toggle(5);
            }
        }

        public bool Press(int index)
        {
            if (index < 0 || index >= 16 || Finished) return false;
            Toggle(index);
            Moves++;
            return true;
        }

        private void Toggle(int index)
        {
            int bit = 1 << index;
            _lights ^= bit;
            if (index >= 4) _lights ^= bit >> 4;
            if (index < 12) _lights ^= bit << 4;
            if (index % 4 != 0) _lights ^= bit >> 1;
            if (index % 4 != 3) _lights ^= bit << 1;
        }
    }

    // Four camps, one route per camp. Rows are walking, rope and flare routes.
    public static class SummitRoutes
    {
        public const int Target = 15;
        private static readonly int[] Heights = { 1, 1, 1, 1, 2, 4, 3, 5, 5, 3, 6, 7 };
        private static readonly int[] Costs = { 0, 0, 0, 0, 1, 2, 1, 2, 1, 1, 1, 1 };
        public static int Gain(int index) => Heights[index];
        public static int Cost(int index) => Costs[index];

        // Rank eligible first moves by their best attainable final altitude.
        public static int FutureGain(int camp, int ropes, int flares)
        {
            if (camp >= 4) return 0;
            int best = 0;
            for (int i = camp; i < 12; i += 4)
            {
                if (i >= 8 && (camp == 0 || flares == 0)) continue;
                if (i >= 4 && i < 8 && ropes < Cost(i)) continue;
                best = System.Math.Max(best, RouteValue(i, ropes, flares));
            }
            return best;
        }

        public static int RouteValue(int index, int ropes, int flares) =>
            Gain(index) + FutureGain(index % 4 + 1,
                ropes - (index / 4 == 1 ? Cost(index) : 0), flares - (index >= 8 ? 1 : 0));
    }
}
