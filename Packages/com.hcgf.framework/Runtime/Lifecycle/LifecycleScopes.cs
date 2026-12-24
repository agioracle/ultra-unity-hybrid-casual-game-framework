using System;
using System.Collections.Generic;
using System.Threading;

namespace HCGF.Runtime.Lifecycle
{
    public enum LifetimeScopeKind : byte
    {
        Application = 0,
        Player = 1,
        GameSession = 2,
        Run = 3,
        Scene = 4,
        Window = 5,
        Transaction = 6
    }

    /// <summary>
    /// Explicit managed lifetime scope with cancellation token and LIFO deterministic disposal.
    /// Powers all 7 HCGF scopes (Application / Player / GameSession / Run / Scene / Window / Transaction)
    /// so closing a Window or ending a Run never leaks subscriptions and never cancels commercial Transactions.
    /// </summary>
    public sealed class ManagedLifetimeScope : IDisposable
    {
        private readonly List<IDisposable> _disposables = new List<IDisposable>(8);
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private CancellationToken _cachedToken;
        private bool _disposed;

        public LifetimeScopeKind Kind { get; }
        public string ScopeName { get; }
        public CancellationToken Token => _cachedToken;
        public int TrackedCount => _disposables.Count;

        public ManagedLifetimeScope(LifetimeScopeKind kind, string scopeName = null)
        {
            Kind = kind;
            ScopeName = scopeName ?? kind.ToString();
            _cachedToken = _cts.Token;
        }

        public void Track(IDisposable disposable)
        {
            if (disposable == null) return;
            if (_disposed) { disposable.Dispose(); return; }
            _disposables.Add(disposable);
        }

        public void Reset()
        {
            if (_disposed) return;
            _cts.Cancel();
            _cts.Dispose();
            _cts = new CancellationTokenSource();
            _cachedToken = _cts.Token;
            for (var i = _disposables.Count - 1; i >= 0; i--)
                _disposables[i].Dispose();
            _disposables.Clear();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _cts.Cancel();
            _cts.Dispose();
            _cachedToken = new CancellationToken(canceled: true);
            for (var i = _disposables.Count - 1; i >= 0; i--)
                _disposables[i].Dispose();
            _disposables.Clear();
        }
    }

    /// <summary>
    /// Central explicit scope holder for Application, GameSession, Run, Scene, and Transaction scopes.
    /// TransactionScope outlives Window/Run/Scene so closing UI never cancels in-flight commercial transactions (Ch 8).
    /// </summary>
    public sealed class LifecycleScopeRegistry : IDisposable
    {
        public ManagedLifetimeScope ApplicationScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.Application);
        public ManagedLifetimeScope GameSessionScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.GameSession);
        public ManagedLifetimeScope RunScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.Run);
        public ManagedLifetimeScope SceneScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.Scene);
        public ManagedLifetimeScope TransactionScope { get; } = new ManagedLifetimeScope(LifetimeScopeKind.Transaction);

        public void BeginNewRun() => RunScope.Reset();
        public void EndGameSession() { RunScope.Reset(); GameSessionScope.Reset(); }
        public void BeginSceneTransition() => SceneScope.Reset();

        public void Dispose()
        {
            RunScope.Dispose();
            SceneScope.Dispose();
            GameSessionScope.Dispose();
            TransactionScope.Dispose();
            ApplicationScope.Dispose();
        }
    }
}
