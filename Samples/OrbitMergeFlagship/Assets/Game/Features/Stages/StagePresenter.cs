using System.Collections.Generic;
using Game.Core;
using Game.Features.Stages.Contracts;
using UnityEngine;

namespace Game.Features.Stages
{
    public sealed class StagePresenter : IStagePresenter
    {
        public void Render(IStageView view, BoardMode mode, int stage, string stats, IReadOnlyList<int> cells,
            bool finished, bool won)
        {
            if (mode == BoardMode.Memory || mode == BoardMode.Lights)
            {
                bool memory = mode == BoardMode.Memory;
                view.SetStageHeading(memory ? "Memory Pairs" : "Lights Out", stats,
                    memory ? "New Round" : won ? "Next Level" : "Restart");
                for (var i = 0; i < cells.Count; i++)
                {
                    var value = cells[i];
                    var label = memory ? (value == 0 ? "?" : ((char)('A' + value - 1)).ToString()) :
                        value == 1 ? "ON" : "-";
                    var tint = value == 0 ? Color.white : memory ? new Color(.45f, 1f, .83f) : new Color(1f, .85f, .25f);
                    view.SetStageCell(i, label, 50, tint, !finished);
                }
                return;
            }
            var title = mode == BoardMode.Pulse ? "Pulse   /   Clear all fuses" :
                stage == 3 ? "Prism   /   All * and 8 hits to X" : "Prism   /   Collect all * then reach X";
            view.SetStageHeading(title, stats, won ? "Next Stage" : "Retry");
            for (var i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                if (mode == BoardMode.Pulse)
                {
                    var tone = cell == 1 ? Color.yellow : cell == 2 ? Color.cyan : cell == 3 ? Color.white : Color.gray;
                    view.SetStageCell(i, cell == 0 ? "." : cell.ToString(), 44, tone, !finished && cell > 0);
                    continue;
                }
                var tile = cell % 10;
                var text = tile == PrismRound.Source ? "Fire" : tile == PrismRound.Exit ? "X" :
                    tile == PrismRound.Star ? "*" : tile == PrismRound.Slash ? "/" :
                    tile == PrismRound.Backslash ? "\\" : tile == PrismRound.Wall ? "#" : cell >= 10 ? "+" : ".";
                var color = cell >= 10 ? Color.yellow : tile == PrismRound.Star ? new Color(1,.65f,.2f) :
                    tile == PrismRound.Source || tile == PrismRound.Exit ? Color.cyan :
                    tile == PrismRound.Wall || tile == 0 ? Color.gray : Color.white;
                var interactive = tile == PrismRound.Source || tile == PrismRound.Slash || tile == PrismRound.Backslash;
                view.SetStageCell(i, text, tile == PrismRound.Source ? 33 : 52, color, !finished && interactive);
            }
        }
    }
}
