using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Pooling
{
    public readonly struct PoolHandle<T> where T : class
    {
        public T Item { get; }
        public int SlotIndex { get; }
        public int Generation { get; }
        public bool IsValid => Item != null && Generation > 0;

        internal PoolHandle(T item, int slotIndex, int generation)
        {
            Item = item;
            SlotIndex = slotIndex;
            Generation = generation;
        }
    }

    /// <summary>
    /// Generation-fenced zero-allocation object pool with bounded idle capacity and low-memory trimming.
    /// Prevents stale async callbacks or re-entrant returns from corrupting pooled instances.
    /// </summary>
    public sealed class BoundedObjectPool<T> : IMemoryPressureResponder where T : class
    {
        private struct Slot
        {
            public T Item;
            public int Generation;
            public bool InUse;
        }

        private readonly Func<T> _factory;
        private readonly Action<T> _onRent;
        private readonly Action<T> _onReturn;
        private readonly Action<T> _onDestroy;
        private readonly int _maxIdle;
        private readonly List<Slot> _slots;
        private readonly Stack<int> _idleIndices;
        private readonly Stack<int> _freeSlotIndices;

        public int Order => 30;
        public int ActiveCount { get; private set; }
        public int IdleCount => _idleIndices.Count;
        public int SlotCapacityCount => _slots.Count;

        public BoundedObjectPool(int maxIdle, Func<T> factory, Action<T> onRent = null, Action<T> onReturn = null, Action<T> onDestroy = null)
        {
            if (maxIdle < 0) throw new ArgumentOutOfRangeException(nameof(maxIdle));
            _maxIdle = maxIdle;
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _onRent = onRent;
            _onReturn = onReturn;
            _onDestroy = onDestroy;
            _slots = new List<Slot>(Math.Max(4, maxIdle));
            _idleIndices = new Stack<int>(Math.Max(4, maxIdle));
            _freeSlotIndices = new Stack<int>(Math.Max(4, maxIdle));
        }

        public PoolHandle<T> Rent()
        {
            if (_idleIndices.Count > 0)
            {
                var idx = _idleIndices.Pop();
                var slot = _slots[idx];
                slot.InUse = true;
                slot.Generation++;
                _slots[idx] = slot;
                ActiveCount++;
                return FinishRent(new PoolHandle<T>(slot.Item, idx, slot.Generation));
            }

            var item = _factory();
            int newIdx;
            int gen;
            if (_freeSlotIndices.Count > 0)
            {
                newIdx = _freeSlotIndices.Pop();
                var recycled = _slots[newIdx];
                gen = recycled.Generation + 1;
                _slots[newIdx] = new Slot { Item = item, Generation = gen, InUse = true };
            }
            else
            {
                newIdx = _slots.Count;
                gen = 1;
                _slots.Add(new Slot { Item = item, Generation = 1, InUse = true });
            }
            ActiveCount++;
            return FinishRent(new PoolHandle<T>(item, newIdx, gen));
        }

        private PoolHandle<T> FinishRent(PoolHandle<T> handle)
        {
            try
            {
                _onRent?.Invoke(handle.Item);
                return handle;
            }
            catch
            {
                Discard(in handle);
                throw;
            }
        }

        public bool Return(in PoolHandle<T> handle)
        {
            if (!handle.IsValid || (uint)handle.SlotIndex >= (uint)_slots.Count)
                return false;

            var slot = _slots[handle.SlotIndex];
            if (!slot.InUse || slot.Generation != handle.Generation || !ReferenceEquals(slot.Item, handle.Item))
                return false;

            // Invalidate the lease now, but keep the item private until cleanup succeeds.
            // Reentrant Rent must never observe an item still inside OnReturn.
            var item = slot.Item;
            slot.InUse = false;
            slot.Generation++;
            slot.Item = null;
            _slots[handle.SlotIndex] = slot;
            ActiveCount--;
            try
            {
                _onReturn?.Invoke(item);
            }
            catch
            {
                _freeSlotIndices.Push(handle.SlotIndex);
                _onDestroy?.Invoke(item);
                throw;
            }

            if (_idleIndices.Count < _maxIdle)
            {
                slot.Item = item;
                _slots[handle.SlotIndex] = slot;
                _idleIndices.Push(handle.SlotIndex);
            }
            else
            {
                _freeSlotIndices.Push(handle.SlotIndex);
                _onDestroy?.Invoke(item);
            }
            return true;
        }

        /// <summary>
        /// Permanently discards a rented slot (e.g. an externally destroyed Unity GameObject)
        /// without returning it to the idle stack. Prevents infinite-loop re-renting of dead instances.
        /// </summary>
        public bool Discard(in PoolHandle<T> handle)
        {
            if (!handle.IsValid || (uint)handle.SlotIndex >= (uint)_slots.Count)
                return false;

            var slot = _slots[handle.SlotIndex];
            if (!slot.InUse || slot.Generation != handle.Generation || !ReferenceEquals(slot.Item, handle.Item))
                return false;

            var item = slot.Item;
            slot.InUse = false;
            slot.Item = null;
            slot.Generation++;
            _slots[handle.SlotIndex] = slot;
            ActiveCount--;
            _freeSlotIndices.Push(handle.SlotIndex);
            _onDestroy?.Invoke(item);
            return true;
        }

        public void TrimIdle(int keepIdleCount)
        {
            if (keepIdleCount < 0) keepIdleCount = 0;
            while (_idleIndices.Count > keepIdleCount)
            {
                var idx = _idleIndices.Pop();
                var slot = _slots[idx];
                var victim = slot.Item;
                slot.Item = null;
                slot.Generation++;
                _slots[idx] = slot;
                _freeSlotIndices.Push(idx);
                if (victim != null) _onDestroy?.Invoke(victim);
            }
        }

        /// <summary>Creates a single inactive instance directly into the idle stack without firing OnReturn.</summary>
        public bool PrewarmOne()
        {
            if (_idleIndices.Count >= _maxIdle) return false;
            var item = _factory();
            int idx;
            if (_freeSlotIndices.Count > 0)
            {
                idx = _freeSlotIndices.Pop();
                var recycled = _slots[idx];
                _slots[idx] = new Slot { Item = item, Generation = recycled.Generation + 1, InUse = false };
            }
            else
            {
                idx = _slots.Count;
                _slots.Add(new Slot { Item = item, Generation = 1, InUse = false });
            }
            _idleIndices.Push(idx);
            return true;
        }

        public UniTask TrimMemoryAsync(int level, CancellationToken ct)
        {
            TrimIdle(level > 1 ? 0 : _maxIdle / 2);
            return UniTask.CompletedTask;
        }
    }
}
