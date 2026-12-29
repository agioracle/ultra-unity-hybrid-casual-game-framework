using System;
using Game.Core;
using HCGF.Runtime.Commands;

namespace Game.Bootstrap.Gameplay
{
    internal sealed class MoveHistory : IMoveHistory
    {
        private readonly CommandHistory _commands = new CommandHistory(64);
        public bool CanUndo => _commands.CanUndo;
        public bool CanRedo => _commands.CanRedo;
        public void Record(Action apply, Action revert) => _commands.Execute(new Move(apply, revert));
        public bool Undo() => _commands.Undo();
        public bool Redo() => _commands.Redo();
        public void Clear() => _commands.Clear();

        private sealed class Move : IUndoableCommand
        {
            private readonly Action _apply;
            private readonly Action _revert;

            public Move(Action apply, Action revert)
            {
                _apply = apply;
                _revert = revert;
            }

            public void Execute() => _apply();
            public void Undo() => _revert();
        }
    }
}
