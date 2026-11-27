// =====================================================================
// ENF OcsFFT — Core / Signals / MeasurementMath.cs
// ---------------------------------------------------------------------------
// Epoch 1.4 (R101): MEASUREMENT COMPLETION — the gated-measurement math
// the statistics panel, the gate engine and the automation core will
// stand on. Everything here is a pure function over (array, gate):
//
//   GATE       GateWindow(fs, count, from, to) -> inclusive [i0..i1].
//              i0 = first sample at time >= from (ceil), i1 = last
//              sample at time <= to (floor); a gate that starts after
//              the capture end, ends before sample 0, falls between two
//              samples, or has a non-positive span is an ERROR — never
//              a silently invented sample.
//   STATS      Statistics: count/mean/min/max/median (even = mean of the
//              middle pair)/RMS/population StdDev/AC-RMS. (AC-RMS is
//              mathematically the population StdDev — kept as its own
//              named field because it is its own scope measurement.)
//   AREA       Trapezoidal integral in V*s over the gate.
//   TOP/BASE   Percentile estimate: Top = P95, Base = P5 — robust to
//              overshoot spikes (a spike above the plateau does not
//              drag Top up, unlike a max-based estimate). On non-pulse
//              signals it honestly reports the percentile span.
//   OVERSHOOT  (Max - Top)/(Top - Base)*100 % of amplitude; NaN when the
//              signal is flat (Top == Base).
//   PRESHOOT   The excursion above Top BEFORE the main rising edge: the
//              edge is the first mid-crossing that HOLDS for >= 5% of
//              the gate (pre-edge ringing does not count as the edge);
//              no edge (or an empty pre-region) -> 0.
//   FREQUENCY  Median mid-level crossing intervals, with a bounded
//              inlier average for well-supported short periods so sampled
//              phase jitter does not systematically bias the median.
//              Non-finite gaps never contribute an interval. NaN with
//              fewer than 2 crossings.
//   DELAY      Cross-correlation lag within +/-maxLag samples over the
//              gated overlap; POSITIVE = b lags a. Ties keep the
//              smallest lag. Default maxLag = clamp(count/4, 1, 1024).
//   PHASE      Delay * Frequency(a) * 360, wrapped into [-180, 180];
//              NaN when the frequency is undefined.
//   EVENTS     AddMeasurement appends a typed event to a capture: kind
//              "measurement" when inside the limits (or unlimited),
//              kind "error" with an OUT OF LIMITS suffix when not — so
//              gate violations land in the EventDatabase/timeline.
//
// Goldens in MeasurementTests were derived from a Python mirror of the
// EXACT algorithms before the C# was written (the R96/R100b rule).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The gated statistics bundle.</summary>
    public sealed class MeasurementStats
    {
        public int Count;
        public double Mean;
        public double Min;
        public double Max;
        public double StdDev;
        public double Rms;
        public double AcRms;
    }

    /// <summary>Gated measurement math: statistics, area, pulse metrics, delay/phase.</summary>
    public static class MeasurementMath
    {
        // ------------------------------------------------------------------
        // Gate
        // ------------------------------------------------------------------
        /// <summary>Map a time gate to the inclusive sample window [i0..i1].</summary>
        public static void GateWindow(double sampleRateHz, int count,
            double fromSeconds, double toSeconds, out int i0, out int i1)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            if (count < 1)
            {
                throw new ArgumentException("The capture needs at least one sample.");
            }
            if (double.IsNaN(fromSeconds) || double.IsNaN(toSeconds) || !(fromSeconds < toSeconds))
            {
                throw new ArgumentException("The gate must be a positive time span (from < to).");
            }
            // S11-05 (the V2 audit's overflow item): the index math runs in
            // DOUBLE and clamps into the capture's range BEFORE the cast —
            // (int)Math.Ceiling(3000 s * 1 MS/s) overflowed to a negative
            // and a gate past the end sliced sample 0 instead of refusing.
            double want0 = Math.Ceiling(SnapGateIndex(fromSeconds * sampleRateHz));
            double want1 = Math.Floor(SnapGateIndex(toSeconds * sampleRateHz));
            if (want0 > count - 1)
            {
                throw new ArgumentException("The gate starts after the capture end (last sample at "
                    + ((count - 1) / sampleRateHz).ToString("0.######", CultureInfo.InvariantCulture) + " s).");
            }
            if (want1 < 0)
            {
                throw new ArgumentException("The gate ends before the first sample.");
            }
            if (want0 < 0) want0 = 0;
            if (want1 > count - 1) want1 = count - 1;
            int raw0 = (int)want0;
            int raw1 = (int)want1;
            i0 = raw0;
            i1 = raw1;
            if (i1 < i0)
            {
                throw new ArgumentException("The gate falls between two samples (no sample inside).");
            }
        }

        // A cursor on a sample may arrive as 10.000000000000004 after
        // subtracting the displayed origin and scaling. Snap only the few
        // floating-point ulps around an integer, not a genuinely fractional
        // sample position. Infinity remains available to the range guards.
        private static double SnapGateIndex(double index)
        {
            if (double.IsNaN(index) || double.IsInfinity(index)) return index;
            double nearest = Math.Round(index);
            if (nearest == 0.0) return index; // preserve genuinely positive/negative gates at sample zero
            double tolerance = 8.0 * 2.2204460492503131e-16 * Math.Max(1.0, Math.Abs(index));
            return Math.Abs(index - nearest) <= tolerance ? nearest : index;
        }

        // ------------------------------------------------------------------
        // Statistics
        // ------------------------------------------------------------------
        /// <summary>Count/mean/min/max/median/StdDev(population)/RMS/AC-RMS over [i0..i1].</summary>
        public static MeasurementStats Statistics(double[] x, int i0, int i1)
        {
            if (x == null) throw new ArgumentNullException("x");
            CheckGate(i0, i1, x.Length);
            // R125 (A-11): ONE finite law (R19) for every statistic in
            // this class — a non-finite sample is skipped and never
            // counted; Count is the FINITE count. The old body summed
            // NaN into Mean/StdDev/Rms (NaN forever after) while Min/Max
            // silently ignored it and Count still claimed the whole
            // gate. An all-non-finite gate reads NaN with Count 0.
            var result = new MeasurementStats
            {
                Count = 0,
                Min = double.PositiveInfinity,
                Max = double.NegativeInfinity
            };
            double sum = 0.0;
            int finite = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                sum += v;
                if (v < result.Min) result.Min = v;
                if (v > result.Max) result.Max = v;
                finite++;
            }
            result.Count = finite;
            if (finite == 0)
            {
                result.Min = double.NaN;
                result.Max = double.NaN;
                result.Mean = double.NaN;
                result.StdDev = double.NaN;
                result.Rms = double.NaN;
                result.AcRms = double.NaN;
                return result;
            }
            result.Mean = sum / finite;
            double variance = 0.0;
            double sumSquares = 0.0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                double d = v - result.Mean;
                variance += d * d;
                sumSquares += v * v;
            }
            variance /= finite;
            result.StdDev = Math.Sqrt(variance);
            result.Rms = Math.Sqrt(sumSquares / result.Count);
            // S11-07 (the V2 audit's AcRms item): the sqrt(rms^2 - mean^2)
            // detour was the same quantity on a WORSE path — the
            // catastrophic-cancellation subtraction (a big DC against a
            // small ripple cancels 16+ digits). The two-pass StdDev above
            // is the law.
            result.AcRms = result.StdDev;
            // R282at-B8 (agent 2's 270 ms): the median's sort is GONE from
            // the live path — the stats panel never displayed it (the cells
            // are n/mean/min/max/sigma/RMS) and the sort was ~90% of the
            // big-rung read: a fresh n-double copy + Array.Sort, 110-140 ms
            // per channel at n=1M, twice per refresh (the n·log n model
            // reproduces both independent benches). The median moved to its
            // own on-demand method; the field retired with it.
            return result;
        }

        /// <summary>R282at-B8: the median on demand — a fresh copy plus a
        /// sort is O(n log n), so it never rides the live read path again
        /// (the panel never showed it; SelfTestHost keeps the arithmetic
        /// honest here).</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Median(double[] x, int i0, int i1)
        {
            if (x == null) throw new ArgumentNullException("x");
            CheckGate(i0, i1, x.Length);
            // R125 (A-11): the finite law — Array.Sort sinks NaN before
            // every number, biasing the median (or returning the NaN
            // outright). Non-finite samples never enter the segment;
            // an all-non-finite gate medians to NaN.
            int finite = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (!double.IsNaN(v) && !double.IsInfinity(v)) finite++;
            }
            if (finite == 0) return double.NaN;
            var segment = new double[finite];
            int w = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (!double.IsNaN(v) && !double.IsInfinity(v)) segment[w++] = v;
            }
            Array.Sort(segment);
            return (segment.Length % 2 == 1)
                ? segment[segment.Length / 2]
                : (segment[segment.Length / 2 - 1] + segment[segment.Length / 2]) / 2.0;
        }

        /// <summary>Trapezoidal integral of x over the gate, in V*s. A single-sample gate integrates to 0.</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Area(double[] x, double sampleRateHz, int i0, int i1)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            CheckGate(i0, i1, x.Length);
            double dt = 1.0 / sampleRateHz;
            double sum = 0.0;
            for (int i = i0; i < i1; i++)
            {
                sum += 0.5 * (x[i] + x[i + 1]) * dt;
            }
            return sum;
        }

        // ------------------------------------------------------------------
        // Pulse metrics
        // ------------------------------------------------------------------
        /// <summary>The dual-mode histogram's bucket count.</summary>
        public const int TopBaseBuckets = 256;
        /// <summary>The minimum separation between the two modes, in
        /// buckets (~3% of the span).</summary>
        public const int TopBaseSeparationBuckets = 8;
        /// <summary>The maximum cluster extension per side, in buckets
        /// (half the separation — the clusters can never meet).</summary>
        private const int TopBaseClusterCap = 4;

        /// <summary>S11-06 (the V2 audit's TopBase item): Top and Base
        /// are the TWO LEVELS of the waveform — the dual-mode histogram,
        /// O(N). The old whole-window sort with P95/P5 read the BASE as
        /// "top" for any pulse under 5% duty (the 95th percentile of a
        /// low-duty pulse sits at the base level; Overshoot read NaN or
        /// nonsense) and every call cost O(N log N). THE LAW: a 256-bucket
        /// histogram; the primary mode's own bucket must hold >= n/32
        /// samples (a real LEVEL concentrates — a unimodal spread like
        /// Gaussian noise holds ~1.3% and falls back to the percentile
        /// law below); the second mode is the tallest bucket at least 8
        /// buckets away with >= max(2, n/200) samples (duty down to
        /// ~0.5% still reads); each level is refined to the MEAN of its
        /// cluster — the contiguous buckets holding at least a quarter of
        /// the mode's population, extension capped at 4 buckets per side
        /// (the noise spread merges, empty gaps stop). Flat stays flat
        /// (top == base, the overshoot stays NaN); a unimodal window
        /// keeps the percentile law (a spread, not two levels).</summary>
        public static void TopBase(double[] x, int i0, int i1, out double top, out double baseLevel)
        {
            if (x == null) throw new ArgumentNullException("x");
            CheckGate(i0, i1, x.Length);
            // R125 (A-11): the finite law — min/max, the histogram and
            // the level means see finite samples only, and `count` is
            // the finite total the concentration law judges. The old
            // x[i0] seed NaN-froze min behind a leading gap, and
            // non-finite samples histogrammed into bin 0, biasing the
            // modes toward the bottom level.
            int count = 0;
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < min) min = v;
                if (v > max) max = v;
                count++;
            }
            if (count == 0)
            {
                top = double.NaN;
                baseLevel = double.NaN;
                return;
            }
            if (max <= min)
            {
                top = max;
                baseLevel = max;
                return;
            }
            double width = (max - min) / TopBaseBuckets;
            var hist = new int[TopBaseBuckets];
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                int b = (int)((v - min) / width);
                if (b < 0) b = 0;
                if (b > TopBaseBuckets - 1) b = TopBaseBuckets - 1;
                hist[b]++;
            }
            int modeA = 0;
            for (int b = 1; b < TopBaseBuckets; b++)
            {
                if (hist[b] > hist[modeA]) modeA = b;
            }
            // a real level concentrates: the primary mode's own bucket
            if ((long)hist[modeA] * 32 < count)   // R125 (A-10): int32 wrapped negative past ~67M samples in one gate
            {
                // unimodal: the percentile law (a spread, not two levels)
                top = Percentile(x, i0, i1, 0.95);
                baseLevel = Percentile(x, i0, i1, 0.05);
                return;
            }
            int floor = Math.Max(2, count / 200);
            int modeB = -1;
            for (int b = 0; b < TopBaseBuckets; b++)
            {
                if (Math.Abs(b - modeA) < TopBaseSeparationBuckets) continue;
                if (hist[b] < floor) continue;
                if (modeB < 0 || hist[b] > hist[modeB]) modeB = b;
            }
            if (modeB < 0)
            {
                // one level only: the percentile law keeps the old spread
                top = Percentile(x, i0, i1, 0.95);
                baseLevel = Percentile(x, i0, i1, 0.05);
                return;
            }
            int aLo = modeA, aHi = modeA;
            while (aLo - 1 >= 0 && aLo - 1 >= modeA - TopBaseClusterCap
                && (long)hist[aLo - 1] * 4 >= hist[modeA])
            {
                aLo--;
            }
            while (aHi + 1 < TopBaseBuckets && aHi + 1 <= modeA + TopBaseClusterCap
                && (long)hist[aHi + 1] * 4 >= hist[modeA])
            {
                aHi++;
            }
            int bLo = modeB, bHi = modeB;
            while (bLo - 1 >= 0 && bLo - 1 >= modeB - TopBaseClusterCap
                && (long)hist[bLo - 1] * 4 >= hist[modeB])
            {
                bLo--;
            }
            while (bHi + 1 < TopBaseBuckets && bHi + 1 <= modeB + TopBaseClusterCap
                && (long)hist[bHi + 1] * 4 >= hist[modeB])
            {
                bHi++;
            }
            double sumA = 0, sumB = 0;
            int nA = 0, nB = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                int b = (int)((v - min) / width);
                if (b < 0) b = 0;
                if (b > TopBaseBuckets - 1) b = TopBaseBuckets - 1;
                if (b >= aLo && b <= aHi)
                {
                    sumA += x[i];
                    nA++;
                }
                else if (b >= bLo && b <= bHi)
                {
                    sumB += x[i];
                    nB++;
                }
            }
            double levelA = nA > 0 ? sumA / nA : (modeA + 0.5) * width + min;
            double levelB = nB > 0 ? sumB / nB : (modeB + 0.5) * width + min;
            top = levelA > levelB ? levelA : levelB;
            baseLevel = levelA > levelB ? levelB : levelA;
        }

        /// <summary>Overshoot in % of amplitude: (Max - Top)/(Top - Base)*100; NaN when flat.</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Overshoot(double[] x, int i0, int i1)
        {
            double top, baseLevel;
            TopBase(x, i0, i1, out top, out baseLevel);
            if (top == baseLevel) return double.NaN;
            double max = double.NegativeInfinity;
            for (int i = i0; i <= i1; i++)
            {
                if (x[i] > max) max = x[i];
            }
            return (max - top) / (top - baseLevel) * 100.0;
        }

        /// <summary>Preshoot in % of amplitude: the excursion above Top before the main
        /// rising edge (the first mid-crossing that holds for >= 5% of the gate).
        /// No rising edge or an empty pre-region -> 0; flat signal -> NaN.</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Preshoot(double[] x, int i0, int i1)
        {
            if (x == null) throw new ArgumentNullException("x");
            CheckGate(i0, i1, x.Length);
            int count = i1 - i0 + 1;
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = i0; i <= i1; i++)
            {
                if (x[i] < min) min = x[i];
                if (x[i] > max) max = x[i];
            }
            double mid = (min + max) / 2.0;
            int hold = Math.Max(1, count / 20);
            int edge = -1;
            for (int i = i0 + 1; i <= i1; i++)
            {
                if (x[i - 1] < mid && x[i] >= mid)
                {
                    int last = Math.Min(i + hold - 1, i1);
                    bool stable = true;
                    for (int j = i; j <= last; j++)
                    {
                        if (x[j] < mid) { stable = false; break; }
                    }
                    if (stable) { edge = i; break; }
                }
            }
            if (edge < 0 || edge == i0) return 0.0;   // no rising edge / no pre-region
            double top, baseLevel;
            TopBase(x, i0, i1, out top, out baseLevel);
            if (top == baseLevel) return double.NaN;
            double preMax = double.NegativeInfinity;
            for (int i = i0; i < edge; i++)
            {
                if (x[i] > preMax) preMax = x[i];
            }
            return Math.Max(0.0, (preMax - top) / (top - baseLevel) * 100.0);
        }

        // ------------------------------------------------------------------
        // Frequency / delay / phase
        // ------------------------------------------------------------------
        /// <summary>Frequency from observed mid-level up-crossing intervals.
        /// The robust median serves long or sparse periods. For at least
        /// five short-period intervals, a well-supported cluster within
        /// 1.01 samples of that median is averaged to reduce phase-dependent
        /// sampling bias. Large outliers are excluded; noisy or near-Nyquist
        /// signals can still be ambiguous. NaN with fewer than two rises.</summary>
        public static double Frequency(double[] x, double sampleRateHz, int i0, int i1)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            CheckGate(i0, i1, x.Length);
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            if (!(max > min)) return double.NaN;
            double mid = (min + max) / 2.0;
            double band = 0.05 * (max - min);
            List<double> spans = new List<double>();
            bool armed = false, havePrevious = false, haveRise = false;
            double prev = 0, lastRise = 0;
            for (int i = i0; i <= i1; i++)
            {
                double sample = x[i];
                if (double.IsNaN(sample) || double.IsInfinity(sample))
                {
                    // Neither interpolation nor periods can cross a gap.
                    havePrevious = false;
                    haveRise = false;
                    continue;
                }
                if (!havePrevious)
                {
                    armed = !(sample >= mid + band);
                    prev = sample;
                    havePrevious = true;
                    continue;
                }
                if (!armed)
                {
                    if (sample < mid) armed = true;
                }
                else if (sample >= mid + band)
                {
                    double denom = sample - prev;
                    double f = denom > 0 ? (mid + band - prev) / denom : 0.0;
                    if (f < 0.0) f = 0.0;
                    if (f > 1.0) f = 1.0;
                    double rise = i - 1 + f;
                    if (haveRise) spans.Add(rise - lastRise);
                    lastRise = rise;
                    haveRise = true;
                    armed = false;
                }
                prev = sample;
            }
            if (spans.Count == 0) return double.NaN;
            double[] measured = spans.ToArray();
            double median = Median(measured, 0, measured.Length - 1);
            // On short periods the interpolation error is phase-dependent:
            // a median selects the majority phase instead of cancelling the
            // alternating sub-sample errors (e.g. 400 Hz reads 418.7 Hz on a
            // 1 kS/s grid). Average a well-supported local cluster around the
            // robust median (1.01 samples also includes the one-sample
            // dither of sampled square edges), excluding large outliers.
            // Keep the median for sparse evidence and longer periods.
            if (median < 10.0 && measured.Length >= 5)
            {
                double sum = 0.0;
                int kept = 0;
                for (int i = 0; i < measured.Length; i++)
                {
                    if (Math.Abs(measured[i] - median) > 1.01) continue;
                    sum += measured[i];
                    kept++;
                }
                if (kept >= 5 && (long)kept * 5 >= (long)measured.Length * 4)
                    median = sum / kept;
            }
            double frequency = sampleRateHz / median;
            // A uniformly sampled input cannot substantiate a frequency
            // above Nyquist, even if noisy crossing interpolation says so.
            return frequency > sampleRateHz * 0.5 ? double.NaN : frequency;
        }

        /// <summary>Cross-correlation delay in seconds; POSITIVE = b lags a.
        /// Ties keep the smallest lag. Default maxLag = clamp(count/4, 1, 1024).</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Delay(double[] a, double[] b, double sampleRateHz, int i0, int i1)
        {
            return Delay(a, b, sampleRateHz, i0, i1,
                Math.Min(1024, Math.Max(1, (i1 - i0 + 1) / 4)));
        }

        /// <summary>Cross-correlation delay with an explicit lag search bound;
        /// sub-sample refined (R127/A-09) and finite-only (R19) —
        /// NaN when no finite pair exists at any lag.</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Delay(double[] a, double[] b, double sampleRateHz, int i0, int i1,
            int maxLagSamples)
        {
            if (a == null) throw new ArgumentNullException("a");
            if (b == null) throw new ArgumentNullException("b");
            if (a.Length != b.Length)
            {
                throw new ArgumentException("Both channels must share one length.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }
            if (maxLagSamples < 1)
            {
                throw new ArgumentException("The lag bound must be at least 1 sample.");
            }
            CheckGate(i0, i1, a.Length);
            // S11-01 (the V2 audit's DC-bias item): the raw product sum
            // carried the DC sentence — N_overlap*meanA*meanB shrinks with
            // the lag, so any offset-biased pair (a unipolar ADC trace,
            // 0..3.3 V) peaked at lag=0 no matter the true delay (Phase
            // inherited the same lie). S11-01 answered with the
            // mean-centered covariance per overlap sample; R145
            // completes that cure with the normalized correlation
            // below (the covariance kept a subtler form of the
            // same disease — its magnitude rides the overlap
            // energies as they drift with the lag).
            // R127 (A-09) + R19: means and pairs over FINITE samples
            // only — one NaN anywhere made every score NaN, every
            // comparison false, and the method answered a silent 0.
            // The score curve is kept so the peak can be refined.
            var scores = new double[2 * maxLagSamples + 1];
            double best = double.NegativeInfinity;
            int bestLag = 0;
            for (int lag = -maxLagSamples; lag <= maxLagSamples; lag++)
            {
                // R145: the score is the NORMALIZED cross-correlation
                // (Pearson) of this lag's finite pairs — per-overlap
                // means, divided by the geometric mean of the pair
                // energies. The pre-R145 covariance (global means,
                // /count) is TILTED by the overlap energies' drift
                // across lags on any finite, non-integer-period
                // record, and the parabola's vertex rides the tilt:
                // 0.026 sample on the E1.4 cards (the bench's 89.908
                // degrees for a true 90) and 1.7 samples on a sparse-
                // period DC pair. The normalized score is invariant
                // to offset and gain per lag — S11-01's DC law holds
                // a fortiori. A degenerate overlap (either side flat
                // inside it: zero energy) scores 0, keeping the flat
                // tie law below; a lag with NO finite pair scores
                // -infinity, keeping the all-NaN NaN law.
                double sumA = 0.0, sumB = 0.0;
                long overlaps = 0;
                for (int i = i0; i <= i1; i++)
                {
                    int j = i + lag;
                    if (j < i0 || j > i1) continue;
                    double va = a[i], vb = b[j];
                    if (double.IsNaN(va) || double.IsInfinity(va)
                        || double.IsNaN(vb) || double.IsInfinity(vb)) continue;
                    sumA += va;
                    sumB += vb;
                    overlaps++;
                }
                double score;
                if (overlaps == 0)
                {
                    score = double.NegativeInfinity;
                }
                else
                {
                    double pairMeanA = sumA / overlaps;
                    double pairMeanB = sumB / overlaps;
                    double sab = 0.0, saa = 0.0, sbb = 0.0;
                    for (int i = i0; i <= i1; i++)
                    {
                        int j = i + lag;
                        if (j < i0 || j > i1) continue;
                        double va = a[i], vb = b[j];
                        if (double.IsNaN(va) || double.IsInfinity(va)
                            || double.IsNaN(vb) || double.IsInfinity(vb)) continue;
                        double da = va - pairMeanA;
                        double db = vb - pairMeanB;
                        sab += da * db;
                        saa += da * da;
                        sbb += db * db;
                    }
                    double denom = Math.Sqrt(saa * sbb);
                    score = denom > 0.0 ? sab / denom : 0.0;
                }
                scores[lag + maxLagSamples] = score;
                // S11-01: the normalization makes exact ties possible (flat
                // channels score 0 at every lag) — the documented contract
                // ("ties keep the smallest lag") is now EXPLICIT: a strict
                // win, else the smaller |lag| wins (the old overlap decay
                // broke ties toward 0 implicitly; the flat test pins it).
                if (score > best
                    || (score == best && Math.Abs(lag) < Math.Abs(bestLag)))
                {
                    best = score;
                    bestLag = lag;
                }
            }
            // R127 (A-09): the sub-sample refinement — the parabola
            // through the peak's three scores. R145 accuracy law
            // (mirror_r145's grid): the refined lag reads within
            // 0.01 sample of the truth at 10-200 samples per period
            // (measured worst 0.0065; the integer law's half-sample
            // was 9-18 degrees of phase). A peak ON the search edge
            // stays integer — its true vertex is outside the judged
            // range. No finite pair anywhere reads NaN.
            if (double.IsNegativeInfinity(best)) return double.NaN;
            double lagRefined = bestLag;
            if (bestLag > -maxLagSamples && bestLag < maxLagSamples)
            {
                double ym = scores[bestLag - 1 + maxLagSamples];
                double y0 = scores[bestLag + maxLagSamples];
                double yp = scores[bestLag + 1 + maxLagSamples];
                double denom = ym - 2.0 * y0 + yp;
                if (denom != 0.0 && !double.IsInfinity(ym) && !double.IsInfinity(yp))
                {
                    double delta = 0.5 * (ym - yp) / denom;
                    if (delta > 1.0) delta = 1.0;
                    if (delta < -1.0) delta = -1.0;
                    lagRefined = bestLag + delta;
                }
            }
            return lagRefined / sampleRateHz;
        }

        /// <summary>Phase of b relative to a in degrees, wrapped into [-180, 180];
        /// NaN when the reference frequency is undefined.</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static double Phase(double[] a, double[] b, double sampleRateHz, int i0, int i1,
            int maxLagSamples)
        {
            double frequency = Frequency(a, sampleRateHz, i0, i1);
            if (double.IsNaN(frequency)) return double.NaN;
            double delay = Delay(a, b, sampleRateHz, i0, i1, maxLagSamples);
            double phase = delay * frequency * 360.0;
            phase -= 360.0 * Math.Floor(phase / 360.0);
            if (phase > 180.0) phase -= 360.0;
            return phase;
        }

        // ------------------------------------------------------------------
        // Events (the gate engine's honest reporter)
        // ------------------------------------------------------------------
        /// <summary>Append a measurement event to a capture: kind "measurement"
        /// inside the limits (or unlimited), kind "error" with an OUT OF
        /// LIMITS suffix outside — gate violations land in the EventDatabase.</summary>
        /// <remarks>R134: No production consumer as of R134 — retained
        /// deliberately as golden-tested public surface (the mechanical
        /// census: tools/mirrors/mirror_r134_measurementmath_census.py).
        /// Wiring a consumer is a feature decision, not a fix.</remarks>
        public static CaptureEvent AddMeasurement(UnifiedCapture capture, double timeSeconds,
            string label, double value, double? minLimit, double? maxLimit)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (string.IsNullOrWhiteSpace(label))
            {
                throw new ArgumentException("The measurement label must not be blank.");
            }
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                // S11-09: infinity is not a measurement either — the raw
                // NaN check let +/-Inf reach the event and the report.
                throw new ArgumentException("The measurement value must be a finite number.");
            }
            bool pass = (minLimit == null || value >= minLimit.Value)
                     && (maxLimit == null || value <= maxLimit.Value);
            string text = label + " = " + value.ToString("0.######", CultureInfo.InvariantCulture);
            if (minLimit != null || maxLimit != null)
            {
                text += " (limits "
                    + (minLimit == null ? "-inf" : minLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                    + " .. "
                    + (maxLimit == null ? "+inf" : maxLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                    + ")";
            }
            if (!pass) text += " — OUT OF LIMITS";
            return capture.AddEvent(timeSeconds, pass ? "measurement" : "error", "measurement", text);
        }

        // ------------------------------------------------------------------
        // internals
        // ------------------------------------------------------------------
        private static void CheckGate(int i0, int i1, int length)
        {
            if (i0 < 0 || i1 < i0 || i1 >= length)
            {
                throw new ArgumentException("The sample window must satisfy 0 <= i0 <= i1 < "
                    + length.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }

        /// <summary>Nearest-rank percentile over [i0..i1]: index ceil(p*count)-1, clamped.</summary>
        private static double Percentile(double[] x, int i0, int i1, double p)
        {
            // R125 (A-11): the finite law (see Statistics) — the rank
            // is taken over finite samples only; none -> NaN.
            int count = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (!double.IsNaN(v) && !double.IsInfinity(v)) count++;
            }
            if (count == 0) return double.NaN;
            var segment = new double[count];
            int w = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = x[i];
                if (!double.IsNaN(v) && !double.IsInfinity(v)) segment[w++] = v;
            }
            Array.Sort(segment);
            int index = (int)Math.Ceiling(p * count) - 1;
            if (index < 0) index = 0;
            if (index > count - 1) index = count - 1;
            return segment[index];
        }
    }
}
