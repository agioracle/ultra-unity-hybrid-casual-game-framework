using System;
using Game.Core;
using Game.Features.Stages.Contracts;
using HCGF.Contracts.Platform;

namespace Game.Features.Stages
{
    public sealed class PrismUseCase : IStageGame
    {
        private readonly IHapticsService _haptics;
        private PrismRound _board;
        private string _buzz;

        public PrismUseCase(IHapticsService haptics)
        {
            _haptics = haptics ?? throw new ArgumentNullException(nameof(haptics));
        }

        public int this[int index] => _board[index] + (_board.Lit(index) ? 10 : 0);
        public int Stage => _board.Stage;
        public bool Won => _board.Won;
        public bool Finished => _board.Finished;
        public string Stats => $"Stage {Stage}/3   Shots {_board.Shots}   * {_board.Collected}/{_board.Total}   Hits {_board.Bounces}   {_buzz}";
        public string Status { get; private set; }

        public void StartRound()
        {
            _board = new PrismRound(_board == null ? 1 : Won ? Stage % 3 + 1 : Stage);
            _buzz = "Buzz -";
            Status = Stage == 3 ? "Bounce 8 times. Use one mirror twice!" : "Rotate mirrors. Fire goes right. Collect * then X.";
        }

        public bool Tap(int index)
        {
            if (_board == null) return false;
            if (index != 0)
            {
                if (!_board.Rotate(index)) return false;
                Status = "Mirror turned. Tap Fire to launch.";
                return true;
            }
            if (!_board.Fire()) return false;
            // Play the outcome first. Same-frame bounces share the cooldown.
            var diagnostics = _haptics as IHapticsDiagnostics;
            var before = diagnostics?.PlayedCount;
            _haptics.Play(Won ? HapticIntensity.Success : Finished ? HapticIntensity.Failure : HapticIntensity.Medium);
            for (int i = 0; i < _board.Bounces; i++) _haptics.Play(HapticIntensity.Light);
            _buzz = before.HasValue ? $"Buzz {diagnostics.PlayedCount - before.Value}/{1 + _board.Bounces}" : "Buzz N/A";
            Status = Won ? "Beam complete!" : Finished ? "Out of shots. Retry." : "Miss. Adjust mirrors and fire again.";
            return true;
        }
    }
}
