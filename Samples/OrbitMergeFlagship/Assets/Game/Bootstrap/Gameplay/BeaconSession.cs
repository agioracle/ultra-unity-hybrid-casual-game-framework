using System;
using Game.Core;
using HCGF.Contracts.Time;
using HCGF.Runtime.StateMachine;

namespace Game.Bootstrap.Gameplay
{
    internal sealed class BeaconSession : IBeaconSession
    {
        private const int Idle = 0, Playing = 1, Frozen = 2, Ended = 3;
        private readonly StateMachine<int, BeaconSession> _machine;
        private readonly ITimerService _timers;
        private TimerHandle _deadline;
        private Action<string> _render;

        public BeaconRound Round { get; private set; }
        public bool Paused => _machine.CurrentId == Frozen;

        public BeaconSession(ITimerService timers)
        {
            _timers = timers;
            _machine = new StateMachine<int, BeaconSession>(this);
            _machine.Register(Idle, new Phase(s => s.Cancel()));
            _machine.Register(Playing, new Phase(s => s.ArmOrResume()));
            _machine.Register(Frozen, new Phase(s => s._timers.Pause(s._deadline)));
            _machine.Register(Ended, new Phase(s => s.Cancel()));
            _machine.TryTransition(Idle);
        }

        public void Start(Action<string> render)
        {
            Stop();
            Round = new BeaconRound();
            _render = render;
            _machine.TryTransition(Playing);
            render("Hit GO eight times. NEXT shows the path.");
        }

        public void Stop()
        {
            _machine.TryTransition(Idle);
            Round = null;
            _render = null;
        }

        public void TogglePause()
        {
            if (Round == null || Round.Finished) return;
            _machine.TryTransition(Paused ? Playing : Frozen);
            _render(Paused ? "Paused. Tap Resume to continue." : "Back in play. Hit GO!");
        }

        private void ArmOrResume()
        {
            if (!_timers.Resume(_deadline))
                _deadline = _timers.Schedule(Round.Deadline, Expire);
        }

        private void Cancel()
        {
            _timers.Cancel(_deadline);
            _deadline = default;
        }

        private void Expire() => Advance(null);
        public bool Tap(int cell) => Advance(cell);

        private bool Advance(int? cell)
        {
            if (_machine.CurrentId != Playing) return false;
            int hits = Round.Hits;
            if (!Round.Advance(cell)) return false;
            Cancel();
            _machine.TryTransition(Round.Finished ? Ended : Playing);
            _render(Round.Won ? "Signal locked!" : Round.Finished ? "Signal lost. Try again." :
                !cell.HasValue ? "Timeout! Follow GO." : Round.Hits > hits ? "Hit! Keep going." : "Miss! Aim for GO.");
            return true;
        }

        private sealed class Phase : IState<BeaconSession>
        {
            private readonly Action<BeaconSession> _enter;
            public Phase(Action<BeaconSession> enter) => _enter = enter;
            public void OnEnter(BeaconSession session) => _enter(session);
            public void OnExit(BeaconSession session) { }
            public void OnTick(BeaconSession session, float dt) { }
        }
    }
}
