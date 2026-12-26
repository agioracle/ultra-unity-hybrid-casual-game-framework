using System.Collections.Generic;
using Game.Core;
using UnityEngine;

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

    public interface IStageView
    {
        void SetStageHeading(string title, string stats, string action);
        void SetStageCell(int index, string label, int size, Color color, bool enabled);
    }

    public interface IStagePresenter
    {
        void Render(IStageView view, BoardMode mode, int stage, string stats, IReadOnlyList<int> cells,
            bool finished, bool won);
    }
}
