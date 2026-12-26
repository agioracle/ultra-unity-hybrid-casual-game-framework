using System;
using System.Collections.Generic;

namespace HCGF.Runtime.Commands
{
    /// <summary>
    /// Bounded, ring-backed Undo/Redo command history with precondition checks,
    /// branch-on-execute semantics, transaction grouping, exception safety, and execution observation hooks.
    /// </summary>
    public sealed class CommandHistory
    {
        private readonly IUndoableCommand[] _undoRing;
        private readonly IUndoableCommand[] _redoStack;
        private int _undoHead;
        private int _undoCount;
        private int _redoCount;
        private int _branch;
        private List<IUndoableCommand> _activeTransaction;

        public int Capacity => _undoRing.Length;
        public int UndoCount => _undoCount;
        public int RedoCount => _redoCount;
        public bool CanUndo => _undoCount > 0 && _activeTransaction == null;
        public bool CanRedo => _redoCount > 0 && _activeTransaction == null;
        public bool IsInTransaction => _activeTransaction != null;
        public int Branch => _branch;

        private Action _changed;
        private Delegate[] _changeListeners;
        public event Action Changed
        {
            add { _changed += value; _changeListeners = _changed?.GetInvocationList(); }
            remove { _changed -= value; _changeListeners = _changed?.GetInvocationList(); }
        }

        private void NotifyChanged()
        {
            if (_changeListeners == null) return;
            foreach (Action handler in _changeListeners)
            {
                try { handler(); }
                catch (Exception) { /* The history mutation has already committed. */ }
            }
        }

        private CommandObservers _observers;
        public event Action<CommandExecutionEvent> Observed
        {
            add => _observers.Add(value);
            remove => _observers.Remove(value);
        }

        public CommandHistory(int capacity = 64)
        {
            if (capacity < 1)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be >= 1.");
            _undoRing = new IUndoableCommand[capacity];
            _redoStack = new IUndoableCommand[capacity];
        }

        public bool Execute(IUndoableCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));

            if (command is IConditionalCommand cond && !cond.CanExecute())
            {
                _observers.Publish(new CommandExecutionEvent(command, CommandExecutionKind.Skipped));
                return false;
            }

            try
            {
                command.Execute();
            }
            catch (Exception ex)
            {
                _observers.Publish(new CommandExecutionEvent(command, CommandExecutionKind.Faulted, ex));
                throw;
            }

            if (_activeTransaction != null)
            {
                _activeTransaction.Add(command);
                _observers.Publish(new CommandExecutionEvent(command, CommandExecutionKind.Executed));
                return true;
            }

            CommitEntry(command);
            _observers.Publish(new CommandExecutionEvent(command, CommandExecutionKind.Executed));
            return true;
        }

        /// <summary>
        /// Groups multiple Execute() calls into a single atomic CompositeCommand entry upon CommitTransaction().
        /// Disposing the returned scope without calling CommitTransaction() rolls back all executed steps.
        /// </summary>
        public TransactionScope BeginTransaction()
        {
            if (_activeTransaction != null)
                throw new InvalidOperationException("Nested transactions are not supported.");
            _activeTransaction = new List<IUndoableCommand>(4);
            return new TransactionScope(this);
        }

        public void CommitTransaction()
        {
            if (_activeTransaction == null)
                throw new InvalidOperationException("No active transaction to commit.");

            var steps = _activeTransaction;
            _activeTransaction = null;

            if (steps.Count == 0) return;

            IUndoableCommand entry = steps.Count == 1 ? steps[0] : new CompositeCommand(steps);
            CommitEntry(entry);
        }

        public void RollbackTransaction()
        {
            if (_activeTransaction == null)
                return;

            var steps = _activeTransaction;
            _activeTransaction = null;

            for (var i = steps.Count - 1; i >= 0; i--)
            {
                try
                {
                    steps[i].Undo();
                    _observers.Publish(new CommandExecutionEvent(steps[i], CommandExecutionKind.Undone));
                }
                catch (Exception ex)
                {
                    _observers.Publish(new CommandExecutionEvent(steps[i], CommandExecutionKind.Faulted, ex));
                }
            }
        }

        public bool Undo()
        {
            if (!CanUndo) return false;

            var topIdx = (_undoHead + _undoCount - 1) % _undoRing.Length;
            var cmd = _undoRing[topIdx];
            try
            {
                cmd.Undo();
            }
            catch (Exception ex)
            {
                _observers.Publish(new CommandExecutionEvent(cmd, CommandExecutionKind.Faulted, ex));
                throw;
            }

            _undoRing[topIdx] = null;
            _undoCount--;
            _redoStack[_redoCount++] = cmd;
            _observers.Publish(new CommandExecutionEvent(cmd, CommandExecutionKind.Undone));
            NotifyChanged();
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;

            var cmd = _redoStack[_redoCount - 1];
            try
            {
                cmd.Execute();
            }
            catch (Exception ex)
            {
                _observers.Publish(new CommandExecutionEvent(cmd, CommandExecutionKind.Faulted, ex));
                throw;
            }

            _redoStack[--_redoCount] = null;
            PushUndo(cmd);
            _observers.Publish(new CommandExecutionEvent(cmd, CommandExecutionKind.Redone));
            NotifyChanged();
            return true;
        }

        public void Clear()
        {
            if (_activeTransaction != null)
                RollbackTransaction();

            var hadAny = _undoCount > 0 || _redoCount > 0;
            Array.Clear(_undoRing, 0, _undoRing.Length);
            _undoHead = 0;
            _undoCount = 0;
            ClearRedoInternal();
            if (hadAny)
            {
                _branch++;
                NotifyChanged();
            }
        }

        private void CommitEntry(IUndoableCommand entry)
        {
            if (_redoCount > 0)
            {
                ClearRedoInternal();
                _branch++;
            }

            PushUndo(entry);
            NotifyChanged();
        }

        private void PushUndo(IUndoableCommand command)
        {
            if (_undoCount < _undoRing.Length)
            {
                var idx = (_undoHead + _undoCount) % _undoRing.Length;
                _undoRing[idx] = command;
                _undoCount++;
            }
            else
            {
                _undoRing[_undoHead] = command;
                _undoHead = (_undoHead + 1) % _undoRing.Length;
            }
        }

        private void ClearRedoInternal()
        {
            if (_redoCount == 0) return;
            Array.Clear(_redoStack, 0, _redoCount);
            _redoCount = 0;
        }

        public struct TransactionScope : IDisposable
        {
            private CommandHistory _owner;
            private bool _completed;

            internal TransactionScope(CommandHistory owner)
            {
                _owner = owner;
                _completed = false;
            }

            public void Commit()
            {
                if (_completed || _owner == null) return;
                _completed = true;
                _owner.CommitTransaction();
            }

            public void Dispose()
            {
                if (_completed || _owner == null) return;
                _completed = true;
                _owner.RollbackTransaction();
            }
        }
    }
}
