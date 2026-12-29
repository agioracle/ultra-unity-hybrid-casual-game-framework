using System;
using Game.Core;
using Game.Features.Stages.Contracts;
using HCGF.Contracts.Platform;

namespace Game.Features.Stages
{
    public sealed class PulseUseCase : IStageGame
    {
        private readonly IHapticsService _haptics;
        private PulseRound _board;

        public PulseUseCase(IHapticsService haptics)
        {
            _haptics = haptics ?? throw new ArgumentNullException(nameof(haptics));
        }

        public int this[int index] => _board[index];
        public int Stage => _board.Stage;
        public bool Won => _board.Won;
        public bool Finished => _board.Finished;
        public string Stats => $"Stage {Stage}/3   Shots {_board.Shots}   Left {_board.Left}   Chain {_board.Chain}";
        public string Status { get; private set; }

        public void StartRound()
        {
            _board = new PulseRound(_board == null ? 1 : Won ? Stage % 3 + 1 : Stage);
            Status = "Tap to subtract 1. Zero hits four neighbors.";
        }

        public bool Tap(int index)
        {
            if (_board == null) return false;
            if (!_board.Tap(index)) return false;
            Status = Won ? "Cleared!" : Finished ? "Out of shots!" : "Chain " + _board.Chain;
            if (_board.RecentCount > 0)
            {
                Status += " Last:";
                for (var i = 0; i < _board.RecentCount; i++) Status += " " + (_board.Recent(i) + 1);
                if (_board.Dropped > 0) Status += " (+" + _board.Dropped + " earlier)";
            }
            _haptics.Play(Won ? HapticIntensity.Success : Finished ? HapticIntensity.Failure :
                _board.Chain >= 4 ? HapticIntensity.Heavy : HapticIntensity.Light);
            return true;
        }
    }
}
