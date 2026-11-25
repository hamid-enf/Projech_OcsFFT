// ENF Chart Lab — small, deliberately bounded, immutable display inputs.
// This is NOT an acquisition buffer or a measurement API.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public enum NativeTraceMode { Analog, DigitalStep }

    /// <summary>An independent snapshot for the experimental chart only.
    /// Non-finite Y values and explicit breaks interrupt the line; X values
    /// must be finite, strictly increasing sample coordinates (seconds or Hz in Lab). No samples are
    /// discarded or written back to the caller.</summary>
    public sealed class NativeTrace
    {
        // Intentional lab guard, not a production chart capacity claim.
        public const int MaxSamples = 8192;
        public const double CoordinateLimit = 1000000000.0;
        public const double MinimumSpan = 0.000000001;

        private readonly double[] _x;
        private readonly double[] _y;
        private readonly bool[] _breakBefore;

        public NativeTrace(double[] x, double[] y, bool[] breakBefore, NativeTraceMode mode)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (x.Length != y.Length || x.Length < 2 || x.Length > MaxSamples)
                throw new ArgumentException("Trace requires 2..8192 paired samples.");
            if (breakBefore != null && breakBefore.Length != x.Length)
                throw new ArgumentException("Break markers must match the sample count.");
            if (mode != NativeTraceMode.Analog && mode != NativeTraceMode.DigitalStep)
                throw new ArgumentOutOfRangeException("mode");

            // Clone before validation: subsequent caller mutation cannot affect a
            // displayed snapshot. Callers must not mutate while making the copy.
            _x = (double[])x.Clone();
            _y = (double[])y.Clone();
            _breakBefore = breakBefore == null ? new bool[x.Length] : (bool[])breakBefore.Clone();
            Mode = mode;
            for (int i = 0; i < _x.Length; i++)
            {
                if (!IsBounded(_x[i]) || (i > 0 && _x[i] <= _x[i - 1]))
                    throw new ArgumentException("X coordinates must be finite, bounded and strictly increasing.");
                if (IsFinite(_y[i]))
                {
                    if (!IsBounded(_y[i]))
                        throw new ArgumentException("Finite Y coordinates exceed the lab limit.");
                    if (mode == NativeTraceMode.DigitalStep && _y[i] != 0.0 && _y[i] != 1.0)
                        throw new ArgumentException("Digital values must be 0, 1 or a non-finite gap.");
                }
            }
            if (_x[_x.Length - 1] - _x[0] < MinimumSpan)
                throw new ArgumentException("Trace X span is too small for the lab.");
        }

        public NativeTraceMode Mode { get; private set; }
        public int Count { get { return _x.Length; } }
        public double XAt(int index) { return _x[index]; }
        public double YAt(int index) { return _y[index]; }
        public bool BreakBefore(int index) { return _breakBefore[index]; }

        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static bool IsBounded(double value)
        {
            return IsFinite(value) && value >= -CoordinateLimit && value <= CoordinateLimit;
        }
    }
}
