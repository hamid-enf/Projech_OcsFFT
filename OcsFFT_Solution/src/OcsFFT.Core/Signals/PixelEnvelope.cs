// =====================================================================
//   ENF OCS-FFT -- the scope's per-pixel extrema rule, in Core so it can
//   be TESTED. Lifted verbatim from NativeScopeChart (R742) for one
//   reason: the display's reduction policy is a claim made to the owner,
//   and a claim that lives only inside a WPF control cannot be checked by
//   the self-test that ships with the build.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R742: the exact-min/max-per-column rule behind the scope's
    /// dense-trace rendering.
    ///
    /// Why this and not a mean or a stride: the COLUMN is the widest thing
    /// the screen can show, so a min/max pair per column discards nothing a
    /// pixel could have carried. A stride aliases a periodic tone; a mean
    /// buries a one-sample glitch. Neither is acceptable on an instrument
    /// whose whole purpose is finding the glitch.
    ///
    /// Holes are LAW, not noise (the R251c rule): a column that contains a
    /// NaN or an infinity is reported as a GAP, and the renderer breaks the
    /// pen there rather than bridging it. Silent interpolation across a
    /// missing code is the one thing this project has refused since R251c.
    /// </summary>
    public static class PixelEnvelope
    {
        /// <summary>Exact extrema of y[first..last], inclusive.
        /// Returns false when the range is empty, out of bounds, or holds
        /// no finite sample at all -- the caller then paints nothing.
        /// <paramref name="gap"/> is true when a non-finite sample was
        /// skipped: the column is still reported (its finite members are
        /// real) but the pen must be lifted before it.</summary>
        public static bool TryExtrema(double[] y, int first, int last,
            out double min, out double max, out bool gap)
        {
            min = double.PositiveInfinity;
            max = double.NegativeInfinity;
            gap = false;
            if (y == null || first < 0 || last >= y.Length || first > last) return false;
            for (int i = first; i <= last; i++)
            {
                double v = y[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    gap = true;
                    continue;
                }
                if (v < min) min = v;
                if (v > max) max = v;
            }
            return min <= max;
        }

        /// <summary>How many columns the chart will paint for <paramref name="visible"/>
        /// visible samples across <paramref name="plotWidthPixels"/> pixels, and
        /// the bucket width each column covers. Never zero: a chart always has
        /// at least one column to draw.</summary>
        public static int ColumnCount(int visible, double plotWidthPixels)
        {
            if (visible <= 0) return 0;
            double width = plotWidthPixels;
            if (double.IsNaN(width) || double.IsInfinity(width) || width < 1.0) width = 1.0;
            int cols = (int)Math.Ceiling(width);
            if (cols < 32) cols = 32;
            if (cols > visible) return visible;
            return cols;
        }

        /// <summary>Split <paramref name="visible"/> samples into
        /// <paramref name="columns"/> non-overlapping buckets covering every
        /// sample exactly once. The last bucket takes the remainder, so
        /// integer truncation can never orphan a tail sample.
        ///
        /// REQUIRES columns &lt;= visible. With more columns than samples
        /// there is no way to cover each sample once and give every column a
        /// sample, so the call degrades to one sample per column and the
        /// extra columns come back empty (begin &gt; end). Callers that paint
        /// columns must therefore ask for at most <c>visible</c> of them --
        /// ColumnCount already enforces that, and it is why the chart uses it.
        /// </summary>
        public static void BucketSpan(int first, int last, int columns, int bucket,
            out int begin, out int end)
        {
            begin = end = first;
            if (columns <= 0 || bucket < 0 || bucket >= columns) return;
            int visible = last - first + 1;
            if (visible <= 0) return;

            // R742h: more columns than samples used to emit OVERLAPPING
            // buckets -- at visible=2, columns=100 every sample landed in 50
            // columns and was painted 50 times. No caller does that today
            // (the chart is guaranteed visible > 2*columns by its entry
            // condition), but a public method whose contract fails silently
            // in a realistic input is a trap for the next reader, not a
            // convenience. Degrade honestly instead: one sample per column,
            // remaining columns empty.
            if (columns > visible)
            {
                if (bucket >= visible) { begin = first; end = first - 1; return; }
                begin = first + bucket;
                end = begin;
                return;
            }

            long lo = (long)bucket * visible / columns;
            long hi = (long)(bucket + 1) * visible / columns - 1;
            if (bucket == columns - 1) hi = visible - 1L;   // the tail belongs to the last column
            begin = first + (int)lo;
            end = first + (int)hi;
            if (end < begin) end = begin;
        }
    }
}
