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
}
