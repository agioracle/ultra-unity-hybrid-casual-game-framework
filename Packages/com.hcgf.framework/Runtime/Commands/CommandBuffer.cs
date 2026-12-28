using System;
using System.Buffers;
using HCGF.Kernel.Math;
using HCGF.Kernel.Time;

namespace HCGF.Runtime.Commands
{
    /// <summary>
    /// Bounded TTL-based input/command buffer (Input Buffering) backed by monotonic IClock.
    /// Captures early player commands during action recovery windows and consumes the earliest
    /// unexpired executable command once the actor becomes ready.
    /// </summary>
    public sealed class CommandBuffer
    {
        private struct Entry
        {
            public ICommand Command;
            public long ExpiresAtMs;
        }

        private readonly IClock _clock;
        private readonly Entry[] _ring;
        private int _head;
        private int _count;

        public int Capacity => _ring.Length;
        public int Count => _count;

        private CommandObservers _observers;
        public event Action<CommandExecutionEvent> Observed
        {
            add => _observers.Add(value);
            remove => _observers.Remove(value);
        }

        public CommandBuffer(IClock clock, int capacity = 8)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (capacity < 1)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be >= 1.");
            _ring = new Entry[capacity];
        }

        public void Buffer(ICommand command, long ttlMs = 150)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (ttlMs <= 0) return;

            PruneExpired();
            var expiresAt = SafeMath.SaturatingAdd(_clock.MonotonicMilliseconds, ttlMs);
            var entry = new Entry { Command = command, ExpiresAtMs = expiresAt };

            if (_count < _ring.Length)
            {
                var idx = (_head + _count) % _ring.Length;
                _ring[idx] = entry;
                _count++;
            }
            else
            {
                _ring[_head] = entry;
                _head = (_head + 1) % _ring.Length;
            }
        }

        /// <summary>
        /// Prunes expired entries and attempts to dequeue and execute the earliest valid command.
        /// </summary>
        public bool TryConsumeAndExecute()
        {
            if (!TryDequeueExecutable(out var cmd))
                return false;

            try
            {
                cmd.Execute();
                _observers.Publish(new CommandExecutionEvent(cmd, CommandExecutionKind.Executed));
                return true;
            }
            catch (Exception ex)
            {
                _observers.Publish(new CommandExecutionEvent(cmd, CommandExecutionKind.Faulted, ex));
                throw;
            }
        }

        public bool TryDequeueExecutable(out ICommand command)
        {
            PruneExpired();
            while (_count > 0)
            {
                var entry = _ring[_head];
                _ring[_head] = default;
                _head = (_head + 1) % _ring.Length;
                _count--;

                if (entry.Command is IConditionalCommand cond && !cond.CanExecute())
                {
                    _observers.Publish(new CommandExecutionEvent(entry.Command, CommandExecutionKind.Skipped));
                    continue;
                }

                command = entry.Command;
                return true;
            }

            command = null;
            return false;
        }

        public void PruneExpired()
        {
            var now = _clock.MonotonicMilliseconds;
            // TTL varies per input. A live head does not imply a live tail.
            int kept = 0;
            ICommand[] expired = null;
            var observer = _observers;
            for (int i = 0; i < _count; i++)
            {
                var entry = _ring[(_head + i) % Capacity];
                if (entry.ExpiresAtMs <= now)
                {
                    if (observer.HasListeners)
                    {
                        expired ??= ArrayPool<ICommand>.Shared.Rent(_count);
                        expired[i - kept] = entry.Command;
                    }
                    continue;
                }
                if (i != kept) _ring[(_head + kept) % Capacity] = entry;
                kept++;
            }

            // Publish only after the ring is coherent, including for reentrant observers.
            int removed = _count - kept;
            for (int i = kept; i < _count; i++) _ring[(_head + i) % Capacity] = default;
            _count = kept;
            if (expired == null) return;
            try
            {
                for (int i = 0; i < removed; i++)
                    observer.Publish(new CommandExecutionEvent(expired[i], CommandExecutionKind.Skipped));
            }
            finally
            {
                ArrayPool<ICommand>.Shared.Return(expired, clearArray: true);
            }
        }

        public void Clear()
        {
            if (_count == 0) return;
            Array.Clear(_ring, 0, _ring.Length);
            _head = 0;
            _count = 0;
        }
    }
}
