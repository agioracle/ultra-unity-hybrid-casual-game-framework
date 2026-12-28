using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using HCGF.Contracts.Modules;
using HCGF.Contracts.UI;
using HCGF.Kernel.Results;
using HCGF.UI;

namespace Game.Features.Expedition
{
    [HcgfWindow(Layer = UILayer.Popup, Cache = true, CloseOnBack = true)]
    public sealed class ExpeditionPresenter : WindowPresenterBase<ExpeditionView, object>
    {
        private readonly ExpeditionUseCase _game;
        private readonly Func<CancellationToken, UniTask<OperationResult>> _video;
        private readonly Action _back, _walletChanged;
        private CancellationToken _window;
        private bool _busy;
        private int _shownSpent;
        private long _shownDay;
        private string _notice;
        public override bool CacheOnClose => true;

        public ExpeditionPresenter(ExpeditionUseCase game,
            Func<CancellationToken, UniTask<OperationResult>> video, Action walletChanged, Action back)
        {
            _game = game;
            _video = video;
            _back = back;
            _walletChanged = walletChanged;
        }

        protected override UniTask OnOpenAsync(object args, CancellationToken windowCt)
        {
            _window = windowCt;
            View.Press += Press;
            var initialNotice = _busy
                ? "Finishing rewarded video..."
                : (_game.Read().Active ? "Battle resumed" : "Clear all three stages to finish a tour");
            Render(initialNotice);
            RefreshClockAsync(windowCt).Forget();
            return UniTask.CompletedTask;
        }

        private async UniTask RefreshClockAsync(CancellationToken ct)
        {
            while (!await UniTask.Delay(1000, ignoreTimeScale: true, cancellationToken: ct).SuppressCancellationThrow())
            {
                if (ct.IsCancellationRequested) return;
                var state = _game.Read();
                if (state.Spent != _shownSpent || state.Day != _shownDay)
                    Render(_notice == ExpeditionUseCase.Resting && state.Spent < 3 ? "Stamina restored" : _notice);
            }
        }

        protected override void OnBeforeClose() => View.Press -= Press;

        private void Press(int key)
        {
            if (key == 8) { _back(); return; }
            if (_busy) return;
            if (_game.Recover() is string notice) { Render(notice); _walletChanged?.Invoke(); return; }
            if (key == 7) { WatchAsync(_window).Forget(); return; }
            long before = _game.Coins;
            Render(key < 4 ? _game.Move((ForgeMove)(key + 1)) :
                key == 4 ? _game.Start() : key == 5 ? _game.Upgrade() : _game.Claim());
            if (before != _game.Coins) _walletChanged();
        }

        private async UniTask WatchAsync(CancellationToken ct)
        {
            _busy = true;
            Render("Requesting rewarded video...");
            string message = "Video unavailable";
            bool rewarded = false;
            try
            {
                var result = await _video(ct);
                rewarded = result.Succeeded;
                message = rewarded ? "Video reward +200 coins" : "Video: " + result.Status;
                if (rewarded) _walletChanged?.Invoke();
            }
            catch (OperationCanceledException)
            {
                message = "Video closed";
            }
            catch (Exception ex)
            {
                message = "Video error: " + ex.Message;
            }
            finally
            {
                _busy = false;
                if (!_window.IsCancellationRequested)
                    Render(rewarded ? message : (ct.IsCancellationRequested ? "Video closed" : message));
            }
        }

        private void Render(string notice)
        {
            var s = _game.Read();
            _shownSpent = s.Spent;
            _shownDay = s.Day;
            _notice = notice;
            var b = s.Battle;
            var round = new ForgeRound(s.Stage);
            if (s.Active) round.Restore(b);
            var stats = $"Tour {1 + s.Wins / 3}    Stage {s.Stage}/3    Stamina {3 - s.Spent}/3\n" +
                $"Free coins {_game.Coins}    Armor {_game.Armor}/3    Wins {s.Wins}";
            var combat = s.Active
                ? $"Boss {b.Boss}    Hits for {round.Attack} in {3 - s.Moves} moves\nHP {b.Health}    Shield {b.Shield}    Energy {b.Energy}/5"
                : $"Boss {round.State.Boss}    Start HP {8 + 2 * _game.Armor}    Win +{20 * s.Stage} coins\n+1 stamina per minute   /   +2 HP per armor";
            bool claimed = s.ClaimedDay >= s.Day;
            View.Render(stats, combat, claimed ? "Daily chest collected" :
                $"Daily hunt   {s.DailyWins}/2 wins    +50 coins", notice, s.Active,
                !s.Active && _game.Armor < 3 && _game.Coins >= 20, !claimed && s.DailyWins == 2, _busy);
        }
    }
}
