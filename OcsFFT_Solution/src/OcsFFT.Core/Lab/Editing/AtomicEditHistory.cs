using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    internal sealed class AtomicEditHistory<T> where T : class
    {
        private readonly List<T> _undo;
        private readonly List<T> _redo;
        private readonly int _capacity;
        private bool _busy;
        internal int UndoCount => _undo.Count;
        internal int RedoCount => _redo.Count;
        internal T NextUndo => _undo.Count == 0 ? null : _undo[_undo.Count - 1];
        internal T NextRedo => _redo.Count == 0 ? null : _redo[_redo.Count - 1];
        internal AtomicEditHistory(int capacity)
        {
            if (capacity < 1 || capacity > 256)
                throw new ArgumentException("Edit history capacity must be 1..256.");
            _capacity = capacity;
            _undo = new List<T>(capacity + 1);
            _redo = new List<T>(capacity + 1);
        }
        private void Begin()
        {
            if (_busy)
                throw new InvalidOperationException("Reentrant edit-history mutation is not allowed.");
            _busy = true;
        }
        internal void Commit(T change, Action<T> apply)
        {
            if (change == null || apply == null)
                throw new ArgumentNullException();
            Begin();
            try
            {
                apply(change);
                _redo.Clear();
                _undo.Add(change);
                if (_undo.Count > _capacity)
                    _undo.RemoveAt(0);
            }
            finally { _busy = false; }
        }
        internal T Replay(bool redo, Action<T> operation)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));
            var change = redo ? NextRedo : NextUndo;
            if (change == null)
                throw new InvalidOperationException("No edit-history entry in the requested direction.");
            Begin();
            try
            {
                operation(change);
                var source = redo ? _redo : _undo;
                var destination = redo ? _undo : _redo;
                source.RemoveAt(source.Count - 1);
                destination.Add(change);
                return change;
            }
            finally { _busy = false; }
        }
        internal void Clear()
        {
            Begin();
            try
            {
                _undo.Clear();
                _redo.Clear();
            }
            finally { _busy = false; }
        }
    }
}
