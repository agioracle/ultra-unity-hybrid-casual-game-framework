using System;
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
}
