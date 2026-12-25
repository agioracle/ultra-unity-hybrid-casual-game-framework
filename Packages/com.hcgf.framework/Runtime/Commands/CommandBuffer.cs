using System;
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

        public event Action<CommandExecutionEvent> Observed;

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
            var expiresAt = _clock.MonotonicMilliseconds + ttlMs;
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
                Observed?.Invoke(new CommandExecutionEvent(cmd, CommandExecutionKind.Executed));
                return true;
            }
            catch (Exception ex)
            {
                Observed?.Invoke(new CommandExecutionEvent(cmd, CommandExecutionKind.Faulted, ex));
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
                    Observed?.Invoke(new CommandExecutionEvent(entry.Command, CommandExecutionKind.Skipped));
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
            while (_count > 0 && _ring[_head].ExpiresAtMs <= now)
            {
                var expired = _ring[_head].Command;
                _ring[_head] = default;
                _head = (_head + 1) % _ring.Length;
                _count--;
                if (expired != null)
                    Observed?.Invoke(new CommandExecutionEvent(expired, CommandExecutionKind.Skipped));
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
