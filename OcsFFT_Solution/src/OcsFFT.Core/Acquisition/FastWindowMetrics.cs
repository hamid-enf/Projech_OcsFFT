// =====================================================================
// ENF OcsFFT — Core / Acquisition / FastWindowMetrics.cs
// Fast block-metrics over the SIMD envelope pyramid (M4, D2).
// Replaces the per-sample measurement machines in the live drain:
// window statistics come from the O(blocks) pyramid aggregates
// (exact int64 sums widened to double), zero-crossing count is an
// optional branch-light scalar sweep of the visible window only.
// Raw codes are the native domain (Int8/Int16); volts are applied by
// the caller through the channel map, exactly like the store.
// =====================================================================
using System;
using System.Runtime.CompilerServices;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Window statistics from pyramid aggregates. Feed the L0/L1
    /// buckets that cover the window (or a QueryAlignedL0Span result),
    /// or merge a captured aggregate directly; read MinRaw, MaxRaw,
    /// MeanRaw and RmsRaw. O(#blocks merged), never per-sample.
    /// </summary>
    public sealed class FastWindowMetrics
    {
        private PyramidAggregate _agg = PyramidAggregate.Empty(false);
        private long _zeroCrossings;

        public void Reset()
        {
            _agg = PyramidAggregate.Empty(false);
            _zeroCrossings = 0;
        }

        public void Add(PyramidAggregate block)
        {
            _agg.Merge(block);
        }

        public void AddZeroCrossings(long count)
        {
            if (count > 0) _zeroCrossings += count;
        }

        public bool HasValid { get { return _agg.ValidCount > 0; } }
        public bool HasGap { get { return _agg.HasGap; } }
        public long ValidCount { get { return _agg.ValidCount; } }
        public long ZeroCrossings { get { return _zeroCrossings; } }

        public double MinRaw { get { return HasValid ? _agg.MinRaw : 0.0; } }
        public double MaxRaw { get { return HasValid ? _agg.MaxRaw : 0.0; } }
        public double VppRaw { get { return HasValid ? (_agg.MaxRaw - _agg.MinRaw) : 0.0; } }
        public double MeanRaw { get { return HasValid ? (_agg.SumRaw / _agg.ValidCount) : 0.0; } }
        public double RmsRaw
        {
            get
            {
                if (!HasValid) return 0.0;
                double m = _agg.SumSqRaw / _agg.ValidCount;
                return m > 0.0 ? Math.Sqrt(m) : 0.0;
            }
        }

        /// <summary>Population variance of the raw codes; never negative.</summary>
        public double VarianceRaw
        {
            get
            {
                if (!HasValid) return 0.0;
                double mean = _agg.SumRaw / _agg.ValidCount;
                double v = (_agg.SumSqRaw / _agg.ValidCount) - (mean * mean);
                return v > 0.0 ? v : 0.0;
            }
        }

        // -----------------------------------------------------------------
        // zero-crossing sweep of the VISIBLE window only (not the drain).
        // Sign(0) is treated as "non-negative" on both sides, matching the
        // sign bit used by the ADC codes; a crossing is a change of the
        // sign bit between adjacent samples.
        // -----------------------------------------------------------------
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static long CountZeroCrossingsInt8(ReadOnlySpan<sbyte> window)
        {
            if (window.Length < 2) return 0;
            long crossings = 0;
            bool prevNeg = window[0] < 0;
            for (int i = 1; i < window.Length; i++)
            {
                bool curNeg = window[i] < 0;
                if (curNeg != prevNeg) crossings++;
                prevNeg = curNeg;
            }
            return crossings;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static long CountZeroCrossingsInt16(ReadOnlySpan<short> window)
        {
            if (window.Length < 2) return 0;
            long crossings = 0;
            bool prevNeg = window[0] < 0;
            for (int i = 1; i < window.Length; i++)
            {
                bool curNeg = window[i] < 0;
                if (curNeg != prevNeg) crossings++;
                prevNeg = curNeg;
            }
            return crossings;
        }
    }
}
