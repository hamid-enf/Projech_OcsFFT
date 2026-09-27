// =====================================================================
// ENF OcsFFT — Core / Signals / LoopSeam.cs
// ---------------------------------------------------------------------------
// R225 (ENF's law — «پیوستگی سیگنال در عمل از بین نره — خروجی ملاک عمله»):
// THE LOOP-SEAM STANDARD. A table that loops on the DAC must continue
// NATURALLY at the wrap: the step from the last sample back to the first
// may not exceed the table's own dynamics. The disasters this kills:
// the 5V-to-0V pop, the invented slope, the spectral splatter, the
// phantom triggers.
//
// THE LAW (our definition, scale-free):
//   seam ratio ρ = |x[0] − x[N−1]| / max(ε, max_i |x[i+1] − x[i]|)
//   SEAMLESS  ⟺  ρ ≤ 1 + 0.05   (the wrap step may exceed the table's
//                                  own biggest natural step by at most 5%)
// A pulse table passes (its wrap edge equals its leading edge — the
// step IS the shape); a 21.33-cycle sine fails (its wrap is 7× every
// natural step). Value continuity is the v1 law; a slope kink without
// a value step passes and is documented.
//
// THE TOOLS (all pure, all loud):
//   FoldFrequency      — quantise f to the fs/N grid (K whole cycles in
//                        N samples — the physics of an N-point table);
//   BestWholeCycleLength — the N in [min,max] where f lands on whole
//                        cycles, nearest a target;
//   BuildToneTable     — a multi-tone table with every frequency folded
//                        (seamless BY CONSTRUCTION);
//   EstimatePeriod     — autocorrelation fundamental (decimated,
//                        local-peak, parabolic-refined, strength-gated);
//   SnapToWholeCycles  — truncate/pad the table at K·P (phase-continuous
//                        padding from the table's own earlier phase),
//                        P refined against the seam itself; refuses
//                        nonstationary/unmeasurable content honestly;
//   Crossfade          — blend the tail into the head over W samples
//                        (a step becomes a ramp; for content you choose
//                        to keep as-is);
//   SeamRatio / Verdict — the law itself.
// Every golden simulated in Python FIRST (mirror_r225.py).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The loop-seam law + the seamless-table tools.</summary>
    public static class LoopSeam
    {
        /// <summary>The law's tolerance: the wrap step may exceed the
        /// table's own biggest natural step by this fraction.</summary>
        public const double RatioTolerance = 0.05;

        /// <summary>The autocorrelation window cap (the estimate runs on
        /// a decimated view of at most this many samples — fast at any
        /// table size).</summary>
        public const int PeriodEstimateWindow = 8192;

        // ------------------------------------------------------------------
        // THE LAW
        // ------------------------------------------------------------------
        /// <summary>The seam ratio ρ = |x[0] − x[N−1]| / max natural step.
        /// A constant table is seamless by definition (0/ε → 0).</summary>
        public static double SeamRatio(double[] table)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length < 2) return 0;
            double maxStep = 0;
            for (int i = 0; i < table.Length - 1; i++)
            {
                double d = Math.Abs(table[i + 1] - table[i]);
                if (d > maxStep) maxStep = d;
            }
            if (maxStep <= 0) return Math.Abs(table[0] - table[table.Length - 1]) > 0 ? double.PositiveInfinity : 0;
            return Math.Abs(table[0] - table[table.Length - 1]) / maxStep;
        }

        /// <summary>The verdict under the law.</summary>
        public static bool IsSeamless(double[] table)
        {
            double ratio = SeamRatio(table);
            return !double.IsInfinity(ratio) && ratio <= 1.0 + RatioTolerance;
        }

        // ------------------------------------------------------------------
        // FOLD (the fs/N grid — the physics of an N-point table)
        // ------------------------------------------------------------------
        /// <summary>Quantise a frequency to the table grid: K = round(f·N/fs)
        /// whole cycles in N samples, f' = K·fs/N. The error is at most
        /// half the grid step (fs/(2N)) — the table's own resolution.</summary>
        public static double FoldFrequency(double frequencyHz, double sampleRateHz, int tableLength)
        {
            if (frequencyHz < 0) throw new ArgumentOutOfRangeException("frequencyHz");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (tableLength < 1) throw new ArgumentOutOfRangeException("tableLength");
            double k = Math.Round(frequencyHz * tableLength / sampleRateHz);
            return k * sampleRateHz / tableLength;
        }

        /// <summary>The whole-cycle count a frequency lands on in N
        /// samples (rounded).</summary>
        public static int CycleCount(double frequencyHz, double sampleRateHz, int tableLength)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (tableLength < 1) throw new ArgumentOutOfRangeException("tableLength");
            return (int)Math.Round(frequencyHz * tableLength / sampleRateHz);
        }

        /// <summary>The length in [minLength..maxLength] where the
        /// frequency lands on WHOLE cycles, nearest to targetLength;
        /// -1 when none exists in range. The exact-frequency path (no
        /// fold needed — the table length is chosen instead).</summary>
        public static int BestWholeCycleLength(double frequencyHz, double sampleRateHz,
            int targetLength, int minLength, int maxLength)
        {
            if (frequencyHz <= 0) throw new ArgumentOutOfRangeException("frequencyHz");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (minLength < 2 || maxLength < minLength)
                throw new ArgumentOutOfRangeException("minLength");
            // f·N/fs integer  <=>  N a multiple of fs/gcd(f,fs) (rational case)
            double g = Gcd(frequencyHz, sampleRateHz);
            double step = sampleRateHz / g;
            long first = (long)Math.Ceiling(minLength / step);
            int best = -1;
            double bestDistance = double.PositiveInfinity;
            for (long m = first; m * step <= maxLength; m++)
            {
                int n = (int)Math.Round(m * step);
                if (n < minLength || n > maxLength) continue;
                double distance = Math.Abs(n - targetLength);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = n;
                }
            }
            return best;
        }

        /// <summary>A multi-tone table with EVERY frequency folded to the
        /// grid — seamless by construction (each component holds an
        /// integer cycle count in N samples). Returns the folded
        /// frequencies through foldedHz.</summary>
        public static double[] BuildToneTable(double[] frequenciesHz, double[] amplitudes,
            double[] phasesDeg, double sampleRateHz, int tableLength, double[] foldedHz)
        {
            if (frequenciesHz == null || amplitudes == null || phasesDeg == null)
                throw new ArgumentNullException("frequenciesHz");
            if (frequenciesHz.Length != amplitudes.Length || frequenciesHz.Length != phasesDeg.Length)
                throw new ArgumentException("The tone lists must be parallel.");
            if (frequenciesHz.Length == 0)
                throw new ArgumentException("The table needs at least one tone.");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (tableLength < 2) throw new ArgumentOutOfRangeException("tableLength");
            for (int k = 0; k < frequenciesHz.Length; k++)
            {
                foldedHz[k] = FoldFrequency(frequenciesHz[k], sampleRateHz, tableLength);
            }
            var table = new double[tableLength];
            for (int i = 0; i < tableLength; i++)
            {
                double v = 0;
                for (int k = 0; k < frequenciesHz.Length; k++)
                {
                    v += amplitudes[k] * Math.Sin(2.0 * Math.PI * foldedHz[k] * i / sampleRateHz
                        + phasesDeg[k] * Math.PI / 180.0);
                }
                table[i] = v;
            }
            return table;
        }

        // ------------------------------------------------------------------
        // THE PERIOD (autocorrelation, decimated + strength-gated)
        // ------------------------------------------------------------------
        /// <summary>The fundamental period in samples (fractional) and the
        /// strength (peak autocorrelation / mean square, in [−1..1]).
        /// Refuses honestly: fewer than ~2.5 cycles in the table leaves
        /// the fundamental outside the lag range → strength 0.</summary>
        public static double EstimatePeriod(double[] table, out double strength)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length < 16)
                throw new ArgumentException("The period needs at least 16 samples.");
            int n = table.Length;
            int d = Math.Max(1, (n + PeriodEstimateWindow - 1) / PeriodEstimateWindow);
            int m = n / d;
            var x = new double[m];
            double mean = 0;
            for (int i = 0; i < m; i++) { x[i] = table[i * d]; mean += x[i]; }
            mean /= m;
            double meanSquare = 0;
            for (int i = 0; i < m; i++) { x[i] -= mean; meanSquare += x[i] * x[i]; }
            meanSquare /= m;
            if (meanSquare <= 0) { strength = 0; return 0; }   // constant: no period

            int maxLag = m / 2;
            double best = double.NegativeInfinity;
            int bestLag = -1;
            double[] r = new double[maxLag + 2];
            for (int lag = 2; lag <= maxLag; lag++)
            {
                double sum = 0;
                for (int i = 0; i < m - lag; i++) sum += x[i] * x[i + lag];
                r[lag] = sum / (m - lag);
                if (r[lag] > best) { best = r[lag]; bestLag = lag; }
            }
            if (bestLag <= 4)
            {
                // the maximum sits at the lag floor: fewer than ~2.5 cycles
                // in the table — the fundamental is not measurable here.
                strength = 0;
                return 0;
            }
            // walk back to the FIRST strong local maximum (the fundamental,
            // not a harmonic multiple)
            int first = bestLag;
            for (int lag = 4; lag < bestLag; lag++)
            {
                if (r[lag] >= r[lag - 1] && r[lag] >= r[lag + 1] && r[lag] >= 0.9 * best)
                {
                    first = lag;
                    break;
                }
            }
            // parabolic refine (sub-sample)
            double rm = r[first - 1], r0 = r[first], rp = r[first + 1];
            double den = rm - 2 * r0 + rp;
            double frac = den == 0 ? 0 : 0.5 * (rm - rp) / den;
            if (frac < -0.5) frac = -0.5;
            if (frac > 0.5) frac = 0.5;
            strength = best / meanSquare;
            return (first + frac) * d;
        }

        // ------------------------------------------------------------------
        // SNAP (truncate/pad at K·P — the smart fixer)
        // ------------------------------------------------------------------
        /// <summary>Snap the table to whole cycles. THE LAW FIRST: a table
        /// that already passes is a certified no-op. Otherwise measure the
        /// period, cut at K = round(N/P) cycles (or pad, phase-continuously,
        /// from the table's own earlier phase), then refine P against the
        /// seam itself. Returns null when the content is not stationary
        /// enough (strength &lt; 0.75) or the period is unmeasurable — the
        /// honest refusal that points to Crossfade.</summary>
        public static double[] SnapToWholeCycles(double[] table,
            out double periodSamples, out double strength, out double seamRatioAfter)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length < 16)
                throw new ArgumentException("The snap needs at least 16 samples.");
            if (IsSeamless(table))
            {
                // the law is satisfied — nothing to fix (the period is not
                // even measured: e.g. a 3+7-cycle dual tone is seamless but
                // its fundamental (the full table) exceeds half the record)
                periodSamples = 0;
                strength = 1;
                seamRatioAfter = SeamRatio(table);
                return (double[])table.Clone();
            }
            periodSamples = EstimatePeriod(table, out strength);
            if (strength < 0.75 || periodSamples <= 0)
            {
                seamRatioAfter = double.NaN;
                return null;
            }
            double[] snapped = BuildSnapped(table, periodSamples);
            double rho = SeamRatio(snapped);
            if (rho > 1.0 + RatioTolerance)
            {
                // refine the period against the seam itself (the estimate's
                // drift hurts the phase-continuous padding)
                double bestRho = rho, bestP = periodSamples;
                double[] bestTable = snapped;
                for (int i = -20; i <= 20; i++)
                {
                    double p = periodSamples * (1.0 + i * 0.0005);
                    if (p < 2) continue;
                    double[] candidate = BuildSnapped(table, p);
                    double candidateRho = SeamRatio(candidate);
                    if (candidateRho < bestRho)
                    {
                        bestRho = candidateRho;
                        bestP = p;
                        bestTable = candidate;
                    }
                }
                snapped = bestTable;
                periodSamples = bestP;
                rho = bestRho;
            }
            seamRatioAfter = rho;
            return snapped;
        }

        private static double[] BuildSnapped(double[] table, double period)
        {
            int n = table.Length;
            int k = Math.Max(1, (int)Math.Round(n / period));
            int newLength = Math.Max(4, (int)Math.Round(k * period));
            var result = new double[newLength];
            int periodsInside = (int)Math.Floor(n / period);
            for (int j = 0; j < newLength; j++)
            {
                if (j < n)
                {
                    result[j] = table[j];
                }
                else
                {
                    // phase-continuous continuation from the table's own
                    // earlier phase (the same point one period back)
                    result[j] = InterpPeriodic(table, j - periodsInside * period);
                }
            }
            return result;
        }

        /// <summary>Loop-preserving resample: out[j] = table at j·N/M
        /// (WRAP-aware interpolation — the last sample flows into the
        /// first, unlike the editor's endpoint-inclusive resample).
        /// The length changes; the CYCLE COUNT maps with it — a
        /// whole-cycle table resampled to a non-multiple length breaks
        /// the seam (measure after, the law decides).</summary>
        public static double[] ResampleLoop(double[] table, int newLength)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (newLength < 2) throw new ArgumentOutOfRangeException("newLength");
            int n = table.Length;
            if (n < 2) throw new ArgumentException("The loop resample needs at least 2 samples.");
            var result = new double[newLength];
            for (int j = 0; j < newLength; j++)
            {
                result[j] = InterpPeriodic(table, (double)j * n / newLength);
            }
            return result;
        }

        private static double InterpPeriodic(double[] table, double position)
        {
            int n = table.Length;
            double pos = position % n;
            if (pos < 0) pos += n;
            int i = (int)pos;
            double f = pos - i;
            return table[i] + (table[(i + 1) % n] - table[i]) * f;
        }

        // ------------------------------------------------------------------
        // THE MEASURED FREQUENCY vs THE LOOP GRID (R227: the reality audit —
        // an N-point table looping on the DAC is a PERIODIC signal; its
        // whole spectrum lives on the k·fs/N grid)
        // ------------------------------------------------------------------
        /// <summary>The nearest loop-grid frequency to a measurement, and
        /// whether the measurement IS a grid point. A cursor-measured
        /// fs/Δsmp is the PIN frequency only when the measured span divides
        /// the table (onGrid = true); otherwise the looping pin plays the
        /// nearest grid point (the fold) — e.g. a 1 kHz pattern measured in
        /// a 1024-sample @48 k table loops at K=21 → 984.375 Hz, and the
        /// readout must say so (a real measurement, not a display
        /// number).</summary>
        public static double LoopFrequency(double measuredHz, double sampleRateHz,
            int tableLength, out int cycles, out bool onGrid)
        {
            if (measuredHz < 0) throw new ArgumentOutOfRangeException("measuredHz");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (tableLength < 1) throw new ArgumentOutOfRangeException("tableLength");
            if (measuredHz == 0)
            {
                cycles = 0;
                onGrid = true;
                return 0;
            }
            cycles = CycleCount(measuredHz, sampleRateHz, tableLength);
            double grid = FoldFrequency(measuredHz, sampleRateHz, tableLength);
            onGrid = Math.Abs(grid - measuredHz) <= 1e-9 * Math.Max(1.0, Math.Abs(measuredHz));
            return grid;
        }

        // ------------------------------------------------------------------
        // THE PINNED SNAP (R226: the designated length is the law — the
        // interpolation never produces more points than the table's set
        // length, 1024/4096/whatever the ladder says)
        // ------------------------------------------------------------------
        /// <summary>Snap to whole cycles WITHOUT leaving the designated
        /// length: the law first (a seamless table at its target length is
        /// a no-op clone; a seamless table at another length resamples —
        /// the loop maps onto the loop); otherwise snap to K whole cycles
        /// (the phase-continuous basis) and loop-resample back to EXACTLY
        /// targetLength — the cycle count survives any length, so the
        /// result is seamless at the designated N and the loop pitch
        /// lands on the fs/N grid (f' = cycles·fs/N — the fold, reported
        /// through cycleCount). Returns null with the honest refusal when
        /// the snap itself refuses (unmeasurable / nonstationary).</summary>
        public static double[] SnapToLength(double[] table, int targetLength,
            out double periodSamples, out double strength, out double seamRatioAfter, out int cycleCount)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (targetLength < 2) throw new ArgumentOutOfRangeException("targetLength");
            if (table.Length < 2) throw new ArgumentException("The pinned snap needs at least 2 samples.");
            if (IsSeamless(table) && table.Length == targetLength)
            {
                periodSamples = 0;
                strength = 1;
                seamRatioAfter = SeamRatio(table);
                cycleCount = 0;
                return (double[])table.Clone();
            }
            if (IsSeamless(table))
            {
                double[] resampled = ResampleLoop(table, targetLength);
                periodSamples = 0;
                strength = 1;
                seamRatioAfter = SeamRatio(resampled);
                cycleCount = 0;
                return resampled;
            }
            double[] basis = SnapToWholeCycles(table, out periodSamples, out strength, out seamRatioAfter);
            if (basis == null)
            {
                cycleCount = 0;
                return null;
            }
            cycleCount = (int)Math.Round(basis.Length / periodSamples);
            double[] pinned = ResampleLoop(basis, targetLength);
            seamRatioAfter = SeamRatio(pinned);
            return pinned;
        }

        // ------------------------------------------------------------------
        // CROSSFADE (a step becomes a ramp — for content you keep)
        // ------------------------------------------------------------------
        /// <summary>Blend the last W samples toward the head's content
        /// (a = j/(W+1)): the wrap step becomes a ramp of W samples. For
        /// content whose step you choose to smooth — never applied
        /// silently.</summary>
        public static double[] Crossfade(double[] table, int windowSamples)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (windowSamples < 1 || windowSamples >= table.Length)
                throw new ArgumentOutOfRangeException("windowSamples",
                    "The crossfade window must be 1.." + (table.Length - 1) + " samples.");
            var result = (double[])table.Clone();
            int n = table.Length;
            for (int j = 0; j < windowSamples; j++)
            {
                double a = (j + 1.0) / (windowSamples + 1.0);
                result[n - windowSamples + j] = (1 - a) * table[n - windowSamples + j] + a * table[j];
            }
            return result;
        }

        private static double Gcd(double a, double b)
        {
            // rational-safe gcd for the length search: work in units of
            // 1e-6 Hz (the honest precision of a requested frequency)
            long ia = (long)Math.Round(a * 1000000.0);
            long ib = (long)Math.Round(b * 1000000.0);
            if (ia <= 0 || ib <= 0) return 1;
            while (ib != 0)
            {
                long t = ia % ib;
                ia = ib;
                ib = t;
            }
            return ia / 1000000.0;
        }
    }
}
