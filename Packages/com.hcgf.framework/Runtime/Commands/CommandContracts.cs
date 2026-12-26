using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace HCGF.Runtime.Commands
{
    /// <summary>
    /// Synchronous fire-and-forget command encapsulating an executable action.
    /// </summary>
    public interface ICommand
    {
        void Execute();
    }

    /// <summary>
    /// Reversible synchronous command supporting Undo/Redo and atomic rollback.
    /// </summary>
    public interface IUndoableCommand : ICommand
    {
        void Undo();
    }

    /// <summary>
    /// Asynchronous command for multi-frame Unity operations (animations, cutscenes, async loads, network).
    /// </summary>
    public interface IAsyncCommand
    {
        UniTask ExecuteAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Reversible asynchronous command supporting animated or async rollback.
    /// </summary>
    public interface IAsyncUndoableCommand : IAsyncCommand
    {
        UniTask UndoAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Optional precondition guard allowing invokers to skip invalid commands without polluting queues or history.
    /// </summary>
    public interface IConditionalCommand
    {
        bool CanExecute();
    }

    public enum CommandExecutionKind : byte
    {
        Executed = 0,
        Undone = 1,
        Redone = 2,
        Skipped = 3,
        Faulted = 4
    }

    public readonly struct CommandExecutionEvent
    {
        public object Command { get; }
        public CommandExecutionKind Kind { get; }
        public Exception Error { get; }

        public CommandExecutionEvent(object command, CommandExecutionKind kind, Exception error = null)
        {
            Command = command;
            Kind = kind;
            Error = error;
        }
    }

    // Snapshot only on subscription changes. Dispatch must not allocate or alter the command outcome.
    internal struct CommandObservers
    {
        private Action<CommandExecutionEvent> _handlers;
        private Delegate[] _snapshot;

        public bool HasListeners => _snapshot != null;

        public void Add(Action<CommandExecutionEvent> handler)
        {
            _handlers += handler;
            _snapshot = _handlers?.GetInvocationList();
        }

        public void Remove(Action<CommandExecutionEvent> handler)
        {
            _handlers -= handler;
            _snapshot = _handlers?.GetInvocationList();
        }

        public void Publish(CommandExecutionEvent outcome)
        {
            if (_snapshot == null) return;
            foreach (Action<CommandExecutionEvent> listener in _snapshot)
            {
                try { listener(outcome); }
                catch (Exception) { /* Diagnostics must not interrupt the remaining listeners. */ }
            }
        }
    }
}
