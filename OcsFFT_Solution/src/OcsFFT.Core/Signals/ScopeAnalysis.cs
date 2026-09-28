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
            int n = src.Length;
            int dense = (n - 1) * factor + 1;
            if (scratch == null || scratch.Length != dense)
            {
                scratch = new double[dense];
            }
            for (int i = 0; i < dense; i++)
            {
                double t = (double)i / factor;
                int k0 = (int)Math.Floor(t);
                double acc = 0.0;
                for (int k = k0 - Taps + 1; k <= k0 + Taps; k++)
                {
                    int kk = k < 0 ? 0 : (k >= n ? n - 1 : k);   // edge clamp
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
                scratch[i] = acc;
            }
            return scratch;
        }
    }

    /// <summary>Measurement statistics over acquisitions: Welford's
    /// online algorithm (numerically stable, one pass, zero memory beyond
    /// five scalars) plus min/max/count. One Add per acquisition; the
    /// readout shows mean ± sigma [min..max] with the acquisition
    /// count.</summary>
    public sealed class AcquisitionStats
    {
        private long _n;
        private double _mean;
        private double _m2;
        private double _min = double.PositiveInfinity;
        private double _max = double.NegativeInfinity;

        public long Count { get { return _n; } }
        public double Mean { get { return _n == 0 ? 0.0 : _mean; } }
        public double Min { get { return _n == 0 ? 0.0 : _min; } }
        public double Max { get { return _n == 0 ? 0.0 : _max; } }

        /// <summary>The POPULATION sigma (sigma of the values seen; the
        /// scope-canon statistics choice).</summary>
        public double Sigma()
        {
            if (_n < 1) return 0.0;
            double v = _m2 / _n;
            return v <= 0.0 ? 0.0 : Math.Sqrt(v);
        }

        public void Add(double value)
        {
            _n++;
            double d = value - _mean;
            _mean += d / _n;
            _m2 += d * (value - _mean);
            if (value < _min) _min = value;
            if (value > _max) _max = value;
        }

        public void Reset()
        {
            _n = 0;
            _mean = 0.0;
            _m2 = 0.0;
            _min = double.PositiveInfinity;
            _max = double.NegativeInfinity;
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
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] < lo) lo = values[i];
                if (values[i] > hi) hi = values[i];
            }
            var counts = new int[bins];
            if (hi <= lo)
            {
                counts[0] = values.Length;   // a constant measurement: one spike
                return counts;
            }
            for (int i = 0; i < values.Length; i++)
            {
                int b = (int)((values[i] - lo) / (hi - lo) * bins);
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

        /// <summary>The bin edges for a readout (lo..hi).</summary>
        public static string RangeText(double lo, double hi)
        {
            return lo.ToString("0.###", CultureInfo.InvariantCulture)
                + ".." + hi.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
