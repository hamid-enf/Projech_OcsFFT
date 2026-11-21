using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    // ======================================================================
    // R236 — THE SCOPE COMPLETION ENGINE: sin(x)/x display reconstruction,
    // measurement statistics over acquisitions (Welford) and the
    // measurement histogram. The last two researched canon items plus the
    // canon-gap closure (AUTO trigger, Ref A, trend, deskew, memory depth,
    // the zoom window — wired in the App layer).
    // ======================================================================

    /// <summary>sin(x)/x display reconstruction: the ideal-bandlimited
    /// interpolator every DSO offers between the sample points. The
    /// windowed sinc (Blackman window, 12 taps per side, edge-clamped) —
    /// display-ONLY by law: the measurements, cursors, DMM and the
    /// recorder stay on the RAW samples; only the chart's view is
    /// densified (the time axis keeps its true span: the rate handed to
    /// the chart scales by the same factor).</summary>
    public static class SincReconstruct
    {
        /// <summary>The window half-width in taps (Blackman-windowed).</summary>
        public const int Taps = 12;

        /// <summary>Densify src by factor (2/4/8): (n-1)*factor + 1 points
        /// spanning the same interval. The result is written into the
        /// caller's scratch (reused every tick — the industrial law: no
        /// per-tick allocation) and returned. Factor 1 returns src
        /// untouched.</summary>
        public static double[] Resample(double[] src, int factor, ref double[] scratch)
        {
            if (src == null) throw new ArgumentNullException("src");
            if (factor < 1) throw new ArgumentOutOfRangeException("factor", "The sinc factor must be >= 1 (got " + factor + ").");
            if (factor == 1 || src.Length < 2) return src;
            int dense = (src.Length - 1) * factor + 1;
            if (scratch == null || scratch.Length != dense)
            {
                scratch = new double[dense];
            }
            ResampleKernel(src, src.Length, factor, scratch, dense);
            return scratch;
        }

        /// <summary>R282ae (the capacity law): resample src[0..count) with
        /// the SAME kernel, into a REUSED scratch — capacity-checked, grown
        /// with headroom, never shrunk — and report the dense length
        /// (denseCount). The streaming render's epoch intersection drifts
        /// a sample or two each tick, and the exact-length contract
        /// reallocated the run buffer AND the dense scratch on EVERY tick;
        /// at a wide window that is LOH-class bytes per channel per tick —
        /// the R251c GC-freeze cycle back through the sinc path. The
        /// values are bit-identical to the two-argument form.</summary>
        public static double[] Resample(double[] src, int count, int factor,
            ref double[] scratch, out int denseCount)
        {
            if (src == null) throw new ArgumentNullException("src");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (count > src.Length)
            {
                throw new ArgumentException("count exceeds the source length.", "count");
            }
            if (factor < 1) throw new ArgumentOutOfRangeException("factor", "The sinc factor must be >= 1 (got " + factor + ").");
            if (factor == 1 || count < 2)
            {
                denseCount = count;
                return src;
            }
            denseCount = (count - 1) * factor + 1;
            if (scratch == null || scratch.Length < denseCount)
            {
                // headroom: the intersection grows a sample at a time — an
                // exact size would reallocate again next tick
                scratch = new double[denseCount + (denseCount >> 2) + 4];
            }
            ResampleKernel(src, count, factor, scratch, denseCount);
            return scratch;
        }

        /// <summary>R130 (AUDIT V3 A-15): the (sinc, win) pairs of
        /// ResampleKernel, tabulated per (phase, tap) — s = t - k with
        /// t = i/factor takes only factor x 2*Taps distinct values, so
        /// the direct loop paid 3 trig calls per tap per dense output
        /// forever for the same numbers. The pairs are stored
        /// UN-MERGED so the kernel's src*sinc*win association — and
        /// therefore every output bit — is preserved; and the table is
        /// only used for POWER-OF-TWO factors (production: 2/4/8),
        /// where t = k0 + phase/factor decomposes exactly in doubles
        /// (for e.g. factor 3 the two forms differ in the last ULP, so
        /// non-power-of-two keeps the direct loop, bit-identical by
        /// construction). ValueAt stays direct by law (one-shot), and
        /// its parity with the dense curve is untouched.
        /// Mirror-first: mirror_r130_sinc_table.py.</summary>
        private static readonly double[][,] SincTables = new double[65][,];
        private static readonly object SincTableLock = new object();

        private static double[,] TableFor(int factor)
        {
            if (factor > 64 || (factor & (factor - 1)) != 0) return null;
            lock (SincTableLock)
            {
                double[,] table = SincTables[factor];
                if (table != null) return table;
                table = new double[factor, 2 * Taps * 2];
                for (int phase = 0; phase < factor; phase++)
                {
                    for (int n = 0; n < 2 * Taps; n++)
                    {
                        double s = (double)phase / factor - (n - Taps + 1);
                        if (s == 0.0)
                        {
                            table[phase, 2 * n] = 1.0;
                            table[phase, 2 * n + 1] = 1.0;
                            continue;
                        }
                        table[phase, 2 * n] = Math.Sin(Math.PI * s) / (Math.PI * s);
                        table[phase, 2 * n + 1] = 0.42 + 0.5 * Math.Cos(Math.PI * s / Taps)
                            + 0.08 * Math.Cos(2.0 * Math.PI * s / Taps);
                    }
                }
                SincTables[factor] = table;
                return table;
            }
        }

        /// <summary>The shared densify kernel — one law, two sizing
        /// contracts (the exact-size two-argument form above and the
        /// capacity three-argument form; the values are identical by
        /// construction).</summary>
        private static void ResampleKernel(double[] src, int count, int factor,
            double[] dense, int denseCount)
        {
            double[,] table = TableFor(factor);   // R130: null = direct (bit-identical either way)
            for (int i = 0; i < denseCount; i++)
            {
                double t = (double)i / factor;
                int k0 = (int)Math.Floor(t);
                int phase = table != null ? i % factor : 0;
                double acc = 0.0;
                for (int k = k0 - Taps + 1; k <= k0 + Taps; k++)
                {
                    int kk = k < 0 ? 0 : (k >= count ? count - 1 : k);   // edge clamp
                    double s = t - k;
                    if (s == 0.0)
                    {
                        acc += src[kk];
                        continue;
                    }
                    if (table != null)
                    {
                        int n = k - (k0 - Taps + 1);
                        acc += src[kk] * table[phase, 2 * n] * table[phase, 2 * n + 1];
                        continue;
                    }
                    double sinc = Math.Sin(Math.PI * s) / (Math.PI * s);
                    double win = 0.42 + 0.5 * Math.Cos(Math.PI * s / Taps)
                        + 0.08 * Math.Cos(2.0 * Math.PI * s / Taps);
                    acc += src[kk] * sinc * win;
                }
                dense[i] = acc;
            }
        }

        /// <summary>R6-1 (the audit's cursor item): the SAME
        /// Blackman-windowed sinc kernel the drawn dense curve rides,
        /// evaluated at ONE fractional position t (in samples of src) —
        /// the cursor's readout must match the pixels. Bit-identical to
        /// Resample's dense node at t (the same arithmetic, one value:
        /// dense[i] is this loop at t = i/factor). The caller owns the
        /// window: src must span the neighborhood [floor(t)-Taps+1,
        /// floor(t)+Taps] clamped to the data's own bounds — exactly the
        /// samples the resampler's edge clamp would read. Proven in
        /// tools/mirrors/mirror_r61.py (every dense node bit-identical,
        /// the linear defect reproduced, the extraction-window law).</summary>
        public static double ValueAt(double[] src, int count, double t)
        {
            if (src == null) throw new ArgumentNullException("src");
            if (count < 1) throw new ArgumentOutOfRangeException("count",
                "The kernel needs at least one sample (got " + count + ").");
            if (count > src.Length)
            {
                throw new ArgumentException("count exceeds the source length.", "count");
            }
            if (count == 1) return src[0];
            int k0 = (int)Math.Floor(t);
            double acc = 0.0;
            for (int k = k0 - Taps + 1; k <= k0 + Taps; k++)
            {
                int kk = k < 0 ? 0 : (k >= count ? count - 1 : k);   // edge clamp — the resampler's own law
                double s = t - k;
                if (s == 0.0)
                {
                    acc += src[kk];
                    continue;
                }
                double sinc = Math.Sin(Math.PI * s) / (Math.PI * s);
                double win = 0.42 + 0.5 * Math.Cos(Math.PI * s / Taps)
                    + 0.08 * Math.Cos(2.0 * Math.PI * s / Taps);
                acc += src[kk] * sinc * win;
            }
            return acc;
        }
    }

    /// <summary>Measurement statistics over acquisitions: Welford's
    /// online algorithm (numerically stable, one pass, zero memory beyond
    /// five scalars) plus min/max/count. One Add per acquisition; the
    /// readout shows mean ± sigma [min..max] with the acquisition
    /// count.</summary>
    public sealed class AcquisitionStats
    {
        // R282at part B (law 7): the drain worker Adds one Vpp per tick
        // while the UI readout reads the five scalars — plain fields were
        // a torn read (a mean divided by a half-updated n). One leaf
        // object, the DeepRing shape: holds are nanoseconds (Welford is
        // ~10 flops; the readout is 5 gets at its 15 Hz throttle).
        private readonly object _gate = new object();
        private long _n;
        private double _mean;
        private double _m2;
        private double _min = double.PositiveInfinity;
        private double _max = double.NegativeInfinity;

        public long Count
        {
            get { lock (_gate) { return _n; } }
        }
        public double Mean
        {
            get { lock (_gate) { return _n == 0 ? 0.0 : _mean; } }
        }
        public double Min
        {
            get { lock (_gate) { return _n == 0 ? 0.0 : _min; } }
        }
        public double Max
        {
            get { lock (_gate) { return _n == 0 ? 0.0 : _max; } }
        }

        /// <summary>The POPULATION sigma (sigma of the values seen; the
        /// scope-canon statistics choice).</summary>
        public double Sigma()
        {
            lock (_gate)
            {
                if (_n < 1) return 0.0;
                double v = _m2 / _n;
                return v <= 0.0 ? 0.0 : Math.Sqrt(v);
            }
        }

        public void Add(double value)
        {
            // R125 (A-16): the finite law — one NaN (a Vpp over an
            // all-gap window) poisoned the Welford history forever.
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            lock (_gate)
            {
                _n++;
                double d = value - _mean;
                _mean += d / _n;
                _m2 += d * (value - _mean);
                if (value < _min) _min = value;
                if (value > _max) _max = value;
            }
        }

        public void Reset()
        {
            lock (_gate)
            {
                _n = 0;
                _mean = 0.0;
                _m2 = 0.0;
                _min = double.PositiveInfinity;
                _max = double.NegativeInfinity;
            }
        }
    }

    /// <summary>The measurement histogram: bins the last N acquisition
    /// values (the trend ring's content) over [min..max] and renders
    /// compact Unicode bars — real counts, one glance.</summary>
    public static class Histogram1D
    {
        /// <summary>Bin the values into count bins over [min..max] (the
        /// top value clamps into the last bin — the honest edge). Returns
        /// null for an empty input.</summary>
        public static int[] Build(double[] values, int bins)
        {
            if (values == null || values.Length == 0 || bins < 1) return null;
            // R125 (A-16): the finite law — (int)NaN clamped into
            // bin 0 before, drawing a left-edge spike that never
            // happened. No finite values -> null (the empty contract).
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            int finite = 0;
            for (int i = 0; i < values.Length; i++)
            {
                double v = values[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
                finite++;
            }
            if (finite == 0) return null;
            var counts = new int[bins];
            if (hi <= lo)
            {
                counts[0] = finite;   // a constant measurement: one spike
                return counts;
            }
            // Two perfectly finite values can still have an unrepresentable
            // difference (e.g. -1e308 .. +1e308). Subtracting before
            // normalizing made both the denominator and the upper numerator
            // Infinity; Infinity/Infinity became NaN and cast to bin ZERO.
            // Halve both endpoints only in this exceptional domain: the
            // ordinary path keeps its original rounding and bin boundaries.
            double span = hi - lo;
            bool scaled = double.IsInfinity(span);
            double scaledLo = scaled ? lo * 0.5 : lo;
            double scaledSpan = scaled ? hi * 0.5 - scaledLo : span;
            for (int i = 0; i < values.Length; i++)
            {
                double v = values[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                double fraction = scaled ? (v * 0.5 - scaledLo) / scaledSpan : (v - lo) / span;
                int b = (int)(fraction * bins);
                if (b >= bins) b = bins - 1;
                if (b < 0) b = 0;
                counts[b]++;
            }
            return counts;
        }

        private const string Ramps = "▁▂▃▄▅▆▇█";

        /// <summary>Render the counts as compact Unicode bars (the height
        /// is the bin's share of the busiest bin — real data, one
        /// glance).</summary>
        public static string BarsText(int[] counts)
        {
            if (counts == null || counts.Length == 0) return "";
            int peak = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] > peak) peak = counts[i];
            }
            if (peak == 0) return new string('▁', counts.Length);
            var sb = new StringBuilder(counts.Length);
            for (int i = 0; i < counts.Length; i++)
            {
                int level = (int)Math.Round((double)counts[i] / peak * (Ramps.Length - 1));
                sb.Append(Ramps[level < 0 ? 0 : (level > Ramps.Length - 1 ? Ramps.Length - 1 : level)]);
            }
            return sb.ToString();
        }

    }
}
