using System;

namespace Game.Core
{
    public enum ForgeMove { Charge = 1, Cut, Shield, Fire }

    public sealed class ForgeRound
    {
        public struct Combat
        {
            public int Health, Boss, Energy, Shield, Turn;
        }

        private readonly ForgeMove[] _plan = new ForgeMove[3];
        public Combat State { get; private set; }
        public int Stage { get; }
        public int Count { get; private set; }
        public int Attack => Stage + (State.Turn % 3 == 0 ? 3 : State.Turn % 3 == 1 ? 6 : 4);
        public bool Won => State.Boss == 0;
        public bool Finished => Won || State.Health == 0;
        public ForgeMove this[int index] => index >= 0 && index < Count ? _plan[index] : default;

        public ForgeRound(int stage)
        {
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            Stage = stage;
            State = new Combat { Health = 8, Boss = 12 + stage * 6, Energy = 1 };
        }

        public bool Add(ForgeMove move)
        {
            if (Finished || Count == 3 || (int)move < 1 || (int)move > 4) return false;
            _plan[Count++] = move;
            return true;
        }

        public void Back() { if (Count > 0) Count--; }
        public void Clear() => Count = 0;
        public void Restore(Combat previous) => State = previous;

        public bool TryApply(ForgeMove move)
        {
            if (Finished) return false;
            var next = State;
            switch (move)
            {
                case ForgeMove.Charge: next.Energy = Math.Min(5, next.Energy + 2); break;
                case ForgeMove.Cut: next.Energy--; next.Boss -= 4; break;
                case ForgeMove.Shield: next.Shield += 5; break;
                case ForgeMove.Fire: next.Energy -= 3; next.Boss -= 10; break;
                default: return false;
            }
            if (next.Energy < 0) return false;
            next.Boss = Math.Max(0, next.Boss);
            State = next;
            return true;
        }

        public void Retaliate()
        {
            if (Finished) return;
            var next = State;
            next.Health = Math.Max(0, next.Health - Math.Max(0, Attack - next.Shield));
            next.Shield = 0;
            next.Turn++;
            State = next;
        }
    }
}
