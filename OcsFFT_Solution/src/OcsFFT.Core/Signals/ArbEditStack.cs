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
//   * Undo/Redo take and clone the CURRENT table before restoring history;
//   * the editor's full overload also carries sample rate and source note;
//   * they return false at their ends; a null current table is refused only
//     when a history operation can actually proceed;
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
        public double SampleRateHz = double.NaN;
        public string SourceNote;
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
            Push(table, label, double.NaN, null);
        }

        /// <summary>Record the stored clock and provenance along with the
        /// table. These are metadata snapshots, not output-transform state.</summary>
        public void Push(double[] table, string label, double sampleRateHz, string sourceNote)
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
                Label = label ?? "",
                SampleRateHz = sampleRateHz,
                SourceNote = sourceNote
            };
            Array.Clear(_future, 0, _futureCount);
            _futureCount = 0;
        }

        /// <summary>Restore the previous table and save an isolated copy of
        /// the CURRENT table for redo. The label identifies the undone edit.</summary>
        public bool Undo(double[] currentTable, out double[] table, out string label)
        {
            double rate; string note;
            return Undo(currentTable, double.NaN, null, out table, out label, out rate, out note);
        }

        public bool Undo(double[] currentTable, double currentRate, string currentNote,
            out double[] table, out string label, out double rate, out string note)
        {
            table = null; label = null; rate = double.NaN; note = null;
            if (_pastCount == 0) return false;
            if (currentTable == null) throw new ArgumentNullException("currentTable");
            ArbEditEntry entry = _past[_pastCount - 1];
            double[] previous = (double[])entry.Table.Clone();
            double[] current = (double[])currentTable.Clone();
            _past[--_pastCount] = null;
            _future[_futureCount++] = new ArbEditEntry { Table = current, Label = entry.Label,
                SampleRateHz = currentRate, SourceNote = currentNote };
            table = previous; label = entry.Label; rate = entry.SampleRateHz; note = entry.SourceNote;
            return true;
        }

        /// <summary>Restore the table saved by Undo, while saving an isolated
        /// copy of the CURRENT table so the operation can be undone again.</summary>
        public bool Redo(double[] currentTable, out double[] table, out string label)
        {
            double rate; string note;
            return Redo(currentTable, double.NaN, null, out table, out label, out rate, out note);
        }

        public bool Redo(double[] currentTable, double currentRate, string currentNote,
            out double[] table, out string label, out double rate, out string note)
        {
            table = null; label = null; rate = double.NaN; note = null;
            if (_futureCount == 0) return false;
            if (currentTable == null) throw new ArgumentNullException("currentTable");
            ArbEditEntry entry = _future[_futureCount - 1];
            double[] next = (double[])entry.Table.Clone();
            double[] current = (double[])currentTable.Clone();
            _future[--_futureCount] = null;
            _past[_pastCount++] = new ArbEditEntry { Table = current, Label = entry.Label,
                SampleRateHz = currentRate, SourceNote = currentNote };
            table = next; label = entry.Label; rate = entry.SampleRateHz; note = entry.SourceNote;
            return true;
        }

        /// <summary>A new channel load: history starts clean.</summary>
        public void Clear()
        {
            Array.Clear(_past, 0, _pastCount);
            Array.Clear(_future, 0, _futureCount);
            _pastCount = 0;
            _futureCount = 0;
        }
    }
}
