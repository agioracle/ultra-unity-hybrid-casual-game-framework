using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;

namespace HCGF.Runtime.Lifecycle
{
    /// <summary>
    /// General-purpose, fault-isolated FIFO serial async queue with zero UI dependencies.
    /// Useful for tutorial step chains, reward presentation sequences, settlement pipelines,
    /// and ordered animation/effect choreography.
    /// </summary>
    public sealed class SerialAsyncQueue : IDisposable
    {
        private readonly Queue<Func<CancellationToken, UniTask>> _queue = new Queue<Func<CancellationToken, UniTask>>(8);
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private TaskCompletionSource<bool> _idleTcs;
        private bool _isRunning;
        private bool _disposed;

        public int PendingCount => _queue.Count;
        public bool IsRunning => _isRunning;
        public event Action<Exception> StepFailed;

        public void Enqueue(Func<CancellationToken, UniTask> step)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SerialAsyncQueue));
            if (step == null) throw new ArgumentNullException(nameof(step));

            _queue.Enqueue(step);
            if (!_isRunning)
                DrainAsync().Forget();
        }

        public async UniTask WaitIdleAsync(CancellationToken ct = default)
        {
            if (!_isRunning && _queue.Count == 0)
                return;

            if (_idleTcs == null || _idleTcs.Task.IsCompleted)
                _idleTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            if (!ct.CanBeCanceled)
            {
                await _idleTcs.Task;
                return;
            }

            var cancelTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ct.Register(() => cancelTcs.TrySetCanceled(ct)))
            {
                var finished = await Task.WhenAny(_idleTcs.Task, cancelTcs.Task);
                await finished;
            }
        }

        public void Cancel()
        {
            if (_disposed) return;

            _queue.Clear();
            var oldCts = _cts;
            _cts = new CancellationTokenSource();
            try { oldCts.Cancel(); }
            finally { oldCts.Dispose(); }

            SignalIdleIfDone();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StepFailed = null;

            _queue.Clear();
            var oldCts = _cts;
            _cts = null;
            if (oldCts != null)
            {
                try { oldCts.Cancel(); }
                finally { oldCts.Dispose(); }
            }

            var tcs = _idleTcs;
            _idleTcs = null;
            tcs?.TrySetResult(true);
        }

        private async UniTask DrainAsync()
        {
            _isRunning = true;
            try
            {
                while (!_disposed && _queue.Count > 0)
                {
                    var token = _cts != null ? _cts.Token : CancellationToken.None;
                    if (token.IsCancellationRequested) break;

                    var next = _queue.Dequeue();
                    try
                    {
                        await next(token);
                    }
                    catch (OperationCanceledException)
                    {
                        if (_disposed || token.IsCancellationRequested)
                            break;
                    }
                    catch (Exception ex)
                    {
                        var observers = StepFailed;
                        if (!_disposed && !token.IsCancellationRequested && observers != null)
                        {
                            foreach (Action<Exception> observer in observers.GetInvocationList())
                            {
                                if (_disposed || token.IsCancellationRequested) break;
                                try { observer(ex); }
                                catch (Exception) { /* A failing diagnostic must not break FIFO delivery. */ }
                            }
                        }
                    }
                }
            }
            finally
            {
                _isRunning = false;
                if (!_disposed && _queue.Count > 0)
                    DrainAsync().Forget();
                else
                    SignalIdleIfDone();
            }
        }

        private void SignalIdleIfDone()
        {
            if (_isRunning || _queue.Count > 0) return;
            var tcs = _idleTcs;
            _idleTcs = null;
            tcs?.TrySetResult(true);
        }
    }
}
