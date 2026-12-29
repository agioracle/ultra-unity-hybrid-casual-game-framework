using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using Game.Features.OrbitMerge;
using HCGF.Runtime.Commands;

namespace Game.Bootstrap.Gameplay
{
    internal sealed class ForgeTurn : IForgeTurn
    {
        private readonly CommandQueue _queue = new CommandQueue { ContinueOnFault = false };
        public bool Busy => _queue.IsRunning;
        public void Cancel() => _queue.CancelCurrent();
        public void Dispose() => _queue.Dispose();

        public async UniTask<string> PlayAsync(ForgeRound round, Action<string> render, CancellationToken ct)
        {
            var chain = new AsyncCompositeCommand();
            for (int i = 0; i < round.Count; i++)
                chain.Add(new Step(round, round[i], render));
            _queue.Enqueue(chain);
            _queue.Enqueue(new Counter(round));
            try
            {
                await _queue.DrainAsync(ct);
                round.Clear();
                return round.Won ? "Boss defeated!" : round.Finished ? "Defeat. Retry with a shield." :
                    "Plan the next three moves.";
            }
            catch (NoEnergy) { return "Low energy. Turn undone. Edit the plan."; }
            catch (OperationCanceledException) { return "Turn cancelled. Plan kept."; }
            finally { _queue.ClearPending(); }
        }

        private sealed class NoEnergy : Exception { }

        private sealed class Step : IAsyncUndoableCommand
        {
            private readonly ForgeRound _round;
            private readonly ForgeMove _move;
            private readonly Action<string> _render;
            private ForgeRound.Combat _before;
            public Step(ForgeRound round, ForgeMove move, Action<string> render)
            {
                _round = round;
                _move = move;
                _render = render;
            }

            public async UniTask ExecuteAsync(CancellationToken ct)
            {
                _before = _round.State;
                if (_round.Won) return;
                _render("Casting " + _move + "...");
                await UniTask.Delay(350, ignoreTimeScale: true, cancellationToken: ct);
                ct.ThrowIfCancellationRequested();
                if (!_round.TryApply(_move)) throw new NoEnergy();
            }

            public UniTask UndoAsync(CancellationToken ct)
            {
                _round.Restore(_before);
                return UniTask.CompletedTask;
            }
        }

        private sealed class Counter : ICommand, IConditionalCommand
        {
            private readonly ForgeRound _round;
            public Counter(ForgeRound round) => _round = round;
            public bool CanExecute() => !_round.Finished;
            public void Execute() => _round.Retaliate();
        }
    }
}
