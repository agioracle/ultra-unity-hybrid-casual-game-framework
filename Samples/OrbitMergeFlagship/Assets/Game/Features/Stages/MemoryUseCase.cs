using System;
using Game.Core;
using Game.Features.Stages.Contracts;
using HCGF.Contracts.Platform;

namespace Game.Features.Stages
{
    public sealed class MemoryUseCase : IStageGame
    {
        private readonly IHapticsService _haptics;
        private MemoryPairs _board;
        private ulong _deal;

        public MemoryUseCase(IHapticsService haptics)
        {
            _haptics = haptics ?? throw new ArgumentNullException(nameof(haptics));
        }

        public int this[int index] => _board[index];
        public int Stage => 1;
        public bool Won => _board.Finished;
        public bool Finished => Won;
        public string Stats => $"Pairs: {_board.Pairs}/8     Attempts: {_board.Attempts}";
        public string Status { get; private set; }

        public void StartRound()
        {
            _board = new MemoryPairs(++_deal);
            Status = "Find all eight pairs. Tap another card after a miss.";
        }

        public bool Tap(int index)
        {
            if (_board == null) return false;
            if (!_board.Flip(index)) return false;
            Status = Won ? "All pairs found!" : "Match two letters.";
            _haptics.Play(Won ? HapticIntensity.Success : HapticIntensity.Light);
            return true;
        }
    }
}
