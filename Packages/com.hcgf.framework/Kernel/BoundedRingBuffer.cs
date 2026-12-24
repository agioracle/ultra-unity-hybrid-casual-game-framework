using System;

namespace HCGF.Kernel.Collections
{
    /// <summary>
    /// Fixed-capacity zero-allocation ring buffer for bounded diagnostics, traces, and claim ledgers.
    /// </summary>
    public sealed class BoundedRingBuffer<T>
    {
        private readonly T[] _buffer;
        private int _head;
        private int _count;

        public int Capacity => _buffer.Length;
        public int Count => _count;
        public long DroppedCount { get; private set; }

        public BoundedRingBuffer(int capacity)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
            _buffer = new T[capacity];
        }

        public void Push(in T item)
        {
            if (_count < _buffer.Length)
            {
                _buffer[(_head + _count) % _buffer.Length] = item;
                _count++;
            }
            else
            {
                _buffer[_head] = item;
                _head = (_head + 1) % _buffer.Length;
                DroppedCount++;
            }
        }

        public ref readonly T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                    throw new ArgumentOutOfRangeException(nameof(index));
                return ref _buffer[(_head + index) % _buffer.Length];
            }
        }

        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _head = 0;
            _count = 0;
            DroppedCount = 0;
        }
    }
}
