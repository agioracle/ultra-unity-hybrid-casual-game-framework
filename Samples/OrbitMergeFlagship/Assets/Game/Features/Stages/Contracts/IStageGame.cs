namespace Game.Features.Stages.Contracts
{
    /// <summary>
    /// Call StartRound before reading the board. Tap returns false before start or for
    /// rejected input. Restart and progression rules belong to the selected game.
    /// </summary>
    public interface IStageGame
    {
        int this[int index] { get; }
        int Stage { get; }
        bool Won { get; }
        bool Finished { get; }
        string Stats { get; }
        string Status { get; }
        void StartRound();
        bool Tap(int index);
    }
}
