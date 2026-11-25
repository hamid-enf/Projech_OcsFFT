// =====================================================================
// ENF OcsFFT — Core / Signals / ArbTableOps.cs
// ---------------------------------------------------------------------------
// R223 (the arb editor goes dual): the deterministic TABLE OPERATIONS —
// the geometry layer of the editor's three-layer model:
//   TABLE    — these ops (Reverse / Rotate / Normalize / Resample): the
//              honest, destructive geometry edits; the anchors/expression
//              stay authored, a rebuild starts from them again;
//   CHANNEL  — the output controls (x scale, + offset, invert): a real
//              AFG's channel arithmetic (out = ±scale·v + dc, the offset
//              survives an invert — the Keysight law), never touching the
//              stored table;
//   VIEW     — V/div + s/div (the scope rungs) + the SUM/XY views.
// Every op is pure and mirror-pinned (mirror_r223.py, goldens simulated
// BEFORE this file existed).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Table geometry operations for the arbitrary-waveform
    /// editor. All ops are pure (a new table, the input untouched) and
    /// loud (a degenerate input is refused, never silently faked).</summary>
    public static class ArbTableOps
    {
        /// <summary>Time-reverse: out[i] = t[n-1-i].</summary>
        public static double[] Reverse(double[] table)
        {
            RequireTable(table);
            var result = new double[table.Length];
            for (int i = 0; i < table.Length; i++) result[i] = table[table.Length - 1 - i];
            return result;
        }

        /// <summary>Circular rotate (the delay/phase op): out[i] =
        /// t[(i - samples) mod n]. Positive = delayed, negative = advanced;
        /// the table is a LOOP, so the shift wraps (an arb phase offset in
        /// samples, exactly what a looping DAC emits).</summary>
        public static double[] Rotate(double[] table, int samples)
        {
            RequireTable(table);
            int n = table.Length;
            int shift = samples % n;
            if (shift < 0) shift += n;
            var result = new double[n];
            for (int i = 0; i < n; i++)
            {
                int src = i - shift;
                if (src < 0) src += n;
                result[i] = table[src];
            }
            return result;
        }

        /// <summary>Normalize so the LARGEST |value| equals the requested
        /// peak (the per-axis peak law — one sample touches it).</summary>
        public static double[] NormalizeToPeak(double[] table, double peak)
        {
            RequireTable(table);
            if (peak <= 0 || double.IsNaN(peak) || double.IsInfinity(peak))
                throw new ArgumentOutOfRangeException("peak", "The target peak must be a positive, finite number.");
            double maxAbs = 0;
            for (int i = 0; i < table.Length; i++)
            {
                double a = Math.Abs(table[i]);
                if (a > maxAbs) maxAbs = a;
            }
            if (maxAbs == 0)
                throw new ArgumentException("An all-zero table has no peak - write a waveform first.");
            double k = peak / maxAbs;
            var result = new double[table.Length];
            for (int i = 0; i < table.Length; i++) result[i] = table[i] * k;
            return result;
        }

        /// <summary>Linear resample to a new length (endpoint-inclusive):
        /// for m outputs, pos = j*(n-1)/(m-1), floor+frac lerp. m = 1
        /// returns the first sample. This legacy endpoint-inclusive law is
        /// for a one-shot record, not a periodic table.</summary>
        public static double[] Resample(double[] table, int newLength)
        {
            RequireTable(table);
            if (newLength < 1 || newLength > 16 * 1024 * 1024)
                throw new ArgumentOutOfRangeException("newLength", "The new length must be 1..16777216 samples.");
            int n = table.Length;
            var result = new double[newLength];
            if (newLength == 1)
            {
                result[0] = table[0];
                return result;
            }
            for (int j = 0; j < newLength; j++)
            {
                double pos = (double)j * (n - 1) / (newLength - 1);
                int i = (int)Math.Floor(pos);
                if (i >= n - 1)
                {
                    result[j] = table[n - 1];
                }
                else
                {
                    double f = pos - i;
                    result[j] = table[i] + (table[i + 1] - table[i]) * f;
                }
            }
            return result;
        }

        /// <summary>Periodic linear resampling at phase j*n/m, including
        /// interpolation from the final sample back to the first. No anti-
        /// alias filter is applied. Changing length at fixed DAC sample rate
        /// changes the output period; callers must adjust the rate themselves
        /// if they want to retain it. Length one samples phase zero.</summary>
        public static double[] ResamplePeriodic(double[] table, int newLength)
        {
            RequireTable(table);
            if (newLength < 1 || newLength > 16 * 1024 * 1024)
                throw new ArgumentOutOfRangeException("newLength", "The new length must be 1..16777216 samples.");
            if (newLength == 1) return new double[] { table[0] };
            if (table.Length == 1)
            {
                var constant = new double[newLength];
                for (int i = 0; i < newLength; i++) constant[i] = table[0];
                return constant;
            }
            return LoopSeam.ResampleLoop(table, newLength);
        }

        /// <summary>The CHANNEL arithmetic (the Keysight law): out =
        /// ±scale·v + dc — the invert flips the WAVE, the offset survives
        /// (a real AFG's channel: amplitude, offset, invert are channel
        /// properties, the table is the shape). Pure.</summary>
        /// <summary>R719 (F-42): the same finite law the parameters already
        /// obey, applied to the TABLE. One infinite sample used to pass
        /// straight through here (and ApplyRange then turned it into an
        /// all-NaN table, because an infinite span makes the affine factor
        /// zero), and the seam verdict then certified the result seamless.
        /// A non-finite table is refused at the door with the index that
        /// broke it.</summary>
        public static void RequireFiniteTable(double[] table, string what)
        {
            RequireTable(table);
            for (int i = 0; i < table.Length; i++)
            {
                if (double.IsNaN(table[i]) || double.IsInfinity(table[i]))
                {
                    throw new ArgumentException((what ?? "The table")
                        + " holds a non-finite sample at index "
                        + i.ToString(CultureInfo.InvariantCulture)
                        + " — no output law can repair it; fix or reload the table.");
                }
            }
        }

        public static double[] ApplyChannel(double[] table, double scale, double offset, bool invert)
        {
            RequireFiniteTable(table, "The channel table");
            if (double.IsNaN(scale) || double.IsInfinity(scale))
                throw new ArgumentOutOfRangeException("scale", "The channel scale must be finite.");
            if (double.IsNaN(offset) || double.IsInfinity(offset))
                throw new ArgumentOutOfRangeException("offset", "The channel offset must be finite.");
            double sign = invert ? -1.0 : 1.0;
            var result = new double[table.Length];
            for (int i = 0; i < table.Length; i++) result[i] = sign * scale * table[i] + offset;
            return result;
        }

        /// <summary>R282ak (his «دامنه دست خودم» order — «ماکسیمومش یک و
        /// نیم ولت باشه ... بتونم تعیین کنم مینیموم و ماکسیمومش»): the
        /// OUTPUT RANGE law — the channel's second output mode (the
        /// Keysight high/low precedent: amplitude+offset OR high+low,
        /// never both at once). out = min + (v - tmin)·(max - min)/(tmax -
        /// tmin): the table's OWN minimum lands EXACTLY on the requested
        /// min and its maximum on the requested max — an affine map, no
        /// clamp, no bend (a range beyond the pin's 0..Vref still rides
        /// the DC fit and clips COUNTED, the encode law unchanged). The
        /// invert flips the wave about the range's own midpoint
        /// (out' = min + max - out: the range survives, the wave turns
        /// over). OFF (the default) the scale/offset law above is the
        /// channel's law — auto, exactly his «اگه تعیین نکرده بودم
        /// اتوماتیک خودش».</summary>
        public static double[] ApplyRange(double[] table, double min, double max, bool invert)
        {
            RequireFiniteTable(table, "The channel table");
            if (double.IsNaN(min) || double.IsInfinity(min)
                || double.IsNaN(max) || double.IsInfinity(max))
                throw new ArgumentOutOfRangeException("min/max",
                    "The output range must be finite numbers.");
            if (max <= min)
                throw new ArgumentOutOfRangeException("max",
                    "The output range's max must be greater than its min.");
            double tmin = double.MaxValue, tmax = double.MinValue;
            for (int i = 0; i < table.Length; i++)
            {
                if (table[i] < tmin) tmin = table[i];
                if (table[i] > tmax) tmax = table[i];
            }
            if (!(tmax > tmin))
                return (double[])table.Clone();   // a constant table has no span — the range law is the identity
            double a = (max - min) / (tmax - tmin);
            double b = min - a * tmin;
            var result = new double[table.Length];
            for (int i = 0; i < table.Length; i++)
            {
                double fit = a * table[i] + b;
                result[i] = invert ? (min + max - fit) : fit;
            }
            return result;
        }

        /// <summary>The honest LOOP SUM of two tables that play
        /// independently on one clock: the true sum's period is
        /// LCM(lenA, lenB) samples (two looping tables of different
        /// lengths BEAT — that is what the summed output really does).
        /// The window is capped at maxSamples (a long beat is honestly
        /// truncated, never silently shortened). fs equality is the
        /// caller's law (two DACs on one clock) — refused here, loudly.</summary>
        public static double[] SumLoop(double[] a, double fsA, double[] b, double fsB,
            int maxSamples, out bool truncated, out long lcmSamples)
        {
            return CombineLoop(a, fsA, b, fsB, '+', maxSamples, out truncated, out lcmSamples);
        }

        /// <summary>R224: the LOOP COMBINE — the table math that lands a
        /// SAVED result (not just a view): A+B, A-B or A*B, each at the
        /// LCM beat of the two looping tables (the same law as SumLoop —
        /// now ONE implementation). Division is REFUSED: a zero sample in
        /// the divisor explodes — no honest table comes out of it.</summary>
        public static double[] CombineLoop(double[] a, double fsA, double[] b, double fsB,
            char op, int maxSamples, out bool truncated, out long lcmSamples)
        {
            RequireTable(a);
            RequireTable(b);
            if (op != '+' && op != '-' && op != '*')
                throw new ArgumentException("The table ops are +, - and * (division is refused: "
                    + "a zero sample in the divisor explodes).");
            if (fsA <= 0) throw new ArgumentOutOfRangeException("fsA");
            if (fsB <= 0) throw new ArgumentOutOfRangeException("fsB");
            if (Math.Abs(fsA - fsB) > 0.0000001 * Math.Max(fsA, fsB))
                throw new ArgumentException("The combine needs ONE clock - set both channels to the same sample rate ("
                    + fsA.ToString("0.###") + " vs " + fsB.ToString("0.###") + " Hz).");
            if (maxSamples < 1) throw new ArgumentOutOfRangeException("maxSamples");
            long n = a.Length, m = b.Length;
            lcmSamples = n / Gcd(n, m) * m;
            truncated = lcmSamples > maxSamples;
            long total = Math.Min(lcmSamples, maxSamples);
            var result = new double[total];
            for (long i = 0; i < total; i++)
            {
                double va = a[(int)(i % n)], vb = b[(int)(i % m)];
                result[i] = op == '+' ? va + vb : op == '-' ? va - vb : va * vb;
            }
            return result;
        }

        /// <summary>R224: the SMOOTH — the one kernel (MathEngine's
        /// centered moving average, partial edges — the R185 law: one
        /// kernel, one place). Window 1 = the identity.</summary>
        public static double[] Smooth(double[] table, int windowSamples)
        {
            RequireTable(table);
            return MathEngine.MovingAverage(table, windowSamples);
        }

        /// <summary>Wrapped, centered moving-average for looping tables.
        /// Window 1 is identity; an even width leans half a sample left.</summary>
        public static double[] SmoothPeriodic(double[] table, int windowSamples)
        {
            RequireTable(table);
            return MathEngine.MovingAveragePeriodic(table, windowSamples);
        }

        /// <summary>R224: the FREEHAND STROKE — one mouse hop of the
        /// draw-on-chart editor. Writes value at index; when the pointer
        /// skipped samples (a fast drag), the gap fills LINEARLY between
        /// the previous hop and this one (the pencil never leaves gaps).
        /// Pure: returns a new table; out-of-range indices are ignored
        /// (the drag may leave the table's span).</summary>
        public static double[] GapFill(double[] table, int previousIndex, double previousValue,
            int index, double value)
        {
            RequireTable(table);
            var result = (double[])table.Clone();
            int n = result.Length;
            if (index < 0 || index >= n) return result;
            bool hasPrev = previousIndex >= 0 && previousIndex < n;
            if (!hasPrev || Math.Abs(index - previousIndex) <= 1)
            {
                result[index] = value;
                return result;
            }
            int lo = Math.Min(previousIndex, index);
            int hi = Math.Max(previousIndex, index);
            double vLo = previousIndex < index ? previousValue : value;
            double vHi = previousIndex < index ? value : previousValue;
            for (int k = lo; k <= hi; k++)
            {
                double f = (double)(k - lo) / (hi - lo);
                result[k] = vLo + (vHi - vLo) * f;
            }
            return result;
        }

        /// <summary>The XY/Lissajous pairing: sample i of A against sample
        /// i of B, over the SHORTEST table (the honest v1: the view shows
        /// the first common window; with different lengths the real trace
        /// drifts — the caller says so, we do not fake it).</summary>
        public static void XyPairs(double[] a, double[] b, out double[] xs, out double[] ys)
        {
            RequireTable(a);
            RequireTable(b);
            int count = Math.Min(a.Length, b.Length);
            xs = new double[count];
            ys = new double[count];
            Array.Copy(a, xs, count);
            Array.Copy(b, ys, count);
        }

        /// <summary>The dBm law (the SL-8 law, one place): a sine of the
        /// table's PEAK into the load. Purely resistive, no crest-factor
        /// invention — the readout says "into R".</summary>
        public static double DbmInto(double peak, double ohms)
        {
            if (peak < 0) throw new ArgumentOutOfRangeException("peak");
            if (ohms <= 0) throw new ArgumentOutOfRangeException("ohms");
            return 10.0 * Math.Log10(peak * peak / 2.0 / ohms / 0.001);
        }

        /// <summary>R226: the default TIME-CURSOR placement — the first
        /// two rising midline crossings of the table (the measured
        /// PERIOD: sample2 − sample1 is one full cycle, so fs/Δsamples is
        /// the frequency you type into the Signal Generator). The midline
        /// is (min+max)/2 of the table itself (robust under offset); the
        /// crossing rule is the EdgeTrigger convention — an at-level
        /// sample is HIGH (x[i−1] &lt; mid ≤ x[i]). A shape with fewer than
        /// two rising crossings (one edge, DC, a ramp) gets the honest
        /// fallback (0, n−1), the full table span, and found = false —
        /// never a borrowed crossing.</summary>
        public static bool AutoTimeCursors(double[] table, out int sample1, out int sample2)
        {
            RequireTable(table);
            int n = table.Length;
            if (n < 2) throw new ArgumentException("The cursor placement needs at least 2 samples.");
            double min = table[0], max = table[0];
            for (int i = 1; i < n; i++)
            {
                if (table[i] < min) min = table[i];
                if (table[i] > max) max = table[i];
            }
            double mid = 0.5 * (min + max);
            int found = 0;
            sample1 = 0;
            sample2 = n - 1;
            // R719 (F-59): the wrap pair (n-1 -> 0) IS an edge of a circular
            // table, and the canonical phase-zero single-cycle sine has BOTH
            // of its rising crossings exactly there: sin(2*pi*i/n) is 0 at
            // i=0, so table[0] < mid is false and the interior scan alone
            // finds nothing, while the table's true loop is n samples. The
            // view then placed cursor B at n-1 and measured fs/(n-1)
            // (761.9 Hz instead of 750 at 64 points -- a phase-dependent
            // 1.6 % error presented like a measurement).
            //
            // The wrap crossing must NOT be consumed first, though: that was
            // the first attempt at this fix and it broke the ordinary case.
            // For a multi-cycle table that starts at phase 0 -- 21 cycles of
            // 1 kHz at 48 kS/s, the workspace's own default -- sample 0 is
            // the first crossing and the pair is (0 -> 48): 48 samples, the
            // true 1000 Hz. Taking 0 as a crossing first paired it with 49
            // and reported 979.6 Hz, a 2 % error on the most common table in
            // the editor. So: the interior crossings win whenever there are
            // two of them, and the wrap edge is used only when it is the
            // ONLY usable edge.
            for (int i = 1; i < n; i++)
            {
                if (table[i - 1] < mid && table[i] >= mid)
                {
                    if (found == 0)
                    {
                        sample1 = i;
                        found = 1;
                    }
                    else
                    {
                        sample2 = i;
                        return true;
                    }
                }
            }
            // R719 (F-59): no interior pair. One crossing on the wrap edge
            // means the table is exactly one cycle long by construction (a
            // rising crossing repeats every n samples), so the period is n
            // samples, not n-1: sample2 = n is the NEXT occurrence of the
            // same phase, i.e. "one full table later". Reporting n-1 was the
            // 1.6 %-at-64-points error the report measured.
            bool wrapRises = table[n - 1] < mid && table[0] >= mid;
            if (wrapRises && found == 0)
            {
                sample1 = 0;
                sample2 = n;          // one whole table on -- the true loop
                return true;
            }
            if (wrapRises && found == 1)
            {
                // exactly one interior crossing plus the wrap: the interior
                // one and its next occurrence n samples later
                sample2 = sample1 + n;
                return true;
            }
            sample1 = 0;
            sample2 = n - 1;
            return false;
        }

        private static void RequireTable(double[] table)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length == 0) throw new ArgumentException("The table needs at least one sample.");
        }

        private static long Gcd(long a, long b)
        {
            while (b != 0)
            {
                long t = a % b;
                a = b;
                b = t;
            }
            return a;
        }
    }
}
