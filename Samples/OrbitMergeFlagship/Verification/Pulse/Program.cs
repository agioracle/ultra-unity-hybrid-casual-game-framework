using System;
using Game.Features.Stages;
using Game.Features.Stages.Contracts;
using HCGF.Contracts.Platform;

internal static class Program
{
    private static void Main()
    {
        var feedback = new RecordingHaptics();
        IStageGame game = new PulseUseCase(feedback);
        Check(!game.Tap(0) && feedback.Count == 0, "input before start");
        game.StartRound();
        Check(game.Stage == 1 && !game.Finished && game[0] == 2, "initial board");
        Check(!game.Tap(-1) && !game.Tap(16) && feedback.Count == 0, "invalid input");
        Check(game.Tap(0) && game[0] == 1 && feedback.Last == HapticIntensity.Light, "first move");
        Check(game.Tap(1) && game.Finished && !game.Won && feedback.Last == HapticIntensity.Failure, "loss");
        Check(!game.Tap(2) && feedback.Count == 2, "locked after loss");

        game.StartRound();
        Check(game.Stage == 1 && game[0] == 2 && !game.Finished, "retry");
        Check(game.Tap(2) && !game.Tap(2) && feedback.Count == 3, "spent fuse");
        Check(game.Tap(7) && game.Won && game.Finished && feedback.Last == HapticIntensity.Success, "win");
        Check(!game.Tap(0) && feedback.Count == 4, "locked after win");
        game.StartRound();
        Check(game.Stage == 2 && !game.Finished, "next stage");
        Console.WriteLine("Pulse PASS: loss -> retry -> win -> stage 2, feedback calls = " + feedback.Count);
    }

    private static void Check(bool condition, string step)
    {
        if (!condition) throw new InvalidOperationException("Pulse failed at " + step);
    }

    private sealed class RecordingHaptics : IHapticsService
    {
        public bool Enabled { get; set; } = true;
        public HapticStrength Strength { get; set; } = HapticStrength.Normal;
        public HapticIntensity Last { get; private set; }
        public int Count { get; private set; }
        public void Play(HapticIntensity intensity)
        {
            Last = intensity;
            Count++;
        }
    }
}
