// =====================================================================
// ENF OcsFFT — Core / Streams / AppendPointCap.cs
// ---------------------------------------------------------------------------
// GPT-F13 (the report's point-cap item): budget:N was not a final point
// cap. The arm clamped the fold's BUCKET count and the log said
// "pts/line" — but the min/max envelope sends TWO points per bucket, so
// budget:2048 handed SciChart up to 4096 points on the rolling path and
// NOTHING at all on the static, file, trigger, X-Y and heal handoffs
// (they ride ScopeMaxPointsPerRender — up to 2,000,000 points per
// Append). The report's own fix, made law here:
//   * THE TERMS — MaxAppendPoints is the maximum POINTS handed to a
//     series in ONE Append; MaxBuckets is the envelope's bucket ceiling
//     and equals floor(MaxAppendPoints / 2) (a bucket is a min/max PAIR).
//   * THE BOUNDARY — the enforcement lives at the Append boundary itself
//     (SimpleLineChart's ONE wrapper), so every path — rolling, static,
//     file, trigger, X-Y, the mirror heal, the legacy append — passes it.
//   * THE FLOOR — the envelope's honest minimum is 4 points (2 buckets
//     x 2 points); a cap below that is REFUSED at parse (never a vague
//     clamp: a cap the line contract cannot honor is a lie).
//   * THE FOLD — a sorted handoff that exceeds the cap is re-folded
//     min/max (the envelope of an envelope preserves the extremes:
//     min-of-min is the true min, max-of-max the true max — the R71
//     canon, nothing hides between two points); an UNSORTED handoff
//     (X-Y: the x value is a measurement, folding is meaningless) is
//     stride-sampled with its pairs kept in lockstep.
// The arm is a bench instrument (OCSFFT_CHART_SINK=budget:N): when it is
// not armed every method here is identity and the handoffs are exact.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Streams
{
    /// <summary>GPT-F13: the append point-cap policy — the parse, the
    /// envelope re-fold, the X-Y stride-sample and the heal's proportional
    /// allocation. Pure array math, testable in Core; the chart's boundary
    /// wrapper is a thin adapter over these.</summary>
    public static class AppendPointCap
    {
        /// <summary>The arm's default probe cap (a bare OCSFFT_CHART_SINK
        /// = "budget" arms at this many POINTS).</summary>
        public const int DefaultProbeCap = 2048;

        /// <summary>The envelope's honest floor: 2 buckets x 2 points. A
        /// parsed cap below this is refused — the min/max line cannot
        /// honor it, and a silent clamp would lie about its own
        /// cap.</summary>
        public const int EnvelopeFloorPoints = 4;

        /// <summary>THE PARSE (the arm's grammar, the ONE definition the
        /// App and the chart share): "budget" alone arms at the default
        /// probe cap; "budget:N" with N &gt;= EnvelopeFloorPoints arms at
        /// N POINTS; "budget:N" with N below the floor, an unparsable N,
        /// or any other mode returns 0 (the arm is OFF — a typo never
        /// silently becomes a cap, and a cap the envelope cannot honor is
        /// refused, not clamped).</summary>
        public static int Parse(string sinkMode)
        {
            if (string.IsNullOrEmpty(sinkMode)) return 0;
            string mode = sinkMode.Trim().ToLowerInvariant();
            if (mode == "budget") return DefaultProbeCap;
            if (!mode.StartsWith("budget:", StringComparison.Ordinal)) return 0;
            int n;
            if (!int.TryParse(mode.Substring(7).Trim(), out n)) return 0;   // refused: garbage is never a default
            if (n < EnvelopeFloorPoints) return 0;   // refused: below the envelope's own line floor
            return n;
        }

        /// <summary>THE ENVELOPE RE-FOLD (sorted handoffs): regroup the
        /// points into at most floor(maxAppendPoints/2) index buckets and
        /// emit each bucket as its (min, max) PAIR at the bucket's own
        /// left-edge x. The envelope of an envelope is exact for the
        /// display's purpose — min-of-min is the covered span's true min,
        /// max-of-max its true max — so no extremum the source carried can
        /// hide (the R71 canon). An all-NaN bucket stays an honest NaN
        /// pair (a hole is data, not a zero); a mixed bucket shows its
        /// real points' extremes. Output length is 2 x buckets, never
        /// above maxAppendPoints (for any cap &gt;= 2).</summary>
        public static void FoldEnvelope(double[] x, double[] y, int maxAppendPoints,
            out double[] ox, out double[] oy)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (x.Length != y.Length) throw new ArgumentException("The fold needs equal-length arrays.");
            if (maxAppendPoints < 2) maxAppendPoints = 2;   // the pair floor — a single min/max pair survives any armed cap
            int n = x.Length;
            int buckets = maxAppendPoints / 2;
            if (buckets < 1) buckets = 1;
            if (buckets > n) buckets = n;   // one point per bucket cannot group — the identity shape
            int stride = (n + buckets - 1) / buckets;
            int actual = (n + stride - 1) / stride;
            ox = new double[actual * 2];
            oy = new double[actual * 2];
            for (int b = 0; b < actual; b++)
            {
                int start = b * stride;
                int end = start + stride;
                if (end > n) end = n;
                double lo = double.PositiveInfinity;
                double hi = double.NegativeInfinity;
                bool has = false;
                for (int i = start; i < end; i++)
                {
                    double v = y[i];
                    if (double.IsNaN(v)) continue;   // a hole is never an extremum
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                    has = true;
                }
                double bx = x[start];
                ox[b * 2] = bx;
                ox[b * 2 + 1] = bx;
                if (has)
                {
                    oy[b * 2] = lo;
                    oy[b * 2 + 1] = hi;
                }
                else
                {
                    oy[b * 2] = double.NaN;   // the honest hole — an empty bucket stays empty
                    oy[b * 2 + 1] = double.NaN;
                }
            }
        }

        /// <summary>THE X-Y STRIDE-SAMPLE (unsorted handoffs): the x value
        /// is a MEASUREMENT (the Lissajous x oscillates) — a min/max fold
        /// is meaningless on it, so an over-cap parametric handoff keeps
        /// every stride-th PAIR, x and y sampled in lockstep (a pair is
        /// never mixed with its neighbour). Output length never exceeds
        /// maxAppendPoints (any cap &gt;= 1).</summary>
        public static void StrideSample(double[] x, double[] y, int maxAppendPoints,
            out double[] ox, out double[] oy)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (x.Length != y.Length) throw new ArgumentException("The sampler needs equal-length arrays.");
            if (maxAppendPoints < 1) maxAppendPoints = 1;
            int n = x.Length;
            int stride = (n + maxAppendPoints - 1) / maxAppendPoints;
            if (stride < 1) stride = 1;
            int drawn = (n + stride - 1) / stride;
            ox = new double[drawn];
            oy = new double[drawn];
            int w = 0;
            for (int i = 0; i < n; i += stride)
            {
                ox[w] = x[i];
                oy[w] = y[i];
                w++;
            }
        }

        /// <summary>THE HEAL'S PROPORTIONAL ALLOCATION: a mirror rebuild
        /// walks its epochs SEPARATELY but owns ONE budget — the allocator
        /// hands each epoch a share of the remaining points proportional
        /// to its share of the remaining span (floored at 2: a line's
        /// minimum is one honest pair). The walk's bound: every epoch's
        /// handoff stays under the cap, and the total never exceeds the
        /// cap by more than 2 points per epoch (the tiny-epoch floor) —
        /// the heal is rare and the next render pass rewrites the window
        /// through the same cap anyway.</summary>
        public sealed class HealAllocator
        {
            private long _remainingPoints;
            private long _remainingSpan;

            public HealAllocator(int maxAppendPoints, long totalSpan)
            {
                _remainingPoints = maxAppendPoints < 2 ? 2 : maxAppendPoints;
                _remainingSpan = totalSpan < 0 ? 0 : totalSpan;
            }

            /// <summary>The next epoch's own point budget (always at least
            /// one pair).</summary>
            public int Next(long epochSpan)
            {
                if (epochSpan < 0) epochSpan = 0;
                long alloc = 2;
                if (_remainingSpan > 0 && _remainingPoints > 2)
                {
                    alloc = (long)((double)_remainingPoints * epochSpan / _remainingSpan);
                    if (alloc < 2) alloc = 2;
                    if (alloc > _remainingPoints) alloc = _remainingPoints;
                }
                else if (_remainingPoints > 0)
                {
                    alloc = Math.Min(2, _remainingPoints);
                }
                _remainingPoints -= alloc;
                if (_remainingPoints < 0) _remainingPoints = 0;
                _remainingSpan -= epochSpan;
                if (_remainingSpan < 0) _remainingSpan = 0;
                if (alloc > int.MaxValue) alloc = int.MaxValue;
                return (int)alloc;
            }
        }
    }
}
