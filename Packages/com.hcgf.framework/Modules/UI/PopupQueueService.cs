using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.UI;

namespace HCGF.UI
{
    /// <summary>
    /// Priority-ordered sequential popup scheduler with condition re-evaluation and pause/resume control.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class PopupQueueService : IPopupQueue, IDisposable
    {
        private readonly struct Entry
        {
            public readonly int Priority;
            public readonly long Seq;
            public readonly Func<bool> CanShow;
            public readonly Func<CancellationToken, UniTask> ShowAction;

            public Entry(int priority, long seq, Func<bool> canShow, Func<CancellationToken, UniTask> showAction)
            {
                Priority = priority;
                Seq = seq;
                CanShow = canShow;
                ShowAction = showAction;
            }
        }

        private readonly List<Entry> _queue = new List<Entry>(8);
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private long _nextSeq;
        private bool _paused;
        private bool _running;
        private bool _disposed;

        public int PendingCount => _queue.Count;

        public void Enqueue(int priority, Func<bool> canShow, Func<CancellationToken, UniTask> showAction)
        {
            if (_disposed || showAction == null) return;
            _queue.Add(new Entry(priority, _nextSeq++, canShow, showAction));
            _queue.Sort((a, b) =>
            {
                var c = b.Priority.CompareTo(a.Priority); // Higher priority first
                return c != 0 ? c : a.Seq.CompareTo(b.Seq);
            });
            PumpAsync().Forget();
        }

        public void Pause() => _paused = true;

        public void Resume()
        {
            if (_disposed) return;
            _paused = false;
            PumpAsync().Forget();
        }

        public void Clear()
        {
            _queue.Clear();
            if (_disposed) return;
            var previous = _cts;
            _cts = new CancellationTokenSource();
            try { previous.Cancel(); }
            finally { previous.Dispose(); }
        }

        public async UniTask DrainNowAsync(CancellationToken ct = default)
        {
            if (_disposed || _running || _paused) return;
            if (ct.IsCancellationRequested) return;
            var generation = _cts;
            using var linked = ct.CanBeCanceled && ct != generation.Token
                ? CancellationTokenSource.CreateLinkedTokenSource(generation.Token, ct) : null;
            ct = linked?.Token ?? generation.Token;
            _running = true;
            try
            {
                while (!_disposed && !_paused && _queue.Count > 0 && !ct.IsCancellationRequested)
                {
                    var next = _queue[0];
                    _queue.RemoveAt(0);
                    try
                    {
                        if (next.CanShow != null && !next.CanShow())
                            continue;
                        await next.ShowAction(ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested || _disposed)
                    {
                        break;
                    }
                    catch
                    {
                        // Fault-isolate individual popup failures so remaining queued popups still drain
                    }
                }
            }
            finally
            {
                _running = false;
                // Clear may have queued a new generation while the previous action was unwinding.
                if (!_disposed && !_paused && _queue.Count > 0 && !_cts.IsCancellationRequested)
                    PumpAsync().Forget();
            }
        }

        private UniTask PumpAsync() => _disposed ? UniTask.CompletedTask : DrainNowAsync(_cts.Token);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _queue.Clear();
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
