using System;

namespace HCGF.Kit.Rewind
{
    /// <summary>
    /// Zero-GC unmanaged ring-buffer timeline for puzzle undo, replay preview, and branch-on-record.
    /// Guarantees 0 heap allocations during Record, Preview, CommitPreview, CancelPreview, and Undo.
    /// </summary>
    public sealed class RewindBuffer<TState> where TState : unmanaged
    {
        private readonly TState[] _ring;
        private int _head;        // index of oldest element
        private int _count;       // number of committed frames
        private int _previewOffset = -1; // -1 = not previewing; 0.._count-1 = steps back from latest

        public int Capacity => _ring.Length;
        public int Count => _count;
        public bool IsPreviewing => _previewOffset >= 0;

        public RewindBuffer(int capacity)
        {
            if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be >= 2.");
            _ring = new TState[capacity];
        }

        public void Clear()
        {
            _head = 0;
            _count = 0;
            _previewOffset = -1;
        }

        /// <summary>
        /// Records a new state. If currently previewing an earlier point, automatically branches
        /// the timeline by discarding future frames beyond the preview cursor.
        /// </summary>
        public void Record(in TState state)
        {
            if (_previewOffset > 0)
            {
                _count -= _previewOffset;
                _previewOffset = -1;
            }
            else if (_previewOffset == 0)
            {
                _previewOffset = -1;
            }

            if (_count < _ring.Length)
            {
                var idx = (_head + _count) % _ring.Length;
                _ring[idx] = state;
                _count++;
            }
            else
            {
                _ring[_head] = state;
                _head = (_head + 1) % _ring.Length;
            }
        }

        public bool TryPeekLatest(out TState state)
        {
            if (_count == 0) { state = default; return false; }
            state = _ring[(_head + _count - 1) % _ring.Length];
            return true;
        }

        public bool TryStepBackPreview(out TState state)
        {
            if (_count == 0) { state = default; return false; }
            var nextOffset = _previewOffset < 0 ? 1 : _previewOffset + 1;
            if (nextOffset >= _count) { state = default; return false; }
            _previewOffset = nextOffset;
            state = _ring[(_head + _count - 1 - _previewOffset) % _ring.Length];
            return true;
        }

        public bool CommitPreview(out TState committedState)
        {
            if (_previewOffset < 0 || _count == 0) { committedState = default; return false; }
            _count -= _previewOffset;
            _previewOffset = -1;
            committedState = _ring[(_head + _count - 1) % _ring.Length];
            return true;
        }

        public bool CancelPreview(out TState latestState)
        {
            _previewOffset = -1;
            return TryPeekLatest(out latestState);
        }

        public bool TryUndo(out TState previousState)
        {
            _previewOffset = -1;
            if (_count <= 1) { previousState = default; return false; }
            _count--;
            previousState = _ring[(_head + _count - 1) % _ring.Length];
            return true;
        }
    }
}
