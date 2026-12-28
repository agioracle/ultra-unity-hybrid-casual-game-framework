using Game.Core;
using Game.Features.Duel.Contracts;

namespace Game.Features.Duel
{
    // One instance per round. The host owns navigation and cross-game progression.
    public sealed class DuelUseCase : IDuelRound
    {
        private readonly LineDuel _board = new LineDuel();

        public int this[int index] => _board[index];
        public bool Finished => _board.Finished;
        public bool Won => _board.Winner == 1;
        public string Status => _board.Moves == 0 ? "You play X. Tap a cell to make three in a row." :
            Won ? "You win!" : _board.Winner == 2 ? "AI wins." : Finished ? "Draw." : "Your move";

        public bool Play(int index) => _board.Play(index);
    }
}
