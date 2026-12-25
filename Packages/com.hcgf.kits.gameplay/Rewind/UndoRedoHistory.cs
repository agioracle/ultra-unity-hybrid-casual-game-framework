using System;

namespace HCGF.Kit.Rewind
{
    /// <summary>
    /// Reversible incremental gameplay or editor command for reference-type or large-board states
    /// where storing full unmanaged state snapshots is impractical.
    /// </summary>
    public interface IUndoableCommand
    {
        void Execute();
        void Undo();
    }

    /// <summary>
    /// Bounded, ring-backed incremental Undo/Redo history with branch-on-execute semantics.
    /// Complements RewindBuffer&lt;TState&gt; for reference-type / large-board puzzle &amp; merge games.
    /// </summary>
    public sealed class UndoRedoHistory
    {
        private readonly IUndoableCommand[] _undoRing;
        private readonly IUndoableCommand[] _redoStack;
        private int _undoHead;
        private int _undoCount;
        private int _redoCount;
        private int _branch;

        public int Capacity => _undoRing.Length;
        public int UndoCount => _undoCount;
        public int RedoCount => _redoCount;
        public bool CanUndo => _undoCount > 0;
        public bool CanRedo => _redoCount > 0;
        public int Branch => _branch;

        public event Action Changed;

        public UndoRedoHistory(int capacity = 64)
        {
            if (capacity < 1)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be >= 1.");
            _undoRing = new IUndoableCommand[capacity];
            _redoStack = new IUndoableCommand[capacity];
        }

        public void Execute(IUndoableCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));

            command.Execute();

            if (_redoCount > 0)
            {
                ClearRedoInternal();
                _branch++;
            }

            PushUndo(command);
            Changed?.Invoke();
        }

        public bool Undo()
        {
            if (_undoCount == 0) return false;

            var topIdx = (_undoHead + _undoCount - 1) % _undoRing.Length;
            var cmd = _undoRing[topIdx];
            cmd.Undo();

            _undoRing[topIdx] = null;
            _undoCount--;
            _redoStack[_redoCount++] = cmd;
            Changed?.Invoke();
            return true;
        }

        public bool Redo()
        {
            if (_redoCount == 0) return false;

            var cmd = _redoStack[_redoCount - 1];
            cmd.Execute();

            _redoStack[--_redoCount] = null;
            PushUndo(cmd);
            Changed?.Invoke();
            return true;
        }

        public void Clear()
        {
            var hadAny = _undoCount > 0 || _redoCount > 0;
            Array.Clear(_undoRing, 0, _undoRing.Length);
            _undoHead = 0;
            _undoCount = 0;
            ClearRedoInternal();
            if (hadAny)
            {
                _branch++;
                Changed?.Invoke();
            }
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
    }
}
