// =====================================================================
// ENF OcsFFT — Core / Signals / JitterAnalysis.cs
// ---------------------------------------------------------------------
// R183 (S8, the parked tail's second row): the EYE DIAGRAM and the TIE
// (Time Interval Error) jitter analysis — the serial-signal-integrity
// pair, the software half (the eye is rendered from a capture; a real
// jitter receiver is a hardware-epoch item).
//
// Mirror-pinned BEFORE this C# (mirror_r183.py, 10/10) — and the mirror
// caught three DESIGN bugs before any C# existed: (1) the first TIE
// draft mixed SAMPLE indices into phase math stated in SECONDS (every
// time in this file is seconds); (2) the eye width is CYCLIC — the eye's
// open middle wraps across the phase boundary, so the open run is
// measured on the column CIRCLE; (3) validation precedes every division.
//
// The pins are structural / self-consistent / range-based where the
// math crosses libm (cos/log/atan2 are not guaranteed bit-identical
// across runtimes — never pin what IEEE doesn't promise); exact only on
// clean signals (no transcendental calls at all).
//
//   * JitterDemo.Generate — a deterministic PRBS NRZ waveform (LCG bits)
//     with per-transition Gaussian jitter (Box-Muller from the same LCG)
//     and a linear slew. The demo fixture AND the eye window's demo
//     source. Levels ±0.5 V.
//   * EyeDiagram.Build — the UI-sliced persistence histogram
//     (voltBins rows x timeBins columns, ready for the heatmap's
//     SetData), the eye HEIGHT (the largest empty volt run at the centre
//     column) and the CYCLIC eye WIDTH at the threshold's row. Samples
//     outside [vMin, vMax] are dropped and counted (never faked into
//     the edge bins).
//   * TieAnalysis.Analyze — every threshold crossing with LINEAR
//     sub-sample interpolation; the ideal clock grid fitted by the
//     CIRCULAR MEAN of the edge phases (absorbs any constant offset —
//     the interpolation half-sample included); TIE = edge time − its
//     fitted grid slot; RMS / peak-peak / min / max.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The deterministic jitter demo: PRBS NRZ ±0.5 V with
    /// Gaussian edge jitter and a linear slew.</summary>
    public static class JitterDemo
    {
        private const double Amplitude = 0.5;

        /// <summary>Generate bitCount bits of NRZ at fs. jitterRmsSeconds
        /// is the per-transition Gaussian sigma; slewFraction is the
        /// transition ramp as a fraction of the unit interval.</summary>
        public static double[] Generate(double fs, double bitRateHz, int bitCount,
            int seed, double jitterRmsSeconds, double slewFraction)
        {
            NumericGuard.PositiveFinite(fs, "fs");   // GPT-F10: NaN slipped past every clause of the compound check
            NumericGuard.PositiveFinite(bitRateHz, "bitRateHz");
            if (fs <= 0 || bitRateHz <= 0 || bitCount <= 0)
            {
                throw new ArgumentOutOfRangeException("fs",
                    "The rates and the bit count must be > 0.");
            }
            double ui = 1.0 / bitRateHz;
            double n = ui * fs;
            if (n < 4)
            {
                throw new ArgumentException("The unit interval needs at least 4 "
                    + "samples at this rate; prefer a higher sample rate or a "
                    + "lower bit rate.");
            }
            // Check before conversion and before allocating the transition arrays.
            // This API returns one managed array; it is not a streaming source.
            double requestedSamples = bitCount * n;
            if (double.IsNaN(requestedSamples) || double.IsInfinity(requestedSamples)
                || requestedSamples > 0x7FEFFFFF)
                throw new ArgumentOutOfRangeException("bitCount", "The requested demo waveform exceeds the managed array limit.");
            if (jitterRmsSeconds < 0 || double.IsNaN(jitterRmsSeconds)
                || double.IsInfinity(jitterRmsSeconds))
            {
                throw new ArgumentOutOfRangeException("jitterRmsSeconds",
                    "The jitter RMS must be >= 0 and finite.");
            }
            if (slewFraction < 0 || slewFraction >= 1)
            {
                throw new ArgumentOutOfRangeException("slewFraction",
                    "The slew fraction must be in [0, 1).");
            }

            uint state = unchecked((uint)seed);
            if (state == 0) state = 0x454E46;

            // the bits (LCG, top bit of the middle byte)
            var levels = new double[bitCount];
            for (int k = 0; k < bitCount; k++)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                levels[k] = (state >> 16 & 1) == 1 ? Amplitude : -Amplitude;
            }

            // the transitions: start sample (float), from, to — one Gaussian
            // draw (Box-Muller) per transition, alternating the spare
            double slew = slewFraction * n;
            int estimate = bitCount / 2 + 4;
            var starts = new double[estimate];
            var from = new double[estimate];
            var to = new double[estimate];
            int count = 0;
            double pending = double.NaN;
            for (int k = 1; k < bitCount; k++)
            {
                if (levels[k] == levels[k - 1]) continue;
                if (double.IsNaN(pending))
                {
                    double u1 = 0;
                    do
                    {
                        state = unchecked(state * 1664525u + 1013904223u);
                        u1 = (state >> 8) / 16777216.0;
                    } while (u1 <= 0);
                    state = unchecked(state * 1664525u + 1013904223u);
                    double u2 = (state >> 8) / 16777216.0;
                    pending = Math.Sqrt(-2.0 * Math.Log(u1))
                        * Math.Cos(2.0 * Math.PI * u2);
                }
                double g = pending;
                pending = double.NaN;
                if (count == starts.Length)
                {
                    Array.Resize(ref starts, starts.Length * 2);
                    Array.Resize(ref from, from.Length * 2);
                    Array.Resize(ref to, to.Length * 2);
                }
                starts[count] = k * n + g * jitterRmsSeconds * fs;
                from[count] = levels[k - 1];
                to[count] = levels[k];
                count++;
            }

            // render: one pass, the active transition is the last that started
            int total = (int)Math.Round(bitCount * n);
            var samples = new double[total];
            int ti = 0;
            for (int i = 0; i < total; i++)
            {
                while (ti < count && starts[ti] <= i) ti++;
                if (ti == 0)
                {
                    samples[i] = levels[0];
                    continue;
                }
                double s = starts[ti - 1];
                if (slew <= 0 || i >= s + slew)
                {
                    samples[i] = to[ti - 1];
                }
                else
                {
                    samples[i] = from[ti - 1] + (to[ti - 1] - from[ti - 1])
                        * ((i - s) / slew);
                }
            }
            return samples;
        }
    }

    /// <summary>The eye-diagram histogram and its opening metrics.</summary>
    public sealed class EyeResult
    {
        /// <summary>Hit counts, [voltBin, timeBin] (the heatmap's z).</summary>
        public long[,] Histogram;
        /// <summary>The eye height in V (the largest empty volt run at the
        /// centre column; NaN when there is insufficient evidence at the centre).</summary>
        public double EyeHeightV = double.NaN;
        /// <summary>The CYCLIC eye width in seconds (the largest empty
        /// column run at the threshold row, including interpolated crossings;
        /// NaN when there is insufficient evidence of an opening).</summary>
        public double EyeWidthSeconds = double.NaN;
        /// <summary>Samples placed into the histogram.</summary>
        public long Placed;
        /// <summary>Non-finite or outside-range samples — dropped, never faked.</summary>
        public long Dropped;
    }

    /// <summary>Eye-diagram construction from a captured waveform.</summary>
    public static class EyeDiagram
    {
        /// <summary>Slice the waveform into unit intervals at the given
        /// phase and build the persistence histogram plus the opening
        /// metrics. thresholdV selects the width row.</summary>
        public static EyeResult Build(double[] samples, double fs, double bitRateHz,
            double phaseSeconds, double thresholdV, int timeBins, int voltBins,
            double vMin, double vMax)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(fs, "fs");   // GPT-F10: NaN slipped past every clause of the compound check
            NumericGuard.PositiveFinite(bitRateHz, "bitRateHz");
            if (fs <= 0 || bitRateHz <= 0)
            {
                throw new ArgumentOutOfRangeException("fs",
                    "The rates must be > 0.");
            }
            double ui = 1.0 / bitRateHz;
            if (ui * fs < 4)
            {
                throw new ArgumentException("The unit interval needs at least 4 "
                    + "samples at this rate.");
            }
            if (timeBins < 8 || voltBins < 8)
            {
                throw new ArgumentOutOfRangeException("timeBins",
                    "The eye histogram needs at least 8 bins per axis.");
            }
            if (double.IsNaN(phaseSeconds) || double.IsInfinity(phaseSeconds)
                || double.IsNaN(thresholdV) || double.IsInfinity(thresholdV)
                || double.IsNaN(vMin) || double.IsInfinity(vMin)
                || double.IsNaN(vMax) || double.IsInfinity(vMax)
                || double.IsInfinity(vMax - vMin))
                throw new ArgumentException("The eye phase, threshold and voltage range must be finite.");
            if (vMax <= vMin)
                throw new ArgumentOutOfRangeException("vMax", "vMax must be greater than vMin.");
            if (thresholdV < vMin || thresholdV > vMax)
                throw new ArgumentException("The eye threshold must be inside the histogram voltage range.");

            var result = new EyeResult
            {
                Histogram = new long[voltBins, timeBins]
            };
            double span = vMax - vMin;
            // Width must account for observed crossings between samples,
            // even when neither endpoint falls in the threshold row.
            var crossingColumns = new bool[timeBins];
            bool belowThreshold = false, aboveThreshold = false;
            for (int i = 0; i < samples.Length; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v) || v < vMin || v > vMax)
                {
                    result.Dropped++;
                    continue;
                }
                if (i > 0)
                {
                    double previous = samples[i - 1];
                    if (!double.IsNaN(previous) && !double.IsInfinity(previous)
                        && previous >= vMin && previous <= vMax
                        && ((previous < thresholdV && v >= thresholdV)
                            || (previous >= thresholdV && v < thresholdV)))
                    {
                        double fraction = (thresholdV - previous) / (v - previous);
                        double crossingTime = ((i - 1) + fraction) / fs - phaseSeconds;
                        double crossingPhase = crossingTime % ui;
                        if (crossingPhase < 0) crossingPhase += ui;
                        int crossingCol = (int)(crossingPhase / ui * timeBins);
                        if (crossingCol >= timeBins) crossingCol = timeBins - 1;
                        crossingColumns[crossingCol] = true;
                    }
                }
                double t = (i / fs - phaseSeconds) % ui;
                if (t < 0) t += ui;
                int col = (int)(t / ui * timeBins);
                if (col >= timeBins) col = timeBins - 1;
                int row = (int)((v - vMin) / span * voltBins);
                if (row >= voltBins) row = voltBins - 1;
                result.Histogram[row, col]++;
                result.Placed++;
                if (v < thresholdV) belowThreshold = true;
                else if (v > thresholdV) aboveThreshold = true;
            }

            // the eye HEIGHT: the centre column's largest empty volt run
            // between the outermost occupied rows
            int centre = timeBins / 2;
            int first = -1, last = -1;
            for (int r = 0; r < voltBins; r++)
            {
                if (result.Histogram[r, centre] > 0)
                {
                    if (first < 0) first = r;
                    last = r;
                }
            }
            if (first >= 0 && first != last)
            {
                int run = 0, best = 0;
                for (int r = first; r <= last; r++)
                {
                    run = result.Histogram[r, centre] == 0 ? run + 1 : 0;
                    if (run > best) best = run;
                }
                result.EyeHeightV = best * span / voltBins;
            }

            // A blank histogram or a one-level trace is not evidence of a
            // full eye. Leave both dimensions unavailable without two rails.
            if (!belowThreshold || !aboveThreshold)
            {
                result.EyeHeightV = double.NaN;
                return result;
            }

            // the eye WIDTH: CYCLIC (the open middle wraps across the phase
            // boundary) - the largest empty column run at the threshold row
            int row2 = (int)((thresholdV - vMin) / span * voltBins);
            if (row2 < 0) row2 = 0;
            if (row2 >= voltBins) row2 = voltBins - 1;
            int occupied = 0;
            for (int c = 0; c < timeBins; c++)
            {
                if (result.Histogram[row2, c] > 0 || crossingColumns[c]) occupied++;
            }
            if (occupied == 0)
            {
                // Two rails without any observed threshold crossing do not
                // establish that the entire unit interval is open.
                result.EyeWidthSeconds = double.NaN;
            }
            else
            {
                // walk the column CIRCLE once: the gap after each occupied
                // column up to the next occupied column
                int best = 0;
                for (int c = 0; c < timeBins; c++)
                {
                    if (result.Histogram[row2, c] > 0 || crossingColumns[c]) continue;
                    int run = 0;
                    for (int d = 0; d < timeBins; d++)
                    {
                        int cc = (c + d) % timeBins;
                        if (result.Histogram[row2, cc] > 0 || crossingColumns[cc]) break;
                        run++;
                    }
                    if (run > best) best = run;
                }
                result.EyeWidthSeconds = best * ui / timeBins;
            }
            return result;
        }
    }

    /// <summary>The TIE (Time Interval Error) report.</summary>
    public sealed class TieReport
    {
        /// <summary>Signed per-edge errors, seconds (edge time − fitted
        /// ideal slot).</summary>
        public double[] TieSeconds = new double[0];
        /// <summary>Fitted ideal time of each corresponding edge, seconds.</summary>
        public double[] IdealEdgeTimesSeconds = new double[0];
        /// <summary>1-sigma jitter of the edges.</summary>
        public double RmsSeconds = double.NaN;
        /// <summary>max − min.</summary>
        public double PeakToPeakSeconds = double.NaN;
        public double MinSeconds = double.NaN;
        public double MaxSeconds = double.NaN;
        /// <summary>Edges the report is built from.</summary>
        public int EdgeCount;

        // -----------------------------------------------------------------
        // R668 (MM-03): THE FLOOR UNDER THE JITTER.
        //
        // A threshold crossing is located by linear interpolation between
        // two samples. That location inherits the VERTICAL noise of those
        // samples, divided by how fast the waveform was moving through the
        // threshold:
        //
        //       sigma_t  =  sigma_v / (dv/dt)
        //
        // which is the oldest identity in jitter measurement and the one
        // this report did not carry. Without it, RmsSeconds is reported
        // the same way whether the edges really move or the volts merely
        // wobble: 1 mV rms of noise on an edge slewing 1 V/us IS 1 ns of
        // apparent jitter, every time, on a perfectly clean clock.
        //
        // Two floors are reported because there are two of them:
        //   * NoiseFloorSeconds  — sigma_v / slew, MEASURED here from the
        //     residual off-edge noise and the observed slew at the
        //     crossings. THIS is the floor;
        //   * QuantizationFloorSeconds — 1/(fs*sqrt(12)), reported for
        //     scale only. It is what the floor WOULD be if crossings
        //     were rounded to the grid; this analyser interpolates, and
        //     the mirror measures the interpolated result at 4000x
        //     under it, so adding it in would withhold real readings.
        // TrueRmsSeconds is what is left of the reading after the floor
        // is removed:
        //     sqrt(max(0, rms^2 - floor^2))
        // — never negative, and exactly zero when the reading is at or
        // below its own floor, which is the honest answer there.
        // -----------------------------------------------------------------

        /// <summary>Measured vertical noise at the crossings, volts rms.
        /// NaN when it could not be measured.</summary>
        public double EdgeNoiseVoltsRms = double.NaN;
        /// <summary>Median observed slew through the threshold, V/s.</summary>
        public double SlewVoltsPerSecond = double.NaN;
        /// <summary>sigma_v / slew — the part of the reading that is
        /// vertical noise wearing a time unit.</summary>
        public double NoiseFloorSeconds = double.NaN;
        /// <summary>1/(fs*sqrt(12)) — the sample grid's own contribution,
        /// present on a noiseless signal.</summary>
        public double QuantizationFloorSeconds = double.NaN;
        /// <summary>The two floors in quadrature.</summary>
        public double FloorSeconds = double.NaN;
        /// <summary>RmsSeconds with the floor removed in quadrature;
        /// zero when the reading does not clear its floor.</summary>
        public double TrueRmsSeconds = double.NaN;
        /// <summary>False when RmsSeconds does not exceed FloorSeconds —
        /// the reading is the instrument, not the signal.</summary>
        public bool ExceedsFloor;

        /// <summary>R668 (MM-03): the TIE histogram the row asks for.
        /// Counts per bin over [Min, Max]; empty when there are no
        /// edges. A bimodal shape here is deterministic jitter and a
        /// single-sigma number cannot show it.</summary>
        public long[] HistogramCounts = new long[0];
        /// <summary>Left edge of histogram bin 0, seconds.</summary>
        public double HistogramStartSeconds = double.NaN;
        /// <summary>Width of one histogram bin, seconds.</summary>
        public double HistogramBinSeconds = double.NaN;
    }

    /// <summary>TIE jitter analysis against a nominal bit rate.</summary>
    public static class TieAnalysis
    {
        /// <summary>Analyze every threshold crossing: linear sub-sample
        /// interpolation, the ideal clock fitted by the circular mean of
        /// the edge phases, TIE per edge + the stats. All times in
        /// SECONDS (the mirror's first draft mixed sample indices into
        /// the phase math — the discipline caught it).</summary>
        public static TieReport Analyze(double[] samples, double fs,
            double bitRateHz, double thresholdV)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(fs, "fs");   // GPT-F10: NaN slipped past every clause of the compound check
            NumericGuard.PositiveFinite(bitRateHz, "bitRateHz");
            if (fs <= 0 || bitRateHz <= 0)
            {
                throw new ArgumentOutOfRangeException("fs",
                    "The rates must be > 0.");
            }
            double ui = 1.0 / bitRateHz;
            if (ui * fs < 4)
            {
                throw new ArgumentException("The unit interval needs at least 4 "
                    + "samples at this rate.");
            }
            if (double.IsNaN(thresholdV) || double.IsInfinity(thresholdV))
            {
                throw new ArgumentException("The threshold must be finite.");
            }

            var report = new TieReport();
            var edges = new System.Collections.Generic.List<double>();
            // R668 (MM-03): the slew through each crossing, kept so the
            // floor can be computed from what this record actually did
            // rather than from a datasheet number nobody entered.
            var slews = new System.Collections.Generic.List<double>();
            for (int i = 1; i < samples.Length; i++)
            {
                double a = samples[i - 1], b = samples[i];
                if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b)) continue;
                if ((a < thresholdV && b >= thresholdV)
                    || (a >= thresholdV && b < thresholdV))
                {
                    edges.Add((i - 1) + (thresholdV - a) / (b - a));  // samples
                    slews.Add(Math.Abs(b - a) * fs);                   // V/s
                }
            }
            report.EdgeCount = edges.Count;
            // Fitting the clock to a single edge makes its TIE identically
            // zero by construction; it is not a jitter measurement.
            if (edges.Count < 2) return report;

            // the circular mean of the edge PHASES (seconds throughout)
            double ss = 0, sc = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                double ang = 2.0 * Math.PI * (edges[i] / fs) / ui;
                ss += Math.Sin(ang);
                sc += Math.Cos(ang);
            }
            double phi = Math.Atan2(ss, sc) / (2.0 * Math.PI) * ui;

            var tie = new double[edges.Count];
            var idealTimes = new double[edges.Count];
            double min = double.MaxValue, max = double.MinValue, sumSq = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                double t = edges[i] / fs;
                double k = Math.Round((t - phi) / ui);
                idealTimes[i] = phi + k * ui;
                tie[i] = t - idealTimes[i];
                if (tie[i] < min) min = tie[i];
                if (tie[i] > max) max = tie[i];
                sumSq += tie[i] * tie[i];
            }
            report.TieSeconds = tie;
            report.IdealEdgeTimesSeconds = idealTimes;
            report.MinSeconds = min;
            report.MaxSeconds = max;
            report.PeakToPeakSeconds = max - min;
            report.RmsSeconds = Math.Sqrt(sumSq / tie.Length);

            // ---- R668 (MM-03): the floor, and the histogram ----------
            // THE GRID TERM, AND WHY IT IS NOT THE FLOOR. The obvious
            // candidate for a sampling floor is T/sqrt(12) = the rms of
            // a uniform error over one sample period — 289 ps at
            // 1 GS/s. It is reported here for scale and it is NOT part
            // of the floor, because this analyser does not round to the
            // grid: it interpolates linearly between the two samples
            // that straddle the threshold, and linear interpolation on
            // a straight edge is EXACT. The mirror measures it: a
            // noiseless trapezoid at 1 GS/s reads a TIE rms of
            // 1e-15 s, four thousand times under T/sqrt(12). A floor
            // that the instrument beats by 4000x is not a floor, and
            // quoting it would withhold every real measurement under
            // it.
            report.QuantizationFloorSeconds = 1.0 / (fs * Math.Sqrt(12.0));

            // The slew: the MEDIAN of the per-crossing slews, not the
            // mean. One glitch through the threshold contributes a wild
            // slew and would drag a mean down (a small slew inflates the
            // floor), hiding real jitter behind a floor that no edge
            // actually had. R667 learned the same lesson on MM-09's edge
            // ring and the reason is identical.
            if (slews.Count > 0)
            {
                var sorted = slews.ToArray();
                Array.Sort(sorted);
                double med = (sorted.Length % 2 == 1)
                    ? sorted[sorted.Length / 2]
                    : 0.5 * (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]);
                if (med > 0.0 && !double.IsInfinity(med)) report.SlewVoltsPerSecond = med;
            }

            // The vertical noise: measured where the waveform is NOT
            // crossing, so the signal's own shape does not count as
            // noise. The local second difference p - 2c + q removes any
            // straight line exactly, so on the flat and the ramped parts
            // of a trapezoid it is pure noise; only the CORNERS carry
            // real curvature.
            //
            // Which is why the estimator is the MEDIAN of |d2| and not
            // its rms: a record has two corners per edge and thousands
            // of flat samples, so the median never sees them, while an
            // rms would let the kinks set the noise level and inflate
            // the floor until it swallowed the measurement. (The first
            // draft of this code used the rms and read 117 mV of "noise"
            // on a 1 mV record — the corners, nothing else.)
            //
            // The scale factors: for independent Gaussian samples of
            // sigma, d2 has variance 6*sigma^2, and the median of a
            // half-normal is 0.6745 of its sigma. So
            //     sigma_v = median(|d2|) / (0.6745 * sqrt(6)).
            var flat = new System.Collections.Generic.List<double>();
            for (int i = 1; i + 1 < samples.Length; i++)
            {
                double p = samples[i - 1], c = samples[i], q = samples[i + 1];
                bool below = p < thresholdV && c < thresholdV && q < thresholdV;
                bool above = p >= thresholdV && c >= thresholdV && q >= thresholdV;
                if (!below && !above) continue;      // a crossing lives here
                double d2 = p - 2.0 * c + q;
                if (double.IsNaN(d2) || double.IsInfinity(d2)) continue;
                flat.Add(Math.Abs(d2));
            }
            if (flat.Count > 0)
            {
                var fs2 = flat.ToArray();
                Array.Sort(fs2);
                double medAbs = (fs2.Length % 2 == 1)
                    ? fs2[fs2.Length / 2]
                    : 0.5 * (fs2[fs2.Length / 2 - 1] + fs2[fs2.Length / 2]);
                report.EdgeNoiseVoltsRms = medAbs / (0.6744897501960817 * Math.Sqrt(6.0));
            }

            if (!double.IsNaN(report.EdgeNoiseVoltsRms)
                && !double.IsNaN(report.SlewVoltsPerSecond)
                && report.SlewVoltsPerSecond > 0.0)
            {
                report.NoiseFloorSeconds = report.EdgeNoiseVoltsRms / report.SlewVoltsPerSecond;
            }

            // The floor is the noise term alone. See the paragraph above
            // for why the grid term is reported beside it rather than
            // added into it.
            report.FloorSeconds = report.NoiseFloorSeconds;
            if (!double.IsNaN(report.FloorSeconds) && !double.IsInfinity(report.FloorSeconds))
            {
                report.ExceedsFloor = report.RmsSeconds > report.FloorSeconds;
                double excess = report.RmsSeconds * report.RmsSeconds
                    - report.FloorSeconds * report.FloorSeconds;
                report.TrueRmsSeconds = excess > 0.0 ? Math.Sqrt(excess) : 0.0;
            }

            // The histogram. 64 bins over the observed span, or one bin
            // when every edge landed on the same TIE (a synthetic record
            // does that, and a degenerate span must not divide by zero).
            int bins = 64;
            double span = report.PeakToPeakSeconds;
            if (!(span > 0.0) || double.IsInfinity(span))
            {
                report.HistogramCounts = new long[] { tie.Length };
                report.HistogramStartSeconds = min;
                report.HistogramBinSeconds = 0.0;
            }
            else
            {
                var counts = new long[bins];
                double width = span / bins;
                for (int i = 0; i < tie.Length; i++)
                {
                    int bin = (int)((tie[i] - min) / width);
                    if (bin < 0) bin = 0;
                    if (bin >= bins) bin = bins - 1;   // the maximum lands in the last bin
                    counts[bin]++;
                }
                report.HistogramCounts = counts;
                report.HistogramStartSeconds = min;
                report.HistogramBinSeconds = width;
            }
            return report;
        }
    }

    /// <summary>R185: Dual-Dirac jitter decomposition (RJ + DJ + TJ @ BER 1e-12) and
    /// sub-ppm Clock-Data Recovery (CDR) bit-rate + decision-threshold estimator.</summary>
    public sealed class DualDiracReport
    {
        public double RecoveredBitRateHz;
        public double DecisionThresholdVolts;
        public double RjRmsSeconds = double.NaN;
        public double DjPeakToPeakSeconds = double.NaN;
        public double TjBer12Seconds = double.NaN;
        public double RjPercentUi = double.NaN;
        public double DjPercentUi = double.NaN;
        public double TjBer12PercentUi = double.NaN;
    }

    public static class JitterClockRecovery
    {
        private const double Ber12Q = 14.069; // 2 * Q^-1(1e-12) Dual-Dirac multiplier

        public static double EstimateThresholdVolts(double[] samples)
        {
            if (samples == null || samples.Length == 0) return 0.0;
            int n = samples.Length;
            int step = Math.Max(1, n / 4096);
            var sub = new System.Collections.Generic.List<double>((n / step) + 2);
            for (int i = 0; i < n; i += step)
            {
                double v = samples[i];
                if (!double.IsNaN(v) && !double.IsInfinity(v)) sub.Add(v);
            }
            if (sub.Count == 0) return 0.0;
            sub.Sort();
            double p05 = sub[(int)((sub.Count - 1) * 0.05)];
            double p95 = sub[(int)((sub.Count - 1) * 0.95)];
            return 0.5 * (p05 + p95);
        }

        /// <summary>Recovers exact NRZ/clock bit rate in Hz via 1-UI interval clustering
        /// followed by weighted OLS phase-slot regression over all edges.</summary>
        public static double RecoverBitRateHz(double[] samples, double fs, double thresholdV)
        {
            if (samples == null || samples.Length < 16 || !(fs > 0.0)) return 0.0;
            var edges = new System.Collections.Generic.List<double>();
            for (int i = 1; i < samples.Length; i++)
            {
                double a = samples[i - 1], b = samples[i];
                if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b)) continue;
                if ((a < thresholdV && b >= thresholdV) || (a >= thresholdV && b < thresholdV))
                {
                    double denom = b - a;
                    double frac = Math.Abs(denom) > 1e-18 ? (thresholdV - a) / denom : 0.5;
                    edges.Add(((i - 1) + frac) / fs);
                }
            }
            if (edges.Count < 3) return 0.0;

            double minDtFloor = 4.0 / fs;
            var dts = new System.Collections.Generic.List<double>(edges.Count - 1);
            for (int i = 1; i < edges.Count; i++)
            {
                double dt = edges[i] - edges[i - 1];
                if (dt >= minDtFloor) dts.Add(dt);
            }
            if (dts.Count == 0) return 0.0;
            dts.Sort();

            // Lower-decile cluster represents 1-UI transitions in NRZ/PRBS/clock data
            int seedIdx = Math.Max(0, (int)((dts.Count - 1) * 0.12));
            double uiSeed = dts[seedIdx];
            double sum1Ui = 0.0;
            int cnt1Ui = 0;
            for (int i = 0; i < dts.Count; i++)
            {
                if (dts[i] >= 0.72 * uiSeed && dts[i] <= 1.32 * uiSeed)
                {
                    sum1Ui += dts[i];
                    cnt1Ui++;
                }
            }
            double uiCoarse = cnt1Ui > 0 ? (sum1Ui / cnt1Ui) : uiSeed;
            if (!(uiCoarse > 0.0)) return 0.0;

            // Refine UI via OLS slope over integer UI slot indices (absorbs multi-UI runs)
            double t0 = edges[0];
            long curSlot = 0;
            double prevT = t0;
            double sx = 0.0, sy = 0.0, sxx = 0.0, sxy = 0.0;
            int m = edges.Count;
            for (int i = 0; i < m; i++)
            {
                if (i > 0)
                {
                    long dSlot = (long)Math.Round((edges[i] - prevT) / uiCoarse);
                    if (dSlot < 1L) dSlot = 1L;
                    curSlot += dSlot;
                }
                prevT = edges[i];
                double x = curSlot;
                double y = edges[i] - t0;
                sx += x;
                sy += y;
                sxx += x * x;
                sxy += x * y;
            }
            double det = m * sxx - sx * sx;
            double uiRefined = det > 1e-18 ? ((m * sxy - sx * sy) / det) : uiCoarse;
            if (!(uiRefined >= minDtFloor)) uiRefined = uiCoarse;
            return 1.0 / uiRefined;
        }

        /// <summary>Dual-Dirac moment separation of TIE distribution:
        /// For TIE = DJ_bimodal(+-delta) + N(0, sigma_RJ^2), fourth central moment
        /// satisfies mu4 = 3*sigma^4 + 6*sigma^2*delta^2 + delta^4, yielding
        /// delta^4 = max(0, (3*mu2^2 - mu4) / 2), DJ_pp = 2*delta, sigma_RJ = sqrt(mu2 - delta^2).</summary>
        public static DualDiracReport DecomposeDualDirac(TieReport tie, double bitRateHz, double thresholdV)
        {
            var res = new DualDiracReport
            {
                RecoveredBitRateHz = bitRateHz,
                DecisionThresholdVolts = thresholdV
            };
            if (tie == null || tie.TieSeconds == null || tie.TieSeconds.Length < 4 || !(bitRateHz > 0.0))
            {
                return res;
            }
            double[] x = tie.TieSeconds;
            int n = x.Length;
            double mean = 0.0;
            for (int i = 0; i < n; i++) mean += x[i];
            mean /= n;

            double m2 = 0.0, m4 = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = x[i] - mean;
                double d2 = d * d;
                m2 += d2;
                m4 += d2 * d2;
            }
            m2 /= n;
            m4 /= n;

            double delta4 = 0.5 * (3.0 * m2 * m2 - m4);
            double delta2 = delta4 > 0.0 ? Math.Sqrt(delta4) : 0.0;
            if (delta2 > m2) delta2 = m2;
            double djPp = 2.0 * Math.Sqrt(delta2);
            if (djPp > tie.PeakToPeakSeconds) djPp = tie.PeakToPeakSeconds;
            double rjVar = Math.Max(0.0, m2 - delta2);
            double rjRms = Math.Sqrt(rjVar);
            double tjBer12 = djPp + Ber12Q * rjRms;

            double ui = 1.0 / bitRateHz;
            res.RjRmsSeconds = rjRms;
            res.DjPeakToPeakSeconds = djPp;
            res.TjBer12Seconds = tjBer12;
            res.RjPercentUi = (rjRms / ui) * 100.0;
            res.DjPercentUi = (djPp / ui) * 100.0;
            res.TjBer12PercentUi = (tjBer12 / ui) * 100.0;
            return res;
        }
    }
}
