using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace Game.Bootstrap
{
    // Each opening owns a scratch registry. No operation can end the game's real session.
    internal sealed class SessionLab : ISessionLab
    {
        private readonly Func<Run> _create;
        private Run _run;
        public SessionLab(Func<Run> create) => _create = create;
        public string Stats => _run.Stats;
        public string Open()
        {
            Dispose();
            _run = _create();
            return _run.SignIn("A");
        }
        public string Tap(int index) => index == 15 ? Open() : _run.Tap(index);
        public void Dispose() { _run?.Dispose(); _run = null; }

        internal sealed class Run : IDisposable
        {
            private readonly LifecycleScopeRegistry _scopes;
            private readonly PlayerSessionService _session;
            private readonly WindowScope _window;
            private readonly Func<SaveLab.Record, ShardedSaveService> _load;
            private SaveLab.Record _points;
            private ShardedSaveService _save, _writer;
            private ISaveBatch _batch;
            private UniTaskCompletionSource _gate;
            private string _result, _name;
            private bool _closed, _shutdown, _reentryBlocked;
            private CancellationToken _player, _game, _run, _scene, _ui, _transaction, _app;
            public string Stats => $"{_name}   Epoch {_session.Current.Epoch.Value}   Saved {_save?.GetSequence(SaveBucket.HotProgress) ?? 0}   Points {_points?.Value ?? 0}";

            public Run(LifecycleScopeRegistry scopes, PlayerSessionService session, WindowScope window,
                Func<SaveLab.Record, ShardedSaveService> load)
            {
                _scopes = scopes;
                _session = session;
                _window = window;
                _load = load;
            }

            public string SignIn(string name)
            {
                _session.SignIn(new PlatformScope("com.studio.sessionlab", "local", PlayerId.Parse("demo_" + name)), true);
                _name = name;
                _points = new SaveLab.Record(SaveBucket.HotProgress);
                _save = _load(_points);
                _save.LoadForCurrentSession();
                return _reentryBlocked ? "Nested sign-in blocked" : "Try Hold, Wait, then change owner.";
            }

            private void Close(bool dispose)
            {
                if (dispose) { _session.Dispose(); _closed = true; }
                else _session.SignOut();
                _name = dispose ? "Closed" : "Out";
                _points = null;
                _save = null;
            }

            private async UniTask ReceiveAsync(UniTask signal)
            {
                var owner = _session.Current;
                await signal;
                if (!_session.IsCurrent(owner)) { _result = "Stale callback blocked"; return; }
                if (_writer == _save) { _result = "Finish batch first"; return; }
                using var batch = _save.BeginBatch(SaveBucket.HotProgress);
                _points.Add(batch, 1);
                _result = _save.Commit(batch).Succeeded ? "Callback saved 1" : "Write failed";
            }

            private string Inspect()
            {
                string stopped = (_player.IsCancellationRequested ? " Player" : "") +
                    (_game.IsCancellationRequested ? " Game" : "") + (_run.IsCancellationRequested ? " Run" : "") +
                    (_scene.IsCancellationRequested ? " Scene" : "") + (_ui.IsCancellationRequested ? " UI" : "") +
                    (_transaction.IsCancellationRequested ? " Tx" : "") + (_app.IsCancellationRequested ? " App" : "");
                return !_app.CanBeCanceled ? "Tap Watch first" : stopped == "" ? "All live" : "Stopped:" + stopped;
            }

            public string Tap(int index)
            {
                if (_closed && index != 5 && index != 7 && index != 13 && index != 14)
                    return "Session closed. Reset to start.";
                switch (index)
                {
                    case 0: case 1: return SignIn(index == 0 ? "A" : "B");
                    case 2: Close(false); return "Signed out";
                    case 3: Close(true); return "Player service disposed";
                    case 4:
                        if (_save == null || _batch != null) return "Sign in or finish batch first";
                        _writer = _save;
                        _batch = _writer.BeginBatch(SaveBucket.HotProgress);
                        _points.Add(_batch, 10);
                        return "Draft +10. Finish to commit.";
                    case 5:
                        if (_batch == null) return "No draft";
                        try
                        {
                            var result = _writer.Commit(_batch);
                            return result.Succeeded ? "Saved 10" : "Rejected: " + result.Reason;
                        }
                        finally { _batch.Dispose(); _batch = null; _writer = null; }
                    case 6:
                        if (_save == null || _gate != null) return "Sign in or deliver first";
                        _gate = new UniTaskCompletionSource();
                        ReceiveAsync(_gate.Task).Forget();
                        return "Waiting for Deliver";
                    case 7:
                        if (_gate == null) return "Nothing waiting";
                        _gate.TrySetResult();
                        _gate = null;
                        return _result;
                    case 8: _scopes.BeginNewRun(); break;
                    case 9: _scopes.BeginSceneTransition(); break;
                    case 10: _window.CloseAndReset(); break;
                    case 11: _scopes.EndGameSession(); break;
                    case 12:
                        _player = _session.PlayerScope.Token;
                        _game = _scopes.GameSessionScope.Token;
                        _run = _scopes.RunScope.Token;
                        _scene = _scopes.SceneScope.Token;
                        _ui = _window.OpenToken;
                        _transaction = _scopes.TransactionScope.Token;
                        _app = _scopes.ApplicationScope.Token;
                        return Inspect();
                    case 13: return Inspect();
                    case 14: Shutdown(); break;
                    case 16:
                        if (!_session.Current.IsReady) return "Sign in first";
                        var previous = _session.Current;
                        _reentryBlocked = false;
                        using (var registration = _session.PlayerScope.Token.Register(() =>
                        {
                            try { _session.SignIn(previous.Scope, true); }
                            catch (InvalidOperationException) { _reentryBlocked = true; }
                        }))
                        {
                            SignIn(_name == "A" ? "B" : "A");
                        }
                        bool blocked = _reentryBlocked;
                        _reentryBlocked = false;
                        return blocked ? "Nested sign-in blocked" : "Owner fence failed";
                    default: return "Unknown action";
                }
                return Inspect();
            }

            private void Shutdown()
            {
                if (_shutdown) return;
                _shutdown = true;
                Close(true);
                _window.Dispose();
                _scopes.Dispose();
            }

            public void Dispose()
            {
                Shutdown();
                _gate?.TrySetResult();
                _gate = null;
                _batch?.Dispose();
                _batch = null;
            }
        }
    }
}
