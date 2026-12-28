using System;
using Game.Core;
using Game.Features.Stages.Contracts;
using HCGF.Contracts.Platform;

namespace Game.Features.Stages
{
    public sealed class LightsUseCase : IStageGame
    {
        private readonly IHapticsService _haptics;
        private SwitchGrid _board;

        public LightsUseCase(IHapticsService haptics)
        {
            _haptics = haptics ?? throw new ArgumentNullException(nameof(haptics));
        }

        public int this[int index] => _board[index];
        public int Stage { get; private set; } = 1;
        public bool Won => _board.Finished;
        public bool Finished => Won;
        public string Stats => $"Level {Stage}     Moves: {_board.Moves}";
        public string Status { get; private set; }

        // Only Next Level advances. Reopening starts a fresh board at the current level.
        public LightsUseCase Open()
        {
            _board = null;
            return this;
        }

        public void StartRound()
        {
            if (_board?.Finished == true) Stage++;
            _board = new SwitchGrid(Stage);
            Status = "Switch off every light. Each tap flips a cross.";
        }

        public bool Tap(int index)
        {
            if (_board == null) return false;
            if (!_board.Press(index)) return false;
            Status = Won ? "All lights off!" : "Tap a tile to flip it and its neighbors.";
            _haptics.Play(Won ? HapticIntensity.Success : HapticIntensity.Light);
            return true;
        }
    }
}
