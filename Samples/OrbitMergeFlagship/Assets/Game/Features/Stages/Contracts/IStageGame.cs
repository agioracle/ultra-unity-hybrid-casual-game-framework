namespace Game.Features.Stages.Contracts
{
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
