using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace HCGF.Runtime.Commands
{
    /// <summary>
    /// Sequential FIFO command scheduler supporting both synchronous ICommand and asynchronous IAsyncCommand.
    /// Ideal for Unity presentation sequences, turn-based action queues, tutorial steps, and preventing concurrent re-entry.
    /// </summary>
    public sealed class CommandQueue : IDisposable
    {
        private readonly Queue<object> _pending = new Queue<object>(16);
        private CancellationTokenSource _currentCts;
        private bool _isRunning;
        private bool _isPaused;
        private bool _disposed;

        public int PendingCount => _pending.Count;
        public bool IsRunning => _isRunning;
        public bool IsPaused => _isPaused;
        public bool ContinueOnFault { get; set; } = true;

        private CommandObservers _observers;
        public event Action<CommandExecutionEvent> Observed
        {
            add => _observers.Add(value);
            remove => _observers.Remove(value);
        }

        public void Enqueue(ICommand command)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CommandQueue));
            if (command == null) throw new ArgumentNullException(nameof(command));
            _pending.Enqueue(command);
        }

        public void Enqueue(IAsyncCommand command)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CommandQueue));
            if (command == null) throw new ArgumentNullException(nameof(command));
            _pending.Enqueue(command);
        }

        public void Pause() => _isPaused = true;

        public void Resume() => _isPaused = false;

        public void ClearPending() => _pending.Clear();

        public void CancelCurrent()
        {
            _currentCts?.Cancel();
        }

        public async UniTask DrainAsync(CancellationToken ct = default)
        {
            if (_disposed || _isRunning || _isPaused) return;

            _isRunning = true;
            try
            {
                while (!_disposed && !_isPaused && _pending.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var item = _pending.Dequeue();

                    try
                    {
                        if (item is IConditionalCommand cond && !cond.CanExecute())
                        {
                            _observers.Publish(new CommandExecutionEvent(item, CommandExecutionKind.Skipped));
                            continue;
                        }
                        if (item is IAsyncCommand asyncCmd)
                        {
                            using (_currentCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                            {
                                await asyncCmd.ExecuteAsync(_currentCts.Token);
                            }
                            _currentCts = null;
                        }
                        else if (item is ICommand syncCmd)
                        {
                            syncCmd.Execute();
                        }

                        _observers.Publish(new CommandExecutionEvent(item, CommandExecutionKind.Executed));
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested || _disposed)
                    {
                        _currentCts = null;
                        throw;
                    }
                    catch (OperationCanceledException ex)
                    {
                        // Current command was individually cancelled via CancelCurrent()
                        _currentCts = null;
                        _observers.Publish(new CommandExecutionEvent(item, CommandExecutionKind.Faulted, ex));
                        if (!ContinueOnFault) throw;
                    }
                    catch (Exception ex)
                    {
                        _currentCts = null;
                        _observers.Publish(new CommandExecutionEvent(item, CommandExecutionKind.Faulted, ex));
                        if (!ContinueOnFault) throw;
                    }
                }
            }
            finally
            {
                _currentCts = null;
                _isRunning = false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _pending.Clear();
            CancelCurrent();
        }
    }
}
