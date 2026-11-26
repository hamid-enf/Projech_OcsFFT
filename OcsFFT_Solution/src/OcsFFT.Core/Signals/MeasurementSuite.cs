// =====================================================================
// ENF OcsFFT — Core / Signals / MeasurementSuite.cs
// ---------------------------------------------------------------------------
// R168 (E4.7, gaps S4+S5+S6): THE MEASUREMENT SUITE — the three scope
// features every bench ships and the scan found missing here:
//
//   S4  THRESHOLDSET + THRESHOLDMATH — user-settable measurement
//       thresholds. Relative(10,50,90) — percent of the measured
//       window's amplitude, the default every scope ships — or
//       Absolute(lo,mid,hi) volts; Levels(vmin,vmax) resolves to volts
//       (finite, ordered lo < mid < hi; relative additionally 0..100).
//       ThresholdMath then computes rise/fall time, positive/negative
//       width and duty PARAMETERIZED by that set — what "user
//       thresholds" actually means (the competitor's measurement
//       engine, not just a settings page).
//       Crossing rules (pinned, the EdgeTrigger convention — a sample
//       exactly AT a level belongs to the HIGH side): rising at step i
//       when x[i-1] < L <= x[i], falling when x[i-1] >= L > x[i]; time
//       is linearly interpolated between the bracketing samples.
//       Rise = FIRST rising hi crossing minus the LAST rising lo
//       crossing before it (same step allowed — a fast edge crosses
//       both in one sample); a missing crossing is an HONEST NaN (the
//       edge began before the window — never a borrowed crossing).
//       Goldens: the 10-sample-ramp demo measures rise = fall =
//       EXACTLY 8 samples at 10/50/90, and 2.0 samples at absolute
//       0.4/0.5/0.6 — the at-level sample lands ON the crossing in
//       both directions.
//
//   S5  WAVEHISTOGRAM — waveform histograms, vertical AND horizontal
//       from ONE engine: Build(values, bins). Vertical = the
//       distribution of the samples (the Y axis); horizontal = the
//       distribution of a measurement series (per-cycle periods — the
//       X axis; feed it DeepMeasure's Cycles). Span = [min..max],
//       bin k = [lo+k*w, lo+(k+1)*w) EXCEPT the last bin includes max
//       (TotalCount == values.Length, always). A flat signal is ONE
//       bar (all counts in bin 0, width 0) — no exception, no invented
//       bins. Stats are computed FROM THE BINS: ModeIndex (first max),
//       ModeLevel/Mean/StdDev/PercentileLevel (bin centers,
//       nearest-rank) — the histogram's own view, the honest scope
//       semantics.
//
//   S6  MEASUREMENTLOG — measurement logging to file + the alarms
//       feed. Add(time, label, value, min?, max?) applies the
//       AddMeasurement limit rule (boundary-INCLUSIVE); Alarms()
//       returns the out-of-limits entries in order; ToCsv() is the
//       file format: header index,time_s,label,value,min_limit,
//       max_limit,verdict — invariant trimmed-6-decimal numbers,
//       empty fields for unlimited limits, OK/ALARM verdict, and
//       labels containing comma/quote/newline are CSV-quoted with
//       doubled inner quotes (never a corrupt spreadsheet).
//
//   MEASUREMENTDEMO — the deterministic demo: a trapezoid train with
//       10-sample linear ramps (0.0..0.9 up, 1.0..0.1 down) whose
//       period ALTERNATES 48/64 samples — the switching-regulator
//       jitter the horizontal histogram exists to expose. Depth
//       >= 112 (two complete cycles), fs > 0.
//
// Goldens in MeasurementSuiteTests were derived from mirror_r168.py
// (written and run BEFORE this file — the R96/R100b rule; the mirror
// caught six golden/fixture errors on its own first run, including a
// crossing-chain step-index hazard, before any C# existed).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    // ==================================================================
    // S4 — the user-settable threshold set
    // ==================================================================
    /// <summary>
    /// User-settable measurement thresholds: percent-of-amplitude (the
    /// 10/50/90 default) or absolute volts.
    /// </summary>
    public sealed class ThresholdSet
    {
        /// <summary>True when the thresholds are absolute volts.</summary>
        public bool IsAbsolute { get; private set; }

        /// <summary>Low threshold (percent, or volts when absolute).</summary>
        public double Low { get; private set; }

        /// <summary>Middle threshold (percent, or volts when absolute).</summary>
        public double Mid { get; private set; }

        /// <summary>High threshold (percent, or volts when absolute).</summary>
        public double High { get; private set; }

        private ThresholdSet(bool isAbsolute, double low, double mid, double high)
        {
            IsAbsolute = isAbsolute;
            Low = low;
            Mid = mid;
            High = high;
        }

        /// <summary>The default every scope ships: 10 % / 50 % / 90 % of amplitude.</summary>
        public static ThresholdSet Relative10_50_90()
        {
            return Relative(10, 50, 90);
        }

        /// <summary>Percent-of-amplitude thresholds (0 &lt;= low &lt; mid &lt; high &lt;= 100).</summary>
        public static ThresholdSet Relative(double lowPercent, double midPercent, double highPercent)
        {
            CheckOrdered(lowPercent, midPercent, highPercent, "relative");
            if (lowPercent < 0 || highPercent > 100)
            {
                throw new ArgumentException("Relative thresholds must stay inside 0..100 %.");
            }
            return new ThresholdSet(false, lowPercent, midPercent, highPercent);
        }

        /// <summary>Absolute thresholds in volts (low &lt; mid &lt; high, all finite).</summary>
        public static ThresholdSet Absolute(double lowVolts, double midVolts, double highVolts)
        {
            CheckOrdered(lowVolts, midVolts, highVolts, "absolute");
            return new ThresholdSet(true, lowVolts, midVolts, highVolts);
        }

        /// <summary>
        /// Resolve to volts against the measured window's span. Relative maps
        /// the percents into [vmin..vmax]; absolute passes the stored volts
        /// through unchanged. A degenerate flat span (vmin == vmax) is ALLOWED
        /// — every relative level collapses onto it and the measurements then
        /// honestly report NaN (no crossings exist).
        /// </summary>
        public void Levels(double vmin, double vmax, out double low, out double mid, out double high)
        {
            if (double.IsNaN(vmin) || double.IsNaN(vmax) || double.IsInfinity(vmin) || double.IsInfinity(vmax))
            {
                throw new ArgumentException("The window span must be finite numbers.");
            }
            if (vmax < vmin)
            {
                throw new ArgumentException("The window span must satisfy vmin <= vmax.");
            }
            if (IsAbsolute)
            {
                low = Low;
                mid = Mid;
                high = High;
                return;
            }
            double span = vmax - vmin;
            low = vmin + Low / 100.0 * span;
            mid = vmin + Mid / 100.0 * span;
            high = vmin + High / 100.0 * span;
        }

        private static void CheckOrdered(double low, double mid, double high, string kind)
        {
            if (double.IsNaN(low) || double.IsNaN(mid) || double.IsNaN(high)
                || double.IsInfinity(low) || double.IsInfinity(mid) || double.IsInfinity(high))
            {
                throw new ArgumentException("The " + kind + " thresholds must be finite numbers.");
            }
            if (!(low < mid && mid < high))
            {
                throw new ArgumentException("The " + kind + " thresholds must be ordered low < mid < high.");
            }
        }
    }

    // ==================================================================
    // S4 — the thresholded measurements
    // ==================================================================
    /// <summary>
    /// Rise/fall time, widths and duty PARAMETERIZED by the user's
    /// ThresholdSet. Pure functions over a gated window; missing
    /// crossings are honest NaNs, never borrowed ones.
    /// </summary>
    public static class ThresholdMath
    {
        /// <summary>
        /// 10-90 % rise time over [i0..i1] in seconds; NaN when the window
        /// holds no complete rising edge (the edge began before it).
        /// </summary>
        public static double RiseTime(double[] x, double sampleRateHz, int i0, int i1, ThresholdSet thresholds)
        {
            double low, mid, high;
            Prepare(x, sampleRateHz, i0, i1, thresholds, out low, out mid, out high);
            int search = i0, stepHi, stepLo;
            double tHi, tLo;
            while (FirstRise(x, search, i1, high, out stepHi, out tHi))
            {
                if (LastRise(x, search, stepHi, low, out stepLo, out tLo))
                    return (tHi - tLo) / sampleRateHz;
                // The gate may begin partway through this edge. Search for
                // a later complete edge instead of stopping at the partial.
                search = stepHi;
            }
            return double.NaN;
        }

        /// <summary>
        /// 90-10 % fall time over [i0..i1] in seconds; NaN when the window
        /// holds no complete falling edge.
        /// </summary>
        public static double FallTime(double[] x, double sampleRateHz, int i0, int i1, ThresholdSet thresholds)
        {
            double low, mid, high;
            Prepare(x, sampleRateHz, i0, i1, thresholds, out low, out mid, out high);
            int search = i0, stepLo, stepHi;
            double tLo, tHi;
            while (FirstFall(x, search, i1, low, out stepLo, out tLo))
            {
                if (LastFall(x, search, stepLo, high, out stepHi, out tHi))
                    return (tLo - tHi) / sampleRateHz;
                search = stepLo;
            }
            return double.NaN;
        }

        /// <summary>
        /// Positive (high) pulse width at the middle threshold, in seconds;
        /// NaN when the window holds no complete high pulse.
        /// </summary>
        public static double PositiveWidth(double[] x, double sampleRateHz, int i0, int i1, ThresholdSet thresholds)
        {
            double low, mid, high;
            Prepare(x, sampleRateHz, i0, i1, thresholds, out low, out mid, out high);
            int stepUp;
            double tUp;
            if (!FirstRise(x, i0, i1, mid, out stepUp, out tUp)) return double.NaN;
            int stepDown;
            double tDown;
            // FirstFall searches from its start + 1: pass the crossing
            // step itself so the immediately adjacent edge is not skipped.
            if (!FirstFall(x, stepUp, i1, mid, out stepDown, out tDown)) return double.NaN;
            return (tDown - tUp) / sampleRateHz;
        }

        /// <summary>
        /// Negative (low) pulse width at the middle threshold, in seconds;
        /// NaN when the window holds no complete low pulse.
        /// </summary>
        public static double NegativeWidth(double[] x, double sampleRateHz, int i0, int i1, ThresholdSet thresholds)
        {
            double low, mid, high;
            Prepare(x, sampleRateHz, i0, i1, thresholds, out low, out mid, out high);
            int stepDown, stepUp;
            double tDown, tUp;
            if (!FirstFall(x, i0, i1, mid, out stepDown, out tDown)) return double.NaN;
            if (!FirstRise(x, stepDown, i1, mid, out stepUp, out tUp)) return double.NaN;
            return (tUp - tDown) / sampleRateHz;
        }

        /// <summary>
        /// Duty cycle = positive / (positive + negative) over the first
        /// complete mid-level cycle; NaN when either width is missing.
        /// </summary>
        public static double DutyCycle(double[] x, double sampleRateHz, int i0, int i1, ThresholdSet thresholds)
        {
            double low, mid, high;
            Prepare(x, sampleRateHz, i0, i1, thresholds, out low, out mid, out high);
            int rise, fall, nextRise;
            double tRise, tFall, tNextRise;
            // Duty is one rising-to-rising cycle, not an independently
            // selected high width and a preceding low pulse.
            if (!FirstRise(x, i0, i1, mid, out rise, out tRise)
                || !FirstFall(x, rise, i1, mid, out fall, out tFall)
                || !FirstRise(x, fall, i1, mid, out nextRise, out tNextRise)
                || !(tNextRise > tRise)) return double.NaN;
            return (tFall - tRise) / (tNextRise - tRise);
        }

        // ------------------------------------------------------------------
        // internals — the pinned crossing rules
        // ------------------------------------------------------------------
        private static void Prepare(double[] x, double sampleRateHz, int i0, int i1,
            ThresholdSet thresholds, out double low, out double mid, out double high)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive.");
            }
            if (i0 < 0 || i1 < i0 || i1 >= x.Length)
            {
                throw new ArgumentException("The sample window must satisfy 0 <= i0 <= i1 < "
                    + x.Length.ToString(CultureInfo.InvariantCulture) + ".");
            }
            if (thresholds == null) throw new ArgumentNullException("thresholds");
            double vmin = double.PositiveInfinity;
            double vmax = double.NegativeInfinity;
            for (int i = i0; i <= i1; i++)
            {
                if (double.IsNaN(x[i]) || double.IsInfinity(x[i]))
                {
                    throw new ArgumentException("The window holds a non-finite sample at index "
                        + i.ToString(CultureInfo.InvariantCulture) + ".");
                }
                if (x[i] < vmin) vmin = x[i];
                if (x[i] > vmax) vmax = x[i];
            }
            thresholds.Levels(vmin, vmax, out low, out mid, out high);
        }

        /// <summary>Rising at step i when x[i-1] &lt; L &lt;= x[i] (an at-level sample is HIGH).</summary>
        private static bool FirstRise(double[] x, int i0, int i1, double level, out int step, out double time)
        {
            for (int i = Math.Max(i0 + 1, 1); i <= i1; i++)
            {
                if (x[i - 1] < level && level <= x[i])
                {
                    step = i;
                    time = Interpolated(x, i, level);
                    return true;
                }
            }
            step = -1;
            time = 0.0;
            return false;
        }

        private static bool LastRise(double[] x, int i0, int i1, double level, out int step, out double time)
        {
            step = -1;
            time = 0.0;
            bool found = false;
            for (int i = Math.Max(i0 + 1, 1); i <= i1; i++)
            {
                if (x[i - 1] < level && level <= x[i])
                {
                    step = i;
                    time = Interpolated(x, i, level);
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Falling at step i when x[i-1] &gt;= L &gt; x[i] (an at-level sample is HIGH).</summary>
        private static bool FirstFall(double[] x, int i0, int i1, double level, out int step, out double time)
        {
            for (int i = Math.Max(i0 + 1, 1); i <= i1; i++)
            {
                if (x[i - 1] >= level && level > x[i])
                {
                    step = i;
                    time = Interpolated(x, i, level);
                    return true;
                }
            }
            step = -1;
            time = 0.0;
            return false;
        }

        private static bool LastFall(double[] x, int i0, int i1, double level, out int step, out double time)
        {
            step = -1;
            time = 0.0;
            bool found = false;
            for (int i = Math.Max(i0 + 1, 1); i <= i1; i++)
            {
                if (x[i - 1] >= level && level > x[i])
                {
                    step = i;
                    time = Interpolated(x, i, level);
                    found = true;
                }
            }
            return found;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Interpolated(double[] x, int i, double level)
        {
            double denom = x[i] - x[i - 1];
            // Guard tiny denominator: level is guaranteed between the two samples by the caller,
            // but floating noise can make it near-zero. Clamp to avoid NaN spike.
            if (Math.Abs(denom) < 1e-30) return i - 0.5;
            return (i - 1) + (level - x[i - 1]) / denom;
        }
    }

    // ==================================================================
    // S5 — the waveform histogram
    // ==================================================================
    /// <summary>
    /// One histogram engine, both scope directions: vertical (the sample
    /// distribution) and horizontal (a measurement series such as the
    /// per-cycle periods). Mode, percentile and legacy Mean/StdDev are
    /// computed from bin centers; sample moments use the original values.
    /// </summary>
    public sealed class WaveHistogram
    {
        /// <summary>Number of bins.</summary>
        public int BinCount { get; private set; }

        /// <summary>Count per bin (the last bin includes High).</summary>
        public long[] Counts { get; private set; }

        /// <summary>The span low edge (= min of the values).</summary>
        public double Low { get; private set; }

        /// <summary>The span high edge (= max of the values; always inside the last bin).</summary>
        public double High { get; private set; }

        /// <summary>(High - Low) / BinCount; 0 for a flat signal.</summary>
        public double BinWidth { get; private set; }

        /// <summary>Total count == values.Length, always.</summary>
        public long TotalCount { get; private set; }

        /// <summary>The FIRST bin holding the maximum count (ties keep the lowest bin).</summary>
        public int ModeIndex { get; private set; }

        /// <summary>Count in the mode bin.</summary>
        public long ModeCount { get; private set; }

        /// <summary>Center of the mode bin.</summary>
        public double ModeLevel { get; private set; }

        /// <summary>Bin-center weighted mean.</summary>
        public double Mean { get; private set; }

        /// <summary>Bin-center weighted population standard deviation.</summary>
        public double StdDev { get; private set; }

        /// <summary>Mean of the finite input values, independent of bin count.</summary>
        public double SampleMean { get; private set; }

        /// <summary>Population standard deviation of input values (divide by N),
        /// independent of bin-center quantization and bin count.</summary>
        public double SamplePopulationStdDev { get; private set; }

        private WaveHistogram() { }

        /// <summary>
        /// Build the histogram of values over [min..max] with binCount bins.
        /// Bin k = [low+k*w, low+(k+1)*w) EXCEPT the last bin includes high.
        /// A flat signal is one bar: everything in bin 0, width 0.
        /// </summary>
        public static WaveHistogram Build(double[] values, int binCount)
        {
            if (values == null || values.Length == 0)
                throw new ArgumentException("The histogram needs at least one value.");
            return Build(values, 0, values.Length, binCount);
        }

        /// <summary>Build from a slice values[offset..offset+length-1] without allocating a copy.
        /// Hot path for gated histograms (up to 4M samples on 250ms live timer) — avoids 32 MB slice copy.</summary>
        public static WaveHistogram Build(double[] values, int offset, int length, int binCount)
        {
            if (values == null) throw new ArgumentException("The histogram needs at least one value.");
            if (offset < 0 || length <= 0 || offset + length > values.Length)
                throw new ArgumentException("Histogram slice is outside the array.");
            if (binCount < 2)
            {
                throw new ArgumentException("The histogram needs at least 2 bins (1 bin is not a distribution).");
            }
            double low = double.PositiveInfinity;
            double high = double.NegativeInfinity;
            for (int i = offset; i < offset + length; i++)
            {
                double v = values[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    throw new ArgumentException("Every histogram value must be a finite number (index "
                        + (i - offset).ToString(CultureInfo.InvariantCulture) + ").");
                }
                if (v < low) low = v;
                if (v > high) high = v;
            }
            var histogram = new WaveHistogram();
            histogram.BinCount = binCount;
            histogram.Low = low;
            histogram.High = high;
            bool flat = high <= low;
            double span = flat ? 0.0 : high - low;
            double width = flat ? 0.0 : span / binCount;
            // An infinite span or underflowed bin width cannot describe the
            // requested bins. Refuse instead of assigning values to false bins.
            if (!flat && (double.IsInfinity(span) || width <= 0.0))
                throw new ArgumentException("The histogram range cannot be represented at this bin count.");
            histogram.BinWidth = width;
            histogram.Counts = new long[binCount];
            for (int i = offset; i < offset + length; i++)
            {
                int k;
                if (flat)
                {
                    k = 0;
                }
                else
                {
                    k = (int)Math.Floor((values[i] - low) / histogram.BinWidth);
                    if (k > binCount - 1) k = binCount - 1;
                    if (k < 0) k = 0;
                }
                histogram.Counts[k]++;
            }
            long total = 0;
            for (int k = 0; k < binCount; k++)
            {
                total += histogram.Counts[k];
                if (histogram.Counts[k] > histogram.ModeCount)
                {
                    histogram.ModeCount = histogram.Counts[k];
                    histogram.ModeIndex = k;
                }
            }
            histogram.TotalCount = total;
            histogram.ModeLevel = low + (histogram.ModeIndex + 0.5) * histogram.BinWidth;
            if (flat)
            {
                histogram.Mean = histogram.SampleMean = low;
                histogram.StdDev = histogram.SamplePopulationStdDev = 0.0;
                return histogram;
            }

            // Work in [0,1] relative to low/span: this avoids overflowing
            // weighted sums at large DC offsets and preserves small spreads.
            double binMean = 0.0;
            for (int k = 0; k < binCount; k++)
                binMean += ((k + 0.5) / binCount) * histogram.Counts[k];
            binMean /= total;
            double binVariance = 0.0;
            for (int k = 0; k < binCount; k++)
            {
                double d = (k + 0.5) / binCount - binMean;
                binVariance += histogram.Counts[k] * d * d;
            }
            histogram.Mean = low + binMean * span;
            histogram.StdDev = Math.Sqrt(binVariance / total) * span;

            double sampleMean = 0.0, sampleM2 = 0.0;
            for (int i = offset, w = 0; i < offset + length; i++, w++)
            {
                double normalized = (values[i] - low) / span;
                double delta = normalized - sampleMean;
                sampleMean += delta / (w + 1);
                sampleM2 += delta * (normalized - sampleMean);
            }
            histogram.SampleMean = low + sampleMean * span;
            histogram.SamplePopulationStdDev = Math.Sqrt(Math.Max(0.0, sampleM2 / total)) * span;
            return histogram;
        }

        /// <summary>
        /// Nearest-rank percentile over the bins: the center of the first bin
        /// where the cumulative count reaches ceil(p * TotalCount).
        /// </summary>
        public double PercentileLevel(double p)
        {
            if (double.IsNaN(p) || p <= 0 || p > 1)
            {
                throw new ArgumentException("The percentile must be inside (0, 1].");
            }
            long rank = (long)Math.Ceiling(p * TotalCount);
            long seen = 0;
            for (int k = 0; k < BinCount; k++)
            {
                seen += Counts[k];
                if (seen >= rank)
                {
                    return Low + (k + 0.5) * BinWidth;
                }
            }
            return High;
        }

        /// <summary>The median level (nearest-rank over the bins).</summary>
        public double MedianLevel
        {
            get { return PercentileLevel(0.5); }
        }
    }

    // ==================================================================
    // S6 — the measurement log + alarms feed
    // ==================================================================
    /// <summary>One logged measurement.</summary>
    public sealed class MeasurementLogEntry
    {
        /// <summary>Zero-based insertion index.</summary>
        public int Index;

        /// <summary>Timestamp in seconds, as supplied by the caller.
        /// Measurement Suite supplies elapsed time since opening that window,
        /// at log delivery; it is not a sample or capture timestamp.</summary>
        public double TimeSeconds;

        /// <summary>The measurement label (kept verbatim; CSV-quoted on export).</summary>
        public string Label;

        /// <summary>The measured value.</summary>
        public double Value;

        /// <summary>Lower limit; null = unlimited.</summary>
        public double? MinLimit;

        /// <summary>Upper limit; null = unlimited.</summary>
        public double? MaxLimit;

        /// <summary>True when inside the (boundary-inclusive) limits.</summary>
        public bool InLimits;
    }

    /// <summary>
    /// Measurement logging with limits: the entries, the alarms feed
    /// (out-of-limits, in order) and the CSV file format.
    /// </summary>
    public sealed class MeasurementLog
    {
        private readonly List<MeasurementLogEntry> _entries = new List<MeasurementLogEntry>();

        /// <summary>Every logged entry, in order.</summary>
        public IList<MeasurementLogEntry> Entries
        {
            get { return _entries; }
        }

        /// <summary>
        /// Log one measurement. The limit rule is the AddMeasurement rule and
        /// the boundary is INCLUSIVE: value >= min &amp;&amp; value &lt;= max.
        /// </summary>
        public MeasurementLogEntry Add(double timeSeconds, string label, double value,
            double? minLimit, double? maxLimit)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                throw new ArgumentException("The measurement label must not be blank.");
            }
            if (double.IsNaN(value) || double.IsInfinity(value) || double.IsNaN(timeSeconds) || double.IsInfinity(timeSeconds))
            {
                throw new ArgumentException("The time and value must be finite numbers.");
            }
            bool inLimits = (minLimit == null || value >= minLimit.Value)
                         && (maxLimit == null || value <= maxLimit.Value);
            var entry = new MeasurementLogEntry
            {
                Index = _entries.Count,
                TimeSeconds = timeSeconds,
                Label = label,
                Value = value,
                MinLimit = minLimit,
                MaxLimit = maxLimit,
                InLimits = inLimits
            };
            _entries.Add(entry);
            return entry;
        }

        /// <summary>The alarms feed: every out-of-limits entry, in order.</summary>
        public List<MeasurementLogEntry> Alarms()
        {
            var alarms = new List<MeasurementLogEntry>();
            for (int i = 0; i < _entries.Count; i++)
            {
                if (!_entries[i].InLimits) alarms.Add(_entries[i]);
            }
            return alarms;
        }

        /// <summary>
        /// The CSV file format:
        /// index,time_s,label,value,min_limit,max_limit,verdict — invariant
        /// round-trip invariant numbers, empty fields for unlimited limits,
        /// OK/ALARM verdict, labels quoted when they hold comma/quote/newline.
        /// </summary>
        public string ToCsv()
        {
            var builder = new StringBuilder();
            builder.Append("index,time_s,label,value,min_limit,max_limit,verdict\n");
            for (int i = 0; i < _entries.Count; i++)
            {
                MeasurementLogEntry e = _entries[i];
                builder.Append(e.Index.ToString(CultureInfo.InvariantCulture));
                builder.Append(',');
                builder.Append(FormatNumber(e.TimeSeconds));
                builder.Append(',');
                builder.Append(CsvField(e.Label));
                builder.Append(',');
                builder.Append(FormatNumber(e.Value));
                builder.Append(',');
                builder.Append(e.MinLimit == null ? "" : FormatNumber(e.MinLimit.Value));
                builder.Append(',');
                builder.Append(e.MaxLimit == null ? "" : FormatNumber(e.MaxLimit.Value));
                builder.Append(',');
                builder.Append(e.InLimits ? "OK" : "ALARM");
                builder.Append('\n');
            }
            return builder.ToString();
        }

        private static string FormatNumber(double value)
        {
            // G17 is round-trip-safe even on older .NET Framework runtimes,
            // where the legacy R formatter can fail for some doubles.
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static string CsvField(string label)
        {
            if (label.IndexOf(',') >= 0 || label.IndexOf('"') >= 0 || label.IndexOf('\n') >= 0)
            {
                return "\"" + label.Replace("\"", "\"\"") + "\"";
            }
            return label;
        }
    }

    // ==================================================================
    // the deterministic demo — the alternating-period trapezoid train
    // ==================================================================
    /// <summary>
    /// The measurement demo: a trapezoid train with 10-sample linear ramps
    /// (0.0..0.9 up, 1.0..0.1 down) whose period alternates 48/64 samples —
    /// the switching-regulator jitter the horizontal histogram exposes.
    /// </summary>
    public static class MeasurementDemo
    {
        /// <summary>The short period, in samples.</summary>
        public const int ShortPeriod = 48;

        /// <summary>The long period, in samples.</summary>
        public const int LongPeriod = 64;

        /// <summary>The ramp length, in samples (rise/fall = 8 samples at 10/90).</summary>
        public const int RampSamples = 10;

        /// <summary>Minimum depth: two complete cycles (48 + 64).</summary>
        public const int MinimumDepth = 112;

        /// <summary>Generate depth samples at sampleRateHz.</summary>
        public static double[] Generate(double sampleRateHz, int depth)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive.");
            }
            if (depth < MinimumDepth)
            {
                throw new ArgumentException("The demo needs at least " + MinimumDepth
                    + " samples (two complete cycles).");
            }
            var samples = new double[depth];
            int cycle = 0;
            int pos = 0;
            for (int i = 0; i < depth; i++)
            {
                int period = (cycle % 2 == 0) ? ShortPeriod : LongPeriod;
                if (pos < RampSamples)
                {
                    samples[i] = pos / 10.0;                 // rising ramp 0.0 .. 0.9
                }
                else if (pos <= period - RampSamples - 1)
                {
                    samples[i] = 1.0;                        // high plateau
                }
                else
                {
                    samples[i] = (period - pos) / 10.0;      // falling ramp 1.0 .. 0.1
                }
                pos++;
                if (pos >= period)
                {
                    pos = 0;
                    cycle++;
                }
            }
            return samples;
        }
    }

    /// <summary>
    /// S7 (R191, the R190b scan's gap A2 narrowed): the MEASUREMENT
    /// TREND — the per-cycle measurement value against the cycle
    /// index, the view every big brand ships alongside its histograms
    /// (Tek's "trend plots", LeCroy's Tracks) and the piece our S5
    /// histograms lacked. Values come from DeepMeasure's per-cycle
    /// rows; null and non-finite values (duty/rise/fall are honestly
    /// nullable) are SKIPPED and counted, never invented — and the
    /// kept CycleIndices remember where the holes were, so the plot
    /// shows the gaps. Stats over the kept values use the POPULATION
    /// standard deviation. Contract pinned in mirror_r191.py (T pins).
    /// </summary>
    public sealed class TrendSeries
    {
        /// <summary>The kept values, in cycle order.</summary>
        public double[] Values;
        /// <summary>The ORIGINAL cycle index of each kept value
        /// (skips leave holes — the plot shows where they were).</summary>
        public int[] CycleIndices;
        /// <summary>How many cycles were skipped (null or non-finite).</summary>
        public int SkippedCount;
        public int Count;
        public double Min;
        public double Max;
        public double Mean;
        public double StdDev;

        /// <summary>The metric catalogue (the DeepCycle fields).</summary>
        public static readonly string[] Metrics = { "period", "frequency",
            "duty", "rise", "fall", "vpp", "mean", "rms" };

        /// <summary>Build the trend. Throws ArgumentException with the
        /// contract message on refusal — never an invented value.</summary>
        public static TrendSeries Build(IList<DeepCycle> cycles, string metric)
        {
            if (cycles == null || cycles.Count == 0)
                throw new ArgumentException("The cycle list is empty.");
            if (!IsValidMetric(metric))
                throw new ArgumentException("Unknown metric '" + (metric ?? "")
                    + "' - period, frequency, duty, rise, fall, vpp, mean or rms.");
            // Pre-allocate exact capacity to avoid List growth; single allocation per call
            // is the live-trend hot path (up to ~500k cycles at 1M samples / 2-sample period).
            int n = cycles.Count;
            var tmpVals = new double[n];
            var tmpIdx = new int[n];
            int kept = 0;
            for (int i = 0; i < n; i++)
            {
                double? raw = MetricOf(cycles[i], metric);
                if (raw == null || double.IsNaN(raw.Value) || double.IsInfinity(raw.Value))
                    continue;
                tmpVals[kept] = raw.Value;
                tmpIdx[kept] = i;
                kept++;
            }
            if (kept == 0)
                throw new ArgumentException("No cycle has a finite '" + metric + "' value - the trend is empty.");
            var values = new double[kept];
            var indices = new int[kept];
            Array.Copy(tmpVals, 0, values, 0, kept);
            Array.Copy(tmpIdx, 0, indices, 0, kept);
            // Single-pass Welford for mean/variance + min/max (population σ, same as before)
            double min = values[0], max = values[0];
            double mean = 0.0, m2 = 0.0;
            for (int i = 0; i < kept; i++)
            {
                double v = values[i];
                if (v < min) min = v;
                if (v > max) max = v;
                double delta = v - mean;
                mean += delta / (i + 1);
                m2 += delta * (v - mean);
            }
            double variance = kept > 0 ? m2 / kept : 0.0;
            return new TrendSeries
            {
                Values = values,
                CycleIndices = indices,
                SkippedCount = n - kept,
                Count = kept,
                Min = min,
                Max = max,
                Mean = mean,
                StdDev = Math.Sqrt(Math.Max(0.0, variance))
            };
        }

        private static bool IsValidMetric(string metric)
        {
            for (int i = 0; i < Metrics.Length; i++)
            {
                if (Metrics[i] == metric) return true;
            }
            return false;
        }

        private static double? MetricOf(DeepCycle cycle, string metric)
        {
            switch (metric)
            {
                case "period": return cycle.PeriodSeconds;
                case "frequency": return cycle.FrequencyHz;
                case "duty": return cycle.Duty;
                case "rise": return cycle.RiseSeconds;
                case "fall": return cycle.FallSeconds;
                case "vpp": return cycle.Vpp;
                case "mean": return cycle.Mean;
                case "rms": return cycle.Rms;
                default: return null;
            }
        }
    }
}
