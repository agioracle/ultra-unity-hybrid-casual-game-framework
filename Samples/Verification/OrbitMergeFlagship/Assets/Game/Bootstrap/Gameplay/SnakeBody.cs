using System;
using Game.Core;
using HCGF.Runtime.Pooling;

namespace Game.Bootstrap.Gameplay
{
    internal sealed class SnakeBody : ISnakeBody
    {
        private sealed class Segment
        {
            public int Cell;
        }

        private readonly BoundedObjectPool<Segment> _pool = new BoundedObjectPool<Segment>(
            7, () => new Segment(), onReturn: segment => segment.Cell = -1);
        private readonly PoolHandle<Segment>[] _segments = new PoolHandle<Segment>[16];
        private int _tail;
        public int Length => _pool.ActiveCount;
        public int Reused { get; private set; }
        public int this[int index] => _segments[(_tail + index) % _segments.Length].Item.Cell;

        public void Append(int cell)
        {
            int next = (_tail + Length) % _segments.Length;
            if (_pool.IdleCount > 0) Reused++;
            var segment = _pool.Rent();
            segment.Item.Cell = cell;
            _segments[next] = segment;
        }

        public void DropTail()
        {
            if (!_pool.Return(_segments[_tail])) throw new InvalidOperationException("Stale snake segment");
            _segments[_tail] = default;
            _tail = (_tail + 1) % _segments.Length;
        }

        // A new round immediately rents two segments. Release the rest on exit.
        public void Clear()
        {
            while (Length > 0) DropTail();
            _pool.TrimIdle(2);
            Reused = 0;
        }
    }
}
