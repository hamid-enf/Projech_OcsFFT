// ENF Chart Lab — immutable frequency-response display snapshot.
// No measurement, acquisition or filter-design authority is implied.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Classification of the supplied dB value, not a replacement
    /// value. Negative infinity represents zero magnitude only when the
    /// producer's dB contract actually assigns it that meaning.</summary>
    public enum NativeResponseValueKind { Finite, NegativeInfinity, PositiveInfinity, Unknown }

    public sealed class NativeFilterResponse
    {
        private readonly NativeTrace _trace;
        public NativeTrace Trace { get { return _trace; } }
        public int Count { get { return _trace.Count; } }
        public int NegativeInfinityCount { get; private set; }
        public int PositiveInfinityCount { get; private set; }
        public int UnknownCount { get; private set; }
        public int FiniteCount { get { return Count - NegativeInfinityCount - PositiveInfinityCount - UnknownCount; } }

        public NativeFilterResponse(double[] frequencyHz, double[] magnitudeDb)
        {
            // NativeTrace clones before validating and preserves every raw dB
            // value. It breaks lines at all non-finite samples; glyphs convey
            // the sign of infinity separately, without inventing a floor.
            _trace = new NativeTrace(frequencyHz, magnitudeDb, null, NativeTraceMode.Analog);
            if (_trace.XAt(0) < 0) throw new ArgumentException("Response frequencies must be nonnegative.", "frequencyHz");
            for (int i = 0; i < _trace.Count; i++)
            {
                switch (KindAt(i))
                {
                    case NativeResponseValueKind.NegativeInfinity: NegativeInfinityCount++; break;
                    case NativeResponseValueKind.PositiveInfinity: PositiveInfinityCount++; break;
                    case NativeResponseValueKind.Unknown: UnknownCount++; break;
                }
            }
        }

        /// <summary>Fit around finite supplied values only, with a 5% or 1 dB
        /// margin, bounded by the native coordinate limit. No finite values
        /// means no inferred range; no missing or infinite value is replaced.</summary>
        public bool TryGetPaddedFiniteDbRange(out double minDb, out double maxDb)
        {
            minDb = double.PositiveInfinity; maxDb = double.NegativeInfinity;
            for (int i = 0; i < _trace.Count; i++)
            {
                double value = _trace.YAt(i);
                if (!NativeTrace.IsFinite(value)) continue;
                minDb = Math.Min(minDb, value); maxDb = Math.Max(maxDb, value);
            }
            if (FiniteCount == 0) { minDb = maxDb = double.NaN; return false; }
            double margin = Math.Max(1.0, (maxDb - minDb) * .05);
            minDb = Math.Max(-NativeTrace.CoordinateLimit, minDb - margin);
            maxDb = Math.Min(NativeTrace.CoordinateLimit, maxDb + margin);
            return true;
        }

        /// <summary>Find the nearest ORIGINAL sample frequency within the
        /// supplied domain; ties choose the lower index. This does not skip
        /// NaN/infinity or interpolate, clamp, calculate or measure a value.</summary>
        public bool TryNearestSample(double frequencyHz, out int index)
        {
            index = -1;
            if (!NativeTrace.IsFinite(frequencyHz) || frequencyHz < _trace.XAt(0)
                || frequencyHz > _trace.XAt(Count - 1)) return false;
            int lo = 0, hi = Count - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (_trace.XAt(mid) < frequencyHz) lo = mid + 1;
                else hi = mid;
            }
            if (lo > 0 && frequencyHz - _trace.XAt(lo - 1) <= _trace.XAt(lo) - frequencyHz) lo--;
            index = lo; return true;
        }

        public NativeResponseValueKind KindAt(int index)
        {
            double value = _trace.YAt(index);
            if (double.IsNaN(value)) return NativeResponseValueKind.Unknown;
            if (double.IsNegativeInfinity(value)) return NativeResponseValueKind.NegativeInfinity;
            if (double.IsPositiveInfinity(value)) return NativeResponseValueKind.PositiveInfinity;
            return NativeResponseValueKind.Finite;
        }
    }
}
