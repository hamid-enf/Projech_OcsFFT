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
