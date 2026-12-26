using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace HCGF.Runtime.Commands
{
    /// <summary>
    /// Atomic synchronous macro command. Executes sub-commands in order and automatically
    /// rolls back completed undoable steps in reverse order if any step throws.
    /// </summary>
    public sealed class CompositeCommand : IUndoableCommand, IConditionalCommand
    {
        private readonly List<IUndoableCommand> _commands;

        public int Count => _commands.Count;

        public CompositeCommand(IEnumerable<IUndoableCommand> commands = null)
        {
            _commands = commands != null ? new List<IUndoableCommand>(commands) : new List<IUndoableCommand>();
        }

        public void Add(IUndoableCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            _commands.Add(command);
        }

        public bool CanExecute()
        {
            for (var i = 0; i < _commands.Count; i++)
            {
                if (_commands[i] is IConditionalCommand cond && !cond.CanExecute())
                    return false;
            }
            return _commands.Count > 0;
        }

        public void Execute()
        {
            var executed = 0;
            try
            {
                for (var i = 0; i < _commands.Count; i++)
                {
                    _commands[i].Execute();
                    executed++;
                }
            }
            catch
            {
                for (var i = executed - 1; i >= 0; i--)
                {
                    try { _commands[i].Undo(); }
                    catch { /* Best-effort rollback preserving original exception */ }
                }
                throw;
            }
        }

        public void Undo()
        {
            for (var i = _commands.Count - 1; i >= 0; i--)
                _commands[i].Undo();
        }
    }

    /// <summary>
    /// Atomic asynchronous macro command. Executes async sub-commands sequentially and automatically
    /// rolls back completed steps in reverse order if any step fails or is cancelled.
    /// </summary>
    public sealed class AsyncCompositeCommand : IAsyncUndoableCommand, IConditionalCommand
    {
        private readonly List<IAsyncUndoableCommand> _commands;

        public int Count => _commands.Count;

        public AsyncCompositeCommand(IEnumerable<IAsyncUndoableCommand> commands = null)
        {
            _commands = commands != null ? new List<IAsyncUndoableCommand>(commands) : new List<IAsyncUndoableCommand>();
        }

        public void Add(IAsyncUndoableCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            _commands.Add(command);
        }

        public bool CanExecute()
        {
            for (var i = 0; i < _commands.Count; i++)
            {
                if (_commands[i] is IConditionalCommand cond && !cond.CanExecute())
                    return false;
            }
            return _commands.Count > 0;
        }

        public async UniTask ExecuteAsync(CancellationToken ct = default)
        {
            var executed = 0;
            try
            {
                for (var i = 0; i < _commands.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    await _commands[i].ExecuteAsync(ct);
                    executed++;
                    // A step may complete after cancellation, including the last one.
                    ct.ThrowIfCancellationRequested();
                }
            }
            catch
            {
                for (var i = executed - 1; i >= 0; i--)
                {
                    try { await _commands[i].UndoAsync(CancellationToken.None); }
                    catch { /* Best-effort rollback preserving original exception */ }
                }
                throw;
            }
        }

        public async UniTask UndoAsync(CancellationToken ct = default)
        {
            for (var i = _commands.Count - 1; i >= 0; i--)
            {
                ct.ThrowIfCancellationRequested();
                await _commands[i].UndoAsync(ct);
            }
        }
    }
}
