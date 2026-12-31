using System.Collections.Generic;

namespace Game.Features.Duel.Contracts
{
    public interface IDuelRound
    {
        int this[int index] { get; }
        bool Finished { get; }
        bool Won { get; }
        string Status { get; }
        bool Play(int index);
    }

    public interface IDuelView
    {
        void SetDuelHeading(string title, string players);
        void SetDuelCell(int index, string mark, bool enabled);
    }

    public interface IDuelPresenter
    {
        void Render(IDuelView view, IReadOnlyList<int> cells, bool finished);
    }
}
