// Synthetic Chart Lab authoring model. It is not an acquisition buffer or
// the product waveform editor; samples and discontinuities are immutable.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeEditorSnapshot
    {
        public const double MinValue = -1.0;
        public const double MaxValue = 1.0;
        private readonly NativeTrace _trace;

        public NativeEditorSnapshot(NativeTrace trace)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (trace.Mode != NativeTraceMode.Analog) throw new ArgumentException("Editor requires an analog table.", "trace");
            for (int i = 0; i < trace.Count; i++)
            {
                double y = trace.YAt(i);
                if (NativeTrace.IsFinite(y) && (y < MinValue || y > MaxValue))
                    throw new ArgumentException("Editor values must be in [-1, 1].", "trace");
            }
            _trace = trace; // NativeTrace owns private copies and is immutable.
        }

        public NativeTrace Trace { get { return _trace; } }

        /// <summary>Produce a new authoring snapshot for one explicit pointer
        /// segment. Only existing finite samples are changed; any gap or seam
        /// between the endpoints refuses the entire segment. Values are linearly
        /// interpolated in sample time. This is editing, not acquired data.</summary>
        public bool TryPaintSegment(int start, double startValue, int end, double endValue, out NativeEditorSnapshot next)
        {
            next = this;
            if (start < 0 || end < 0 || start >= _trace.Count || end >= _trace.Count
                || !ValidValue(startValue) || !ValidValue(endValue)) return false;
            int first = Math.Min(start, end), last = Math.Max(start, end);
            for (int i = first; i <= last; i++)
                if (!NativeTrace.IsFinite(_trace.YAt(i)) || (i > first && _trace.BreakBefore(i))) return false;
            var x = new double[_trace.Count]; var y = new double[_trace.Count]; var breaks = new bool[_trace.Count];
            for (int i = 0; i < _trace.Count; i++)
            { x[i] = _trace.XAt(i); y[i] = _trace.YAt(i); breaks[i] = _trace.BreakBefore(i); }
            bool changed = false;
            for (int i = first; i <= last; i++)
            {
                double value;
                if (start == end) value = endValue;
                else
                {
                    double t = (x[i] - x[start]) / (x[end] - x[start]);
                    if (!NativeTrace.IsFinite(t) || t < 0.0 || t > 1.0) return false;
                    value = startValue * (1.0 - t) + endValue * t;
                    // Limit harmless round-off only; the input endpoints were
                    // checked before doing any work and are never clipped.
                    value = Math.Max(Math.Min(startValue, endValue), Math.Min(Math.Max(startValue, endValue), value));
                }
                if (BitConverter.DoubleToInt64Bits(y[i]) != BitConverter.DoubleToInt64Bits(value)) changed = true;
                y[i] = value;
            }
            if (changed) next = new NativeEditorSnapshot(new NativeTrace(x, y, breaks, NativeTraceMode.Analog));
            return true;
        }

        private static bool ValidValue(double value)
        { return NativeTrace.IsFinite(value) && value >= MinValue && value <= MaxValue; }

        /// <summary>Find the nearest table time, not a line intersection. A
        /// gap at the nearest index is not skipped; ties choose the lower index.
        /// The search never extends outside the table or a caller's radius.</summary>
        public bool TryNearest(double time, double radius, out int index)
        {
            index = -1;
            if (!NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(radius) || radius < 0
                || time < _trace.XAt(0) || time > _trace.XAt(_trace.Count - 1)) return false;
            int lo = 0, hi = _trace.Count - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (_trace.XAt(mid) < time) lo = mid + 1;
                else hi = mid;
            }
            int nearest = lo;
            if (nearest > 0 && time - _trace.XAt(nearest - 1) <= _trace.XAt(nearest) - time) nearest--;
            if (Math.Abs(_trace.XAt(nearest) - time) > radius || !NativeTrace.IsFinite(_trace.YAt(nearest))) return false;
            index = nearest;
            return true;
        }
    }

    /// <summary>Display-only channel arithmetic for the synthetic editor.
    /// The raw table and its history are never changed by these settings.</summary>
    public sealed class NativeEditorTransform
    {
        public const double MinScale = 0.125;
        public const double MaxScale = 2.0;
        public const double MaxOffset = 2.0;
        public double Scale { get; private set; }
        public double Offset { get; private set; }
        public bool Inverted { get; private set; }
        public static NativeEditorTransform Identity { get { return new NativeEditorTransform(1.0, 0.0, false); } }

        public NativeEditorTransform(double scale, double offset, bool inverted)
        {
            if (!NativeTrace.IsFinite(scale) || scale < MinScale || scale > MaxScale)
                throw new ArgumentOutOfRangeException("scale", "A finite nonzero scale in [0.125, 2] is required.");
            if (!NativeTrace.IsFinite(offset) || offset < -MaxOffset || offset > MaxOffset)
                throw new ArgumentOutOfRangeException("offset", "A finite offset in [-2, 2] is required.");
            Scale = scale; Offset = offset; Inverted = inverted;
        }

        public double ToDisplay(double raw)
        {
            if (!NativeTrace.IsFinite(raw) || raw < NativeEditorSnapshot.MinValue || raw > NativeEditorSnapshot.MaxValue)
                throw new ArgumentOutOfRangeException("raw");
            return (Inverted ? -Scale : Scale) * raw + Offset;
        }

        /// <summary>The pen must invert the same display map. Outside the exact
        /// transformed authoring envelope is refused, not silently clipped.</summary>
        public bool TryToStored(double shown, out double raw)
        {
            raw = double.NaN;
            if (!NativeTrace.IsFinite(shown)) return false;
            double a = ToDisplay(NativeEditorSnapshot.MinValue), b = ToDisplay(NativeEditorSnapshot.MaxValue);
            if (shown < Math.Min(a, b) || shown > Math.Max(a, b)) return false;
            double value = (shown - Offset) / (Inverted ? -Scale : Scale);
            if (!NativeTrace.IsFinite(value)) return false;
            // Within the exact displayed envelope only, contain inverse round-off.
            raw = Math.Max(NativeEditorSnapshot.MinValue, Math.Min(NativeEditorSnapshot.MaxValue, value));
            return true;
        }

        public NativeTrace DisplayTrace(NativeEditorSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            NativeTrace trace = snapshot.Trace;
            var x = new double[trace.Count]; var y = new double[trace.Count]; var breaks = new bool[trace.Count];
            for (int i = 0; i < trace.Count; i++)
            {
                x[i] = trace.XAt(i); breaks[i] = trace.BreakBefore(i);
                double raw = trace.YAt(i);
                y[i] = NativeTrace.IsFinite(raw) ? ToDisplay(raw) : raw;
            }
            return new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
        }

        public bool SameAs(NativeEditorTransform other)
        { return other != null && Scale == other.Scale && Offset == other.Offset && Inverted == other.Inverted; }
    }

    /// <summary>Immutable bounded history of synthetic authoring snapshots.
    /// Each committed stroke is one entry; undo/redo never touch acquisition.</summary>
    public sealed class NativeEditorHistory
    {
        public const int MaxUndoSteps = 16;
        private readonly NativeEditorSnapshot _baseline;
        private readonly NativeEditorSnapshot[] _states;
        private readonly int _position;
        private readonly int _baselineChangedSamples;

        public NativeEditorHistory(NativeEditorSnapshot initial)
        {
            if (initial == null) throw new ArgumentNullException("initial");
            _baseline = initial; _states = new[] { initial }; _position = 0;
        }

        private NativeEditorHistory(NativeEditorSnapshot baseline, NativeEditorSnapshot[] states, int position)
        {
            _baseline = baseline; _states = states; _position = position;
            _baselineChangedSamples = CountBaselineChanges(baseline.Trace, states[position].Trace);
        }

        /// <summary>Number of finite raw samples whose bits differ from the
        /// original table. Gaps are excluded and signed zero is distinct.
        /// This counts the committed state, never a pending drawing preview.</summary>
        public int BaselineChangedSamples { get { return _baselineChangedSamples; } }

        private static int CountBaselineChanges(NativeTrace baseline, NativeTrace current)
        {
            int count = 0;
            for (int i = 0; i < baseline.Count; i++)
                if (NativeTrace.IsFinite(baseline.YAt(i))
                    && BitConverter.DoubleToInt64Bits(baseline.YAt(i)) != BitConverter.DoubleToInt64Bits(current.YAt(i))) count++;
            return count;
        }

        public NativeEditorSnapshot Baseline { get { return _baseline; } }
        public NativeEditorSnapshot Current { get { return _states[_position]; } }
        public int UndoDepth { get { return _position; } }
        public int RedoDepth { get { return _states.Length - _position - 1; } }
        public bool CanUndo { get { return UndoDepth > 0; } }
        public bool CanRedo { get { return RedoDepth > 0; } }

        public NativeEditorHistory Undo()
        { return CanUndo ? new NativeEditorHistory(_baseline, _states, _position - 1) : this; }
        public NativeEditorHistory Redo()
        { return CanRedo ? new NativeEditorHistory(_baseline, _states, _position + 1) : this; }

        /// <summary>Commit a compatible table. No-op preserves redo; a real edit
        /// after undo discards the future. The oldest undo is evicted at 16.</summary>
        public NativeEditorHistory Commit(NativeEditorSnapshot next)
        {
            if (next == null) throw new ArgumentNullException("next");
            bool changed = CheckCompatibilityAndChanges(Current.Trace, next.Trace);
            if (!changed) return this;
            int kept = _position + 1;
            bool evict = kept == MaxUndoSteps + 1;
            var states = new NativeEditorSnapshot[kept + 1 - (evict ? 1 : 0)];
            Array.Copy(_states, evict ? 1 : 0, states, 0, kept - (evict ? 1 : 0));
            states[states.Length - 1] = next;
            return new NativeEditorHistory(_baseline, states, states.Length - 1);
        }

        private static bool CheckCompatibilityAndChanges(NativeTrace a, NativeTrace b)
        {
            if (a.Count != b.Count) throw new ArgumentException("Editor table length cannot change.", "b");
            bool changed = false;
            for (int i = 0; i < a.Count; i++)
            {
                double before = a.YAt(i), after = b.YAt(i);
                bool finiteBefore = NativeTrace.IsFinite(before), finiteAfter = NativeTrace.IsFinite(after);
                long beforeBits = BitConverter.DoubleToInt64Bits(before), afterBits = BitConverter.DoubleToInt64Bits(after);
                if (BitConverter.DoubleToInt64Bits(a.XAt(i)) != BitConverter.DoubleToInt64Bits(b.XAt(i))
                    || a.BreakBefore(i) != b.BreakBefore(i) || finiteBefore != finiteAfter
                    || (!finiteBefore && beforeBits != afterBits))
                    throw new ArgumentException("Editor time grid, gaps and seam markers cannot change.", "b");
                if (beforeBits != afterBits) changed = true;
            }
            return changed;
        }
    }
}
