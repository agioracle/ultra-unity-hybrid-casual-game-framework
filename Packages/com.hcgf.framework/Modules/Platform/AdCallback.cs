using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Kernel.Results;
using HCGF.Contracts.Privacy;

namespace HCGF.Platform
{
    /// <summary>One SDK presentation. First close, error, cancellation or timeout wins.</summary>
    public sealed class AdCallback : IDisposable
    {
        private readonly UniTaskCompletionSource<OperationResult> _source = new UniTaskCompletionSource<OperationResult>();
        private readonly CancellationTokenSource _timer = new CancellationTokenSource();
        private int _finished, _disposed;

        private readonly IConsentService _consent;
        private bool _withdrawn, _loading;

        public AdCallback(OperationResult timeout, int milliseconds = 180000, IConsentService consent = null)
        {
            if (milliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            _consent = consent;
            if (consent is IConsentChangeSource source) source.ConsentChanged += CheckWithdrawal;
            ExpireAsync(timeout, milliseconds, _timer.Token).Forget();
        }

        // SDK callbacks and consent decisions run on the main thread. A new grant cannot
        // revive an earlier load. Once Show starts, its terminal callback still owns settlement.
        private void CheckWithdrawal()
        {
            if (_consent?.AllowsThirdPartySdks == true) return;
            _withdrawn = true;
            if (_loading) TrySetResult(OperationResult.Unavailable(ErrorCode.ConsentRequired));
        }

        public bool TryBeginLoad() => TryBegin(true);
        public bool TryBeginShow() => TryBegin(false);

        private bool TryBegin(bool loading)
        {
            if (!IsPending) return false;
            if (_withdrawn || _consent?.AllowsThirdPartySdks != true)
            {
                TrySetResult(OperationResult.Unavailable(ErrorCode.ConsentRequired));
                return false;
            }
            _loading = loading;
            return true;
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
            if (_consent is IConsentChangeSource source) source.ConsentChanged -= CheckWithdrawal;
            TrySetResult(OperationResult.Cancelled());
            _timer.Cancel();
            _timer.Dispose();
        }
    }
}
