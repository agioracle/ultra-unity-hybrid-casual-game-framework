using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Identity;

namespace HCGF.Runtime.Lifecycle
{
    public sealed class PlayerSessionService : IPlayerSession
    {
        private PlayerSessionSnapshot _current;
        private SessionEpoch _epoch = new SessionEpoch(0);

        public PlayerSessionSnapshot Current => _current;
        public event Action<PlayerSessionSnapshot> SessionChanged;

        public PlayerSessionSnapshot SignIn(PlatformScope scope, bool isAuthenticated)
        {
            if (!scope.IsValid)
                throw new ArgumentException("PlatformScope must be valid.", nameof(scope));

            _epoch = _epoch.Next();
            _current = new PlayerSessionSnapshot(scope, _epoch, isAuthenticated);
            SessionChanged?.Invoke(_current);
            return _current;
        }

        public void SignOut()
        {
            _epoch = _epoch.Next();
            _current = default;
            SessionChanged?.Invoke(_current);
        }

        public bool IsCurrent(PlayerSessionSnapshot snapshot)
            => _current.IsReady && _current.Equals(snapshot);
    }

    public sealed class WindowScope : IDisposable
    {
        private readonly List<IDisposable> _disposables = new List<IDisposable>(8);
        private CancellationTokenSource _openCts = new CancellationTokenSource();
        private bool _disposed;

        public CancellationToken OpenToken => _openCts.Token;
        public int ActiveDisposableCount => _disposables.Count;

        public void Track(IDisposable disposable)
        {
            if (disposable == null) return;
            if (_disposed) { disposable.Dispose(); return; }
            _disposables.Add(disposable);
        }

        public void CloseAndReset()
        {
            if (_disposed) return;
            _openCts.Cancel();
            _openCts.Dispose();
            _openCts = new CancellationTokenSource();

            for (var i = _disposables.Count - 1; i >= 0; i--)
                _disposables[i].Dispose();
            _disposables.Clear();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _openCts.Cancel();
            _openCts.Dispose();
            for (var i = _disposables.Count - 1; i >= 0; i--)
                _disposables[i].Dispose();
            _disposables.Clear();
        }
    }

    public sealed class MemoryPressureService : IMemoryPressureService, IDisposable
    {
        private readonly IReadOnlyList<IMemoryPressureResponder> _responders;
        private readonly Action<Exception> _errorHandler;

        public MemoryPressureService(IEnumerable<IMemoryPressureResponder> responders = null, Action<Exception> errorHandler = null)
        {
            _responders = (responders ?? Array.Empty<IMemoryPressureResponder>())
                .Where(r => r != null)
                .OrderBy(r => r.Order)
                .ToArray();
            _errorHandler = errorHandler;
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.lowMemory += OnUnityLowMemory;
#endif
        }

        public async UniTask TrimMemoryAsync(int level, CancellationToken ct = default)
        {
            for (var i = 0; i < _responders.Count; i++)
            {
                if (ct.IsCancellationRequested) return;
                try
                {
                    await _responders[i].TrimMemoryAsync(level, ct);
                }
                catch (Exception ex)
                {
                    _errorHandler?.Invoke(ex);
                }
            }
        }

        public void Dispose()
        {
#if UNITY_5_3_OR_NEWER
            UnityEngine.Application.lowMemory -= OnUnityLowMemory;
#endif
        }

#if UNITY_5_3_OR_NEWER
        private void OnUnityLowMemory() => TrimMemoryAsync(1).Forget();
#endif
    }
}
