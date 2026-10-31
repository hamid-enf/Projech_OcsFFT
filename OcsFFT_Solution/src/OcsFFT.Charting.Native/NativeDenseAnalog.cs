// ENF Chart Lab — bounded immutable dense ANALOG display snapshot.
// It is synthetic-lab infrastructure, not an acquisition or measurement API.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeDenseAnalog
    {
        // Separate from the 8192-sample line/digital limit. This is a lab
        // memory guard, not a capacity or throughput claim for real captures.
        public const int MaxSamples = 262144;
        private readonly double[] _x;
        private readonly double[] _y;
        private readonly bool[] _breakBefore;

        public NativeDenseAnalog(double[] x, double[] y, bool[] breakBefore)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (x.Length != y.Length || x.Length < 2 || x.Length > MaxSamples)
                throw new ArgumentException("Dense analog requires 2..262144 paired samples.");
            if (breakBefore != null && breakBefore.Length != x.Length)
                throw new ArgumentException("Break markers must match the sample count.");

            // As with NativeTrace, callers must not mutate during the copy.
            _x = (double[])x.Clone();
            _y = (double[])y.Clone();
            _breakBefore = breakBefore == null ? new bool[x.Length] : (bool[])breakBefore.Clone();
            for (int i = 0; i < _x.Length; i++)
            {
                if (!NativeTrace.IsBounded(_x[i]) || (i > 0 && _x[i] <= _x[i - 1]))
                    throw new ArgumentException("X coordinates must be finite, bounded and strictly increasing.");
                if (NativeTrace.IsFinite(_y[i]) && !NativeTrace.IsBounded(_y[i]))
                    throw new ArgumentException("Finite Y coordinates exceed the lab limit.");
            }
            if (_x[_x.Length - 1] - _x[0] < NativeTrace.MinimumSpan)
                throw new ArgumentException("Dense analog X span is too small for the lab.");
        }

        public int Count { get { return _x.Length; } }
        public double XAt(int index) { return _x[index]; }
        public double YAt(int index) { return _y[index]; }
        public bool BreakBefore(int index) { return _breakBefore[index]; }
    }
}
