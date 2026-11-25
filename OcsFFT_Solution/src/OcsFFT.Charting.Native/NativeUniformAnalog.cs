// ENF Chart Lab — a dense ANALOG snapshot on a UNIFORM grid.
// R594, toward replacing SciChart with our own engine.
//
// WHY THIS EXISTS. NativeDenseAnalog stores an explicit X array and
// NativeEnvelopeProjection finds the visible span with two binary
// searches. That is the right shape for an arbitrary scatter of points
// and the WRONG shape for an oscilloscope: a scope trace always lives
// on a uniform time grid, so the X array is N redundant doubles and the
// binary search re-derives an index that is closed-form arithmetic.
// At the lab's 262144-sample ceiling the X array alone is exactly
// 2097152 bytes (2 MB) that this record does not allocate, and each
// visible-bounds lookup drops from 18 probes to O(1).
//
// AND IT IS WHERE THE TIME ORIGIN BELONGS. A decimated low-rate trace
// does not start at the trigger: each output sample is a boxcar average
// whose true instant is the group's CENTRE, (D-1)/2 raw samples later
// (R591's GroupCenterOffsetSeconds, re-confirmed by R593 where a 50 Hz
// sine read 0.126446201546 at the trigger instead of 0.0 — an error of
// 0.405405 ms). Carrying that as X0 makes the offset STRUCTURAL: the
// record cannot be drawn at the wrong instant because a caller forgot
// to add it. For the 1 kS/s dial a decimated trace is exactly
// X0 = 0.405405 ms, Dx = 1/925 s.
//
// THE BINDING RULE: this must not be a DIFFERENT picture, only a
// cheaper one. tools/mirrors/mirror_r594_uniform_envelope.py compares
// 120 envelopes bin-for-bin against the explicit-X path and 4800
// closed-form bounds against the binary search, with zero differences.
// The arithmetic below is therefore deliberately IDENTICAL to
// NativeEnvelopeProjection's — same BinOf expression, same skip rule —
// because any "optimisation" of the expression would change pixels.
//
// STATUS (R639): REACHED BY NOTHING. Measured, not assumed: of this
// engine's 33 files, this is the only one the product cannot reach -
// transitively, from any type it names. The census that says so is
// tools/native_dead_surface.py, and it is careful, because the two
// easier ways to count both lie (44 "dead" types one way, 4 the
// other; the truth is this one file).
//
// KEPT ANYWAY, AND DELIBERATELY. Everything written above is the
// STRUCTURAL answer to the bug class C05 - put the group's centre in
// X0 and no caller can forget it. C05 was eventually fixed the other
// way round: R634 in the live drain, R637 in the triggered path, both
// by making callers remember. Seven sites now add that offset by
// hand, which is precisely the failure mode this record was designed
// to make impossible. Deleting the better design because the weaker
// one shipped first is the wrong direction, so it stays.
//
// WHAT WIRING IT WOULD TAKE, for whoever picks this up: a uniform
// twin of NativeDenseView. It needs an envelope plus visible bounds,
// and all three already exist here in closed form - the hard part is
// downstream, where NativeChartSurface's points, cursors and legend
// are typed to NativeDenseAnalog. That is a renderer change, not a
// dead-code round.
//
// THE FENCE: the census fails if any OTHER file joins this one, and
// fails just as loudly if this file becomes reachable while still
// listed as dead - so wiring it up requires deleting this note.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeUniformAnalog
    {
        // The same lab memory guard NativeDenseAnalog uses.
        public const int MaxSamples = 262144;

        private readonly double[] _y;
        private readonly bool[] _breakBefore;

        /// <summary>The instant of sample 0. For a decimated capture this is
        /// the group-centre offset, not zero.</summary>
        public double X0 { get; private set; }

        /// <summary>The grid step in seconds (1 / effective sample rate).</summary>
        public double Dx { get; private set; }

        public NativeUniformAnalog(double x0, double dx, double[] y, bool[] breakBefore)
        {
            if (y == null) throw new ArgumentNullException("y");
            if (y.Length < 2 || y.Length > MaxSamples)
                throw new ArgumentException("Uniform analog requires 2..262144 samples.");
            if (breakBefore != null && breakBefore.Length != y.Length)
                throw new ArgumentException("Break markers must match the sample count.");
            if (!NativeTrace.IsBounded(x0))
                throw new ArgumentException("X0 must be finite and bounded.", "x0");
            // A grid that does not advance is not a grid: X must stay
            // STRICTLY increasing, exactly as NativeDenseAnalog demands.
            if (!NativeTrace.IsBounded(dx) || dx <= 0.0)
                throw new ArgumentException("Dx must be finite, bounded and positive.", "dx");

            _y = (double[])y.Clone();
            _breakBefore = breakBefore == null ? new bool[y.Length] : (bool[])breakBefore.Clone();
            for (int i = 0; i < _y.Length; i++)
            {
                if (NativeTrace.IsFinite(_y[i]) && !NativeTrace.IsBounded(_y[i]))
                    throw new ArgumentException("Finite Y coordinates exceed the lab limit.");
            }
            X0 = x0;
            Dx = dx;
            if (!NativeTrace.IsBounded(XAt(_y.Length - 1)))
                throw new ArgumentException("The uniform grid's last X exceeds the lab limit.");
            if (XAt(_y.Length - 1) - x0 < NativeTrace.MinimumSpan)
                throw new ArgumentException("Uniform analog X span is too small for the lab.");
        }

        public int Count { get { return _y.Length; } }

        /// <summary>X0 + index*Dx. Deliberately NOT a running sum: a running
        /// sum accumulates rounding error across a megapoint record, and the
        /// bounds below assume this exact expression.</summary>
        public double XAt(int index) { return X0 + index * Dx; }

        public double YAt(int index) { return _y[index]; }

        public bool BreakBefore(int index) { return _breakBefore[index]; }
    }

    /// <summary>R594: the envelope over a uniform record. Same picture as
    /// NativeEnvelopeProjection.Build, without the X array or the binary
    /// search.</summary>
    public static class NativeUniformProjection
    {
        /// <summary>First index whose X is >= x, in closed form. The two
        /// correction loops are O(1): (x - X0)/Dx can land a hair either
        /// side of an exact integer, and the only acceptable answer is the
        /// one a binary search would have given.</summary>
        public static int LowerBound(NativeUniformAnalog record, double x)
        {
            if (record == null) throw new ArgumentNullException("record");
            int count = record.Count;
            double raw = (x - record.X0) / record.Dx;
            int i;
            if (raw <= 0.0) i = 0;
            else if (raw >= count) i = count;
            else i = (int)Math.Ceiling(raw);
            while (i > 0 && record.XAt(i - 1) >= x) i--;
            while (i < count && record.XAt(i) < x) i++;
            return i;
        }

        /// <summary>First index whose X is > x, in closed form.</summary>
        public static int UpperBound(NativeUniformAnalog record, double x)
        {
            if (record == null) throw new ArgumentNullException("record");
            int count = record.Count;
            double raw = (x - record.X0) / record.Dx;
            int i;
            if (raw < 0.0) i = 0;
            else if (raw >= count) i = count;
            else i = (int)Math.Floor(raw) + 1;
            if (i < 0) i = 0;
            if (i > count) i = count;
            while (i > 0 && record.XAt(i - 1) > x) i--;
            while (i < count && record.XAt(i) <= x) i++;
            return i;
        }

        /// <summary>Summarize only actual samples in each bucket, with the
        /// same rules NativeEnvelopeProjection applies: every NaN, infinity
        /// or explicit break marks the whole intersecting bucket(s) as
        /// uncertain, empty buckets are not interpolated, and adjacent
        /// finite samples are not connected.</summary>
        public static NativeEnvelope Build(NativeUniformAnalog record, NativeViewport view, int binCount)
        {
            if (record == null) throw new ArgumentNullException("record");
            if (!view.IsValid) throw new ArgumentException("Invalid viewport.", "view");
            if (binCount < 1 || binCount > NativeEnvelopeProjection.MaxBins)
                throw new ArgumentOutOfRangeException("binCount");

            int first = LowerBound(record, view.XMin), after = UpperBound(record, view.XMax);
            var counts = new int[binCount];
            var mins = new double[binCount];
            var maxs = new double[binCount];
            var gapDiff = new int[binCount + 1];
            for (int i = first; i < after; i++)
            {
                double y = record.YAt(i);
                if (!NativeTrace.IsFinite(y)) continue;
                int bin = BinOf(record.XAt(i), view, binCount);
                if (counts[bin] == 0) mins[bin] = maxs[bin] = y;
                else { mins[bin] = Math.Min(mins[bin], y); maxs[bin] = Math.Max(maxs[bin], y); }
                counts[bin]++;
            }
            int lastEdge = Math.Min(record.Count, after + 1);
            for (int i = Math.Max(1, first); i < lastEdge; i++)
            {
                double a = record.XAt(i - 1), b = record.XAt(i);
                if (b < view.XMin || a > view.XMax) continue;
                if (record.BreakBefore(i) || !NativeTrace.IsFinite(record.YAt(i - 1))
                    || !NativeTrace.IsFinite(record.YAt(i)))
                {
                    int start = BinOf(Math.Max(a, view.XMin), view, binCount);
                    int end = BinOf(Math.Min(b, view.XMax), view, binCount);
                    gapDiff[start]++;
                    gapDiff[end + 1]--;
                }
            }
            var bins = new NativeEnvelopeBin[binCount];
            int active = 0, ranges = 0, gaps = 0, masked = 0;
            for (int i = 0; i < binCount; i++)
            {
                active += gapDiff[i];
                bool gap = active > 0;
                bins[i] = new NativeEnvelopeBin(gap, counts[i], mins[i], maxs[i]);
                if (gap) { gaps++; masked += counts[i]; }
                else if (counts[i] > 0) ranges++;
            }
            return new NativeEnvelope(bins, after - first, ranges, gaps, masked);
        }

        // Byte-for-byte the expression NativeEnvelopeProjection uses. Any
        // "faster" rearrangement here would move pixels.
        private static int BinOf(double x, NativeViewport view, int bins)
        {
            if (x <= view.XMin) return 0;
            if (x >= view.XMax) return bins - 1;
            int index = (int)(((x - view.XMin) / view.XSpan) * bins);
            return Math.Max(0, Math.Min(bins - 1, index));
        }
    }
}
