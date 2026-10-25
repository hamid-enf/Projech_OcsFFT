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
        /// centre column; 0 when the centre never opens).</summary>
        public double EyeHeightV;
        /// <summary>The CYCLIC eye width in seconds (the largest empty
        /// column run at the threshold's row).</summary>
        public double EyeWidthSeconds;
        /// <summary>Samples placed into the histogram.</summary>
        public long Placed;
        /// <summary>Samples outside [vMin, vMax] — dropped, never faked.</summary>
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
            if (vMax <= vMin)
            {
                throw new ArgumentOutOfRangeException("vMax",
                    "vMax must be greater than vMin.");
            }

            var result = new EyeResult
            {
                Histogram = new long[voltBins, timeBins]
            };
            double span = vMax - vMin;
            for (int i = 0; i < samples.Length; i++)
            {
                double v = samples[i];
                if (v < vMin || v > vMax)
                {
                    result.Dropped++;
                    continue;
                }
                double t = (i / fs - phaseSeconds) % ui;
                if (t < 0) t += ui;
                int col = (int)(t / ui * timeBins);
                if (col >= timeBins) col = timeBins - 1;
                int row = (int)((v - vMin) / span * voltBins);
                if (row >= voltBins) row = voltBins - 1;
                result.Histogram[row, col]++;
                result.Placed++;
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
            if (first < 0 || first == last)
            {
                result.EyeHeightV = 0.0;
            }
            else
            {
                int run = 0, best = 0;
                for (int r = first; r <= last; r++)
                {
                    run = result.Histogram[r, centre] == 0 ? run + 1 : 0;
                    if (run > best) best = run;
                }
                result.EyeHeightV = best * span / voltBins;
            }

            // the eye WIDTH: CYCLIC (the open middle wraps across the phase
            // boundary) - the largest empty column run at the threshold row
            int row2 = (int)((thresholdV - vMin) / span * voltBins);
            if (row2 < 0) row2 = 0;
            if (row2 >= voltBins) row2 = voltBins - 1;
            int occupied = 0;
            for (int c = 0; c < timeBins; c++)
            {
                if (result.Histogram[row2, c] > 0) occupied++;
            }
            if (occupied == 0)
            {
                result.EyeWidthSeconds = ui;   // the row is empty: fully open
            }
            else
            {
                // walk the column CIRCLE once: the gap after each occupied
                // column up to the next occupied column
                int best = 0;
                for (int c = 0; c < timeBins; c++)
                {
                    if (result.Histogram[row2, c] > 0) continue;
                    int run = 0;
                    for (int d = 0; d < timeBins; d++)
                    {
                        int cc = (c + d) % timeBins;
                        if (result.Histogram[row2, cc] > 0) break;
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
        /// <summary>1-sigma jitter of the edges.</summary>
        public double RmsSeconds;
        /// <summary>max − min.</summary>
        public double PeakToPeakSeconds;
        public double MinSeconds;
        public double MaxSeconds;
        /// <summary>Edges the report is built from.</summary>
        public int EdgeCount;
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
            for (int i = 1; i < samples.Length; i++)
            {
                double a = samples[i - 1], b = samples[i];
                if ((a < thresholdV && b >= thresholdV)
                    || (a >= thresholdV && b < thresholdV))
                {
                    edges.Add((i - 1) + (thresholdV - a) / (b - a));  // samples
                }
            }
            report.EdgeCount = edges.Count;
            if (edges.Count == 0) return report;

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
            double min = double.MaxValue, max = double.MinValue, sumSq = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                double t = edges[i] / fs;
                double k = Math.Round((t - phi) / ui);
                tie[i] = t - (phi + k * ui);
                if (tie[i] < min) min = tie[i];
                if (tie[i] > max) max = tie[i];
                sumSq += tie[i] * tie[i];
            }
            report.TieSeconds = tie;
            report.MinSeconds = min;
            report.MaxSeconds = max;
            report.PeakToPeakSeconds = max - min;
            report.RmsSeconds = Math.Sqrt(sumSq / tie.Length);
            return report;
        }
    }

    /// <summary>R185: Dual-Dirac jitter decomposition (RJ + DJ + TJ @ BER 1e-12) and
    /// sub-ppm Clock-Data Recovery (CDR) bit-rate + decision-threshold estimator.</summary>
    public sealed class DualDiracReport
    {
        public double RecoveredBitRateHz;
        public double DecisionThresholdVolts;
        public double RjRmsSeconds;
        public double DjPeakToPeakSeconds;
        public double TjBer12Seconds;
        public double RjPercentUi;
        public double DjPercentUi;
        public double TjBer12PercentUi;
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
