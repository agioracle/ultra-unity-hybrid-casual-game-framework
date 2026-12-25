using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Identity;

namespace HCGF.Runtime.Lifecycle
{
    public sealed class PlayerSessionService : IPlayerSession, IDisposable
    {
        private readonly LifecycleScopeRegistry _scopes;
        private PlayerSessionSnapshot _current;
        private SessionEpoch _epoch = new SessionEpoch(0);

        /// <summary>Explicit Player-scoped lifetime (Ch 8); cancels & disposes subscriptions automatically on account switch or sign-out.</summary>
        public ManagedLifetimeScope PlayerScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.Player);

        public PlayerSessionSnapshot Current => _current;
        public event Action<PlayerSessionSnapshot> SessionChanged;

        public PlayerSessionService(LifecycleScopeRegistry scopes = null) => _scopes = scopes;

        public PlayerSessionSnapshot SignIn(PlatformScope scope, bool isAuthenticated)
        {
            if (!scope.IsValid)
                throw new ArgumentException("PlatformScope must be valid.", nameof(scope));

            // Advance epoch & update snapshot BEFORE cancelling previous scopes so callbacks observe IsCurrent(old) == false!
            _epoch = _epoch.Next();
            _current = new PlayerSessionSnapshot(scope, _epoch, isAuthenticated);
            _scopes?.EndGameSession();
            PlayerScope.Reset();
            SessionChanged?.Invoke(_current);
            return _current;
        }

        public void SignOut()
        {
            _epoch = _epoch.Next();
            _current = default;
            _scopes?.EndGameSession();
            PlayerScope.Reset();
            SessionChanged?.Invoke(_current);
        }

        public bool IsCurrent(PlayerSessionSnapshot snapshot)
            => _current.IsReady && _current.Equals(snapshot);

        public void Dispose() => PlayerScope.Dispose();
    }

    /// <summary>
    /// Window-scoped lifetime backed directly by ManagedLifetimeScope(LifetimeScopeKind.Window).
    /// Closing cancels UI tasks & disposes UI subscriptions without affecting TransactionScope.
    /// </summary>
    public sealed class WindowScope : IDisposable
    {
        private readonly ManagedLifetimeScope _inner = new ManagedLifetimeScope(LifetimeScopeKind.Window);

        public CancellationToken OpenToken => _inner.Token;
        public int ActiveDisposableCount => _inner.TrackedCount;

        public void Track(IDisposable disposable) => _inner.Track(disposable);
        public void CloseAndReset() => _inner.Reset();
        public void Dispose() => _inner.Dispose();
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
