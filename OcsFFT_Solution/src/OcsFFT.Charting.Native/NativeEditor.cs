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
