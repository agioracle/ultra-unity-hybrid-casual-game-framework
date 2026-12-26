using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Kernel.Results;

namespace HCGF.Platform
{
    /// <summary>One SDK presentation. First close, error, cancellation or timeout wins.</summary>
    public sealed class AdCallback : IDisposable
    {
        private readonly UniTaskCompletionSource<OperationResult> _source = new UniTaskCompletionSource<OperationResult>();
        private readonly CancellationTokenSource _timer = new CancellationTokenSource();
        private int _finished, _disposed;

        public AdCallback(OperationResult timeout, int milliseconds = 180000)
        {
            if (milliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            ExpireAsync(timeout, milliseconds, _timer.Token).Forget();
        }

        public bool IsPending => Volatile.Read(ref _finished) == 0;
        public UniTask<OperationResult> Task => _source.Task;

        public bool TrySetResult(OperationResult result)
        {
            if (Interlocked.Exchange(ref _finished, 1) != 0) return false;
            return _source.TrySetResult(result);
        }

        private async UniTask ExpireAsync(OperationResult timeout, int milliseconds, CancellationToken token)
        {
            try
            {
                await UniTask.Delay(TimeSpan.FromMilliseconds(milliseconds), ignoreTimeScale: true, cancellationToken: token);
                TrySetResult(timeout);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            TrySetResult(OperationResult.Cancelled());
            _timer.Cancel();
            _timer.Dispose();
        }
    }
}
