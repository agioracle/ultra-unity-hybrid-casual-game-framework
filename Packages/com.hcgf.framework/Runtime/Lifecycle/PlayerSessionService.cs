using System;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Identity;

namespace HCGF.Runtime.Lifecycle
{
    public sealed class PlayerSessionService : IPlayerSession, IDisposable
    {
        private readonly LifecycleScopeRegistry _scopes;
        private PlayerSessionSnapshot _current;
        private bool _changing, _disposed;
        private SessionEpoch _epoch = new SessionEpoch(0);

        /// <summary>Explicit Player-scoped lifetime (Ch 8); cancels & disposes subscriptions automatically on account switch or sign-out.</summary>
        public ManagedLifetimeScope PlayerScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.Player);

        public PlayerSessionSnapshot Current => _current;
        // A failing guard must leave the epoch, player scope and observers untouched.
        internal event Action BeforeSessionChange;
        public event Action<PlayerSessionSnapshot> SessionChanged;

        public PlayerSessionService(LifecycleScopeRegistry scopes = null) => _scopes = scopes;

        public PlayerSessionSnapshot SignIn(PlatformScope scope, bool isAuthenticated)
        {
            if (!scope.IsValid)
                throw new ArgumentException("PlatformScope must be valid.", nameof(scope));

            return Change(scope, isAuthenticated);
        }

        public void SignOut() => Change(default, false);

        private PlayerSessionSnapshot Change(PlatformScope scope, bool authenticated)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PlayerSessionService));
            if (_changing) throw new InvalidOperationException("Cannot change owner during a session transition.");
            _changing = true;
            try
            {
                if (_current.IsReady) BeforeSessionChange?.Invoke();
                if (_disposed) throw new ObjectDisposedException(nameof(PlayerSessionService));
                // Invalidate the old snapshot before any cancellation or disposal callbacks.
                _epoch = _epoch.Next();
                _current = scope.IsValid ? new PlayerSessionSnapshot(scope, _epoch, authenticated) : default;
                _scopes?.EndGameSession();
                PlayerScope.Reset();
                var observers = SessionChanged;
                if (observers != null)
                {
                    foreach (Action<PlayerSessionSnapshot> observer in observers.GetInvocationList())
                    {
                        if (_disposed) break;
                        try { observer(_current); }
                        catch (Exception ex)
                        {
                            try { HCGF.Runtime.Diagnostics.HcgfLog.Error("lifecycle", "SessionChanged observer failed.", ex); }
                            catch (Exception) { }
                        }
                    }
                }
                if (_disposed) throw new ObjectDisposedException(nameof(PlayerSessionService));
                return _current;
            }
            finally { _changing = false; }
        }

        public bool IsCurrent(PlayerSessionSnapshot snapshot)
            => _current.IsReady && _current.Equals(snapshot);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _current = default;
            BeforeSessionChange = null;
            SessionChanged = null;
            _scopes?.EndGameSession();
            PlayerScope.Dispose();
        }
    }
}
