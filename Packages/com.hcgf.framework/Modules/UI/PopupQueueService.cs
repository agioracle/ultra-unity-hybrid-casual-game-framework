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

        public int PendingCount => _queue.Count;

        public void Enqueue(int priority, Func<bool> canShow, Func<CancellationToken, UniTask> showAction)
        {
            if (showAction == null) return;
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
            _paused = false;
            PumpAsync().Forget();
        }

        public void Clear()
        {
            _queue.Clear();
            _cts.Cancel();
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }

        public async UniTask DrainNowAsync(CancellationToken ct = default)
        {
            if (_running || _paused) return;
            _running = true;
            try
            {
                while (!_paused && _queue.Count > 0 && !ct.IsCancellationRequested)
                {
                    var next = _queue[0];
                    _queue.RemoveAt(0);
                    if (next.CanShow != null && !next.CanShow())
                        continue;
                    await next.ShowAction(ct);
                }
            }
            finally
            {
                _running = false;
            }
            if (!_paused && _queue.Count > 0 && !ct.IsCancellationRequested && !_cts.IsCancellationRequested)
                PumpAsync().Forget();
        }

        private UniTask PumpAsync() => DrainNowAsync(_cts.Token);

        public void Dispose()
        {
            _queue.Clear();
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
