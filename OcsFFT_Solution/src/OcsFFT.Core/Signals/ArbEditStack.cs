// =====================================================================
// ENF OcsFFT — Core / Signals / ArbEditStack.cs
// ---------------------------------------------------------------------------
// R224 (the editor completion): the per-channel UNDO/REDO stack — every
// destructive table edit (an op, a math result, a draw stroke, a stereo
// import overwriting a channel) pushes a snapshot first, so the editor
// behaves like a real editor: nothing is ever one slip away from lost.
//
// The semantics (mirror-pinned, mirror_r224.py):
//   * Push stores a CLONE (snapshot isolation — later mutation of the
//     caller's array never rewrites history);
//   * a Push clears the redo future (the classic law);
//   * the stack is capped (default 64) — the OLDEST entry falls off;
//   * Undo/Redo return false at their ends, never throw;
//   * the label rides along (the UI says WHAT comes back).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One undo entry: a table snapshot + its label.</summary>
    public sealed class ArbEditEntry
    {
        public double[] Table;
        public string Label;
    }

    /// <summary>The per-channel undo/redo history of the arb editor.</summary>
    public sealed class ArbEditStack
    {
        private readonly ArbEditEntry[] _past;
        private readonly ArbEditEntry[] _future;
        private int _pastCount;
        private int _futureCount;

        /// <summary>The history depth (per channel).</summary>
        public int Capacity { get; private set; }

        public ArbEditStack(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException("capacity",
                "The undo depth must be at least 1.");
            Capacity = capacity;
            _past = new ArbEditEntry[capacity];
            _future = new ArbEditEntry[capacity];
        }

        public bool CanUndo { get { return _pastCount > 0; } }
        public bool CanRedo { get { return _futureCount > 0; } }

        /// <summary>Record a destructive edit (the table BEFORE the edit).
        /// Clears the redo future; evicts the oldest entry at capacity.</summary>
        public void Push(double[] table, string label)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (_pastCount == Capacity)
            {
                // evict the oldest (index 0) — shift down
                for (int i = 1; i < _pastCount; i++) _past[i - 1] = _past[i];
                _pastCount--;
            }
            _past[_pastCount++] = new ArbEditEntry
            {
                Table = (double[])table.Clone(),
                Label = label ?? ""
            };
            _futureCount = 0;
        }

        /// <summary>Step back: returns the entry to restore (the table
        /// BEFORE the last edit), or false at the bottom of history.</summary>
        public bool Undo(out double[] table, out string label)
        {
            table = null;
            label = null;
            if (_pastCount == 0) return false;
            ArbEditEntry entry = _past[--_pastCount];
            if (_futureCount < Capacity) _future[_futureCount++] = entry;
            table = (double[])entry.Table.Clone();
            label = entry.Label;
            return true;
        }

        /// <summary>Step forward again: returns the entry re-done, or
        /// false when the future is empty.</summary>
        public bool Redo(out double[] table, out string label)
        {
            table = null;
            label = null;
            if (_futureCount == 0) return false;
            ArbEditEntry entry = _future[--_futureCount];
            if (_pastCount < Capacity) _past[_pastCount++] = entry;
            table = (double[])entry.Table.Clone();
            label = entry.Label;
            return true;
        }

        /// <summary>A new channel load: history starts clean.</summary>
        public void Clear()
        {
            _pastCount = 0;
            _futureCount = 0;
        }
    }
}
