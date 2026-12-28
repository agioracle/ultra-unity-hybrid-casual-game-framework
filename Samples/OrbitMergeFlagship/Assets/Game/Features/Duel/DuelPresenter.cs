using System.Collections.Generic;
using Game.Features.Duel.Contracts;

namespace Game.Features.Duel
{
    // Read the published snapshot. Never request another move while rendering.
    public sealed class DuelPresenter : IDuelPresenter
    {
        public void Render(IDuelView view, IReadOnlyList<int> cells, bool finished)
        {
            view.SetDuelHeading("Line Duel   /   Three in a row", "You: X     Computer: O");
            for (var i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                view.SetDuelCell(i, cell == 1 ? "X" : cell == 2 ? "O" : "+", !finished && cell == 0);
            }
        }
    }
}
