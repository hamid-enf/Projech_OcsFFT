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
using Enf.OcsFFT.Core.Fft;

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

        /// <summary>R647 (SL-17): THE END-TO-END ERROR CRITERION. Over the
        /// documented sweep in mirror_r647_loop_grid.py — records of
        /// 16,384 to 262,144 samples, periods of 17 to 9,999.9 samples, a
        /// fundamental plus a 30% third harmonic, 31 cases — the relative
        /// error of the measured period stays under this bound. The same
        /// sweep against the stride-decimated estimator produced errors up
        /// to 3100% (a sixteen-fold harmonic), so the criterion could not
        /// even be stated before. It is a SOFTWARE criterion against a
        /// synthesised table; the accuracy of a PHYSICAL period against a
        /// reference generator is a bench measurement and is not claimed
        /// here.</summary>
        public const double PeriodErrorCriterion = 3e-3;

        /// <summary>R647 (SL-17): how many sub-multiples of the decimated
        /// answer are re-checked at full rate. A decimation by d can only
        /// ever see a MULTIPLE of a period shorter than d, so the check has
        /// to reach at least as far as the decimation did.</summary>
        public const int PeriodOctaveLimit = 16;

        // ------------------------------------------------------------------
        // THE LAW
        // ------------------------------------------------------------------
        /// <summary>The seam ratio ρ = |x[0] − x[N−1]| / max natural step.
        /// A constant table is seamless by definition (0/ε → 0).</summary>
        public static double SeamRatio(double[] table)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length < 2) return 0;
            // R719 (F-42): a table holding NaN or +/-inf is the LEAST seamless
            // thing there is, but the arithmetic said otherwise: one infin-
            // ite sample made maxStep infinite and rho |delta|/inf = 0 (a
            // PASS), and an all-NaN table left maxStep at 0 and returned 0
            // (a PASS). Both now read +inf, which IsSeamless rejects.
            double maxStep = 0;
            for (int i = 0; i < table.Length; i++)
            {
                if (double.IsNaN(table[i]) || double.IsInfinity(table[i]))
                    return double.PositiveInfinity;
            }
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
            return !double.IsNaN(ratio) && !double.IsInfinity(ratio) && ratio <= 1.0 + RatioTolerance;
        }

        // ------------------------------------------------------------------
        // FOLD (the fs/N grid — the physics of an N-point table)
        // ------------------------------------------------------------------
        /// <summary>Quantise a frequency to the table grid: K = round(f·N/fs)
        /// whole cycles in N samples, f' = K·fs/N. The error is at most
        /// half the grid step (fs/(2N)) — the table's own resolution.</summary>
        public static double FoldFrequency(double frequencyHz, double sampleRateHz, int tableLength)
        {
            NumericGuard.NonNegativeFinite(frequencyHz, "frequencyHz");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (tableLength < 1) throw new ArgumentOutOfRangeException("tableLength");
            double k = Math.Round(frequencyHz * tableLength / sampleRateHz);
            return k * sampleRateHz / tableLength;
        }

        /// <summary>The whole-cycle count a frequency lands on in N
        /// samples (rounded).</summary>
        public static int CycleCount(double frequencyHz, double sampleRateHz, int tableLength)
        {
            // R553: FoldFrequency already refuses a non-finite or negative
            // frequency; this half did not, so a NaN quietly became
            // (int)Math.Round(NaN) == 0 whole cycles. Same guard, same name.
            NumericGuard.NonNegativeFinite(frequencyHz, "frequencyHz");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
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
            NumericGuard.PositiveFinite(frequencyHz, "frequencyHz");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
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
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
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
        /// <summary>The fundamental period in samples (0 = unmeasurable),
        /// with the normalised strength of the winning peak.
        ///
        /// R647 (SL-17) repaired three defects that all pointed the same
        /// way — at a long table:
        ///   * the decimation was a STRIDE (x[i] = table[i*d]), so any
        ///     content above the decimated Nyquist folded straight into
        ///     the autocorrelation. A 0.1249 fs tone turned a 1000-sample
        ///     period into 10001. The group is now AVERAGED.
        ///   * the peak search started at lag 2, where the autocorrelation
        ///     is still the lag-zero shoulder: for any period longer than
        ///     a few hundred samples the shoulder won, the guard said
        ///     "fewer than 2.5 cycles" and refused a table that plainly
        ///     held eight. The search now starts after the first NEGATIVE
        ///     lag, and the candidate is taken from the taper-corrected
        ///     curve so a far-lag variance spike cannot win it.
        ///   * nothing confirmed the winner. A decimated search cannot see
        ///     a period shorter than the decimation, only a multiple of
        ///     it, so a 17-sample period came back as 272. Sub-multiples
        ///     are now re-checked AT FULL RATE, with the half-lag test
        ///     that separates a true period from the shoulder.
        ///
        /// A table that fits the window (d == 1) runs the same arithmetic
        /// as before the repair: the averaging is the identity, and the
        /// full-rate confirmation does not run.</summary>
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
            for (int i = 0; i < m; i++)
            {
                // R647 (SL-17): the decimated sample is the AVERAGE of its
                // group, not one member of it. A box average is the
                // cheapest honest anti-alias there is, and at d == 1 it is
                // exactly the old line.
                double sum = 0.0;
                int at = i * d;
                for (int j = 0; j < d; j++) sum += table[at + j];
                x[i] = sum / d;
                mean += x[i];
            }
            mean /= m;
            double meanSquare = 0;
            for (int i = 0; i < m; i++) { x[i] -= mean; meanSquare += x[i] * x[i]; }
            meanSquare /= m;
            if (meanSquare <= 0) { strength = 0; return 0; }   // constant: no period

            int maxLag = m / 2;
            double best = double.NegativeInfinity;
            int bestLag = -1;
            double[] r = new double[maxLag + 2];
            // Include one real right neighbour for the parabola when the
            // chosen peak sits at maxLag. It is not a candidate peak; the
            // search range itself remains unchanged.
            for (int lag = 2; lag <= maxLag + 1; lag++)
            {
                double sum = 0;
                for (int i = 0; i < m - lag; i++) sum += x[i] * x[i + lag];
                r[lag] = sum / (m - lag);
                if (lag <= maxLag && r[lag] > best) { best = r[lag]; bestLag = lag; }
            }

            // R647 (SL-17): the fundamental search. It only ever REPLACES
            // the legacy candidate when every test below passes, so a
            // table the old code measured correctly is measured
            // identically.
            int walkFrom = 4;
            int zero = FirstNegativeLag(r, maxLag);
            if (zero > 0)
            {
                int candidate = -1;
                double bestTapered = double.NegativeInfinity;
                for (int lag = zero; lag <= maxLag; lag++)
                {
                    // The unbiased 1/(m-lag) normalisation inflates the far
                    // lags; undo it for the SELECTION so the first real
                    // peak wins instead of the noisiest one.
                    double tapered = r[lag] * (m - lag) / m;
                    if (tapered > bestTapered) { bestTapered = tapered; candidate = lag; }
                }
                for (int step = 0; step < 4 && candidate > 0; step++)
                {
                    if (candidate + 1 <= maxLag && r[candidate + 1] > r[candidate]) candidate++;
                    else if (candidate - 1 >= zero && r[candidate - 1] > r[candidate]) candidate--;
                    else break;
                }
                if (candidate > 4 && candidate < maxLag
                    && r[candidate] >= r[candidate - 1] && r[candidate] >= r[candidate + 1]
                    && 2 * candidate <= maxLag
                    && PeakNear(r, 2 * candidate, maxLag) >= 0.5 * r[candidate])
                {
                    bestLag = candidate;
                    best = r[candidate];
                    walkFrom = Math.Max(4, zero);
                }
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
            for (int lag = walkFrom; lag < bestLag; lag++)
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
            double period = (first + frac) * d;
            if (d > 1 && period > 0.0)
                period = ConfirmAtFullRate(table, period, ref strength);
            return period;
        }

        /// <summary>R647 (SL-17): the first lag at which the signal stops
        /// looking like itself. Everything before it is the lag-zero
        /// shoulder and cannot be a period. -1 when the autocorrelation
        /// never goes negative (under about one cycle in the window), in
        /// which case the historical search is left exactly as it was.</summary>
        private static int FirstNegativeLag(double[] r, int maxLag)
        {
            for (int lag = 2; lag <= maxLag; lag++)
                if (r[lag] < 0.0) return lag;
            return -1;
        }

        /// <summary>The strongest autocorrelation within two lags of a
        /// target — the confirmation looks for a PEAK near 2P, not exactly
        /// at the integer 2P, because the parabola has not run yet.</summary>
        private static double PeakNear(double[] r, int lag, int maxLag)
        {
            double top = double.NegativeInfinity;
            for (int at = lag - 2; at <= lag + 2; at++)
                if (at >= 2 && at <= maxLag + 1 && r[at] > top) top = r[at];
            return top;
        }

        /// <summary>R647 (SL-17): a probe window. Sixty-four periods is
        /// already far more evidence than the decimated search had, so
        /// confirming the answer costs a fraction of finding it (measured:
        /// 10.8% of the autocorrelation on a 262,144-sample table).</summary>
        private static int ProbeWindow(double lag)
        {
            // 64 WHOLE periods, exactly as the mirror computes it.
            double want = 64.0 * Math.Floor(lag);
            if (want >= int.MaxValue) return int.MaxValue;
            return Math.Max(4096, (int)want);
        }

        /// <summary>The normalised autocorrelation at ONE lag, over the
        /// first <paramref name="window"/> samples (0 = the whole
        /// record).</summary>
        private static double RhoAt(double[] y, double variance, int lag, int window)
        {
            int n = y.Length;
            if (window > 0 && window < n) n = window;
            if (lag < 1 || lag >= n) return -1.0;
            double sum = 0.0;
            for (int i = 0; i < n - lag; i++) sum += y[i] * y[i + lag];
            return sum / ((n - lag) * variance);
        }

        /// <summary>R647 (SL-17): a decimated search can only report a
        /// MULTIPLE of a period shorter than its own decimation. Re-check
        /// the sub-multiples at full rate and take the shortest one that is
        /// genuinely a period — "genuinely" meaning the signal looks like
        /// itself at q AND does NOT look like itself at q/2, which is what
        /// separates a real period from the lag-zero shoulder. The final
        /// parabola then runs at full rate too.</summary>
        private static double ConfirmAtFullRate(double[] table, double period, ref double strength)
        {
            int n = table.Length;
            double mean = 0.0;
            for (int i = 0; i < n; i++) mean += table[i];
            mean /= n;
            var y = new double[n];
            double variance = 0.0;
            for (int i = 0; i < n; i++) { y[i] = table[i] - mean; variance += y[i] * y[i]; }
            variance /= n;
            if (!(variance > 0.0)) return period;

            double baseline = RhoAt(y, variance, (int)Math.Round(period), ProbeWindow(period));
            double chosen = period;
            for (int k = PeriodOctaveLimit; k >= 2; k--)
            {
                double q = period / k;
                if (q < 4.0) continue;
                int window = ProbeWindow(q);
                double rq = RhoAt(y, variance, (int)Math.Round(q), window);
                if (rq >= 0.9 * baseline
                    && RhoAt(y, variance, (int)Math.Round(0.5 * q), window) < 0.5 * rq)
                {
                    chosen = q;
                    break;
                }
            }
            int lag = (int)Math.Round(chosen);
            if (lag < 2 || lag + 1 >= n) return period;
            double r0 = RhoAt(y, variance, lag, 0);
            double rm = RhoAt(y, variance, lag - 1, 0);
            double rp = RhoAt(y, variance, lag + 1, 0);
            double den = rm - 2 * r0 + rp;
            double frac = den == 0 ? 0 : 0.5 * (rm - rp) / den;
            if (frac < -0.5) frac = -0.5;
            if (frac > 0.5) frac = 0.5;
            strength = r0;
            return lag + frac;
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
            NumericGuard.NonNegativeFinite(measuredHz, "measuredHz");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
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
        // THE EQUILIBRIUM CLOSURE (R228: ENF: «هم محور y هم در محور x به
        // تعادل برسه ... به معنای واقعی کلمه باید دقیق باشه») — the R226
        // pinned snap closed the seam by RATIO; at high frequencies a
        // ratio-passing seam still carried a real ABSOLUTE error (the
        // wrap step vs the natural continuation, ~200 mV class at 1 Vpp)
        // because its only precision knob was the INTEGER truncation
        // length — one sample of S error = one full phase slip. THE NEW
        // LAW: equilibrium on BOTH axes, in absolute volts —
        //   Y (value): ey = (out[0] − out[N−1]) − (out[1] − out[0]) → 0
        //   X (phase): ex = (out[1] − out[0]) − (out[N−1] − out[N−2]) → 0
        // (against a BORN-PERFECT grid table both land at the signal's
        // own curvature scale O(φ³) — the law is that the closure adds
        // NOTHING on top of it.) Reads go through a CUBIC (Catmull-Rom)
        // period-continuation sampler with a step-detecting linear
        // fallback — linear's own error (~1..9 mV) would have been the
        // floor. THE TRUST ANSWERS, all pinned: a passing table is a
        // BIT-EXACT no-op (not one sample moves), the length is pinned,
        // out[0] == src[0] (the phase anchor — NO time shift), the level
        // is preserved, the refusals stay honest, and the report carries
        // the absolute errors before/after.
        // ------------------------------------------------------------------
        /// <summary>The closure's story: the path taken, the whole-cycle
        /// count, the ABSOLUTE wrap errors (value + slope) before and
        /// after, the integer basis length S, the applied rate (source
        /// samples per output sample), and the period estimate.</summary>
        public sealed class LoopClosureReport
        {
            /// <summary>"noop" (bit-exact), "resample" (a seamless table
            /// at another length), "integer" / "refined" (the closure),
            /// "refused" (unmeasurable / nonstationary).</summary>
            public string Path;
            public int Cycles;
            public double ValueErrorBefore, ValueErrorAfter;
            public double SlopeErrorBefore, SlopeErrorAfter;
            public int BasisLength;
            public double Rate;
            public double Period;
            public double Strength;
        }

        /// <summary>The wrap's equilibrium errors (R228), public so tests
        /// and readouts can state them: the VALUE error ey = (x[0] −
        /// x[N−1]) − (x[1] − x[0]) and the SLOPE error ex = (x[1] − x[0])
        /// − (x[N−1] − x[N−2]), in the table's own units.</summary>
        public static void SeamErrorsPublic(double[] table, out double valueError, out double slopeError)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length < 3) throw new ArgumentException("The seam errors need at least 3 samples.");
            SeamErrors(table, out valueError, out slopeError);
        }

        private static void SeamErrors(double[] t, out double ey, out double ex)
        {
            int n = t.Length;
            ey = (t[0] - t[n - 1]) - (t[1] - t[0]);
            ex = (t[1] - t[0]) - (t[n - 1] - t[n - 2]);
        }

        /// <summary>The cubic period-continuation sampler: any real
        /// position, folded into the table by whole periods, read with
        /// Catmull-Rom (UNCLAMPED — a crest between samples may exceed
        /// its neighbours) and a LINEAR fallback on step-like
        /// neighborhoods (the cubic would ring ~10% of a step; linear is
        /// also the exact reconstruction for piecewise-linear
        /// content).</summary>
        private sealed class PeriodSampler
        {
            private readonly double[] _table;
            private readonly double _period;
            public PeriodSampler(double[] table, double period)
            {
                _table = table;
                _period = period;
            }
            private double Raw(int i)
            {
                double pos = i;
                while (pos >= _table.Length) pos -= _period;
                while (pos < 0) pos += _period;
                return _table[(int)pos];
            }
            public double At(double pos)
            {
                while (pos >= _table.Length) pos -= _period;
                while (pos < 0) pos += _period;
                int i = (int)pos;
                double t = pos - i;
                double p0 = Raw(i - 1), p1 = Raw(i), p2 = Raw(i + 1), p3 = Raw(i + 2);
                double bigJump = Math.Abs(p2 - p1);
                double range = Math.Max(Math.Max(p0, p1), Math.Max(p2, p3))
                    - Math.Min(Math.Min(p0, p1), Math.Min(p2, p3));
                bool stepLike = range > 0 && bigJump >= 0.5 * range
                    && ((p2 - p1) * (p1 - p0) <= 0 || (p3 - p2) * (p2 - p1) <= 0);
                if (stepLike || t == 0.0) return p1 + t * (p2 - p1);
                return p1 + 0.5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3
                    + t * (3 * (p1 - p2) + p3 - p0)));
            }
        }

        private static double[] ClosureAtRate(double[] table, double rate, int target, double period)
        {
            var sampler = new PeriodSampler(table, period);
            var result = new double[target];
            for (int j = 0; j < target; j++) result[j] = sampler.At(j * rate);
            return result;
        }

        /// <summary>Close the loop to EQUILIBRIUM IN BOTH AXES at exactly
        /// targetLength samples. THE LAW FIRST: a passing table at its
        /// length is a bit-exact no-op; at another length the loop maps
        /// onto the loop. Otherwise: the period estimate, the INTEGER S
        /// search (round(K·P) ± 2, each candidate judged on the FULL
        /// table by |ey|+|ex|), then a CONTINUOUS secant refinement of
        /// the rate inside the S bucket — the sub-sample phase. Returns
        /// null with Path="refused" for unmeasurable / nonstationary
        /// content (crossfade instead).</summary>
        public static double[] CloseLoop(double[] table, int targetLength, out LoopClosureReport report)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (targetLength < 2) throw new ArgumentOutOfRangeException("targetLength");
            int n = table.Length;
            if (n < 16) throw new ArgumentException("The closure needs at least 16 samples.");
            report = new LoopClosureReport();

            double ey0, ex0;
            SeamErrors(table, out ey0, out ex0);
            report.ValueErrorBefore = ey0;
            report.SlopeErrorBefore = ex0;

            // THE LAW FIRST — a passing table is never touched
            if (IsSeamless(table) && n == targetLength)
            {
                report.Path = "noop";
                report.Cycles = 0;
                report.Period = 0;
                report.Strength = 1;
                report.BasisLength = n;
                report.Rate = 1.0;
                report.ValueErrorAfter = ey0;
                report.SlopeErrorAfter = ex0;
                return (double[])table.Clone();
            }
            if (IsSeamless(table))
            {
                // a seamless table IS its own period: the closed curve
                // maps onto itself (the cycle count survives any length)
                double rate = (double)n / targetLength;
                double[] resampled = ClosureAtRate(table, rate, targetLength, n);
                double ey1, ex1;
                SeamErrors(resampled, out ey1, out ex1);
                report.Path = "resample";
                report.Cycles = 0;
                report.Period = 0;
                report.Strength = 1;
                report.BasisLength = n;
                report.Rate = rate;
                report.ValueErrorAfter = ey1;
                report.SlopeErrorAfter = ex1;
                return resampled;
            }

            double strength;
            double period = EstimatePeriod(table, out strength);
            report.Period = period;
            report.Strength = strength;
            if (strength < 0.75 || period <= 0)
            {
                report.Path = "refused";
                report.Cycles = 0;
                report.ValueErrorAfter = double.NaN;
                report.SlopeErrorAfter = double.NaN;
                return null;
            }

            int k = Math.Max(1, (int)Math.Round(n / period));

            // THE INTEGER SEARCH — the only integer knob (one sample of S
            // error = one full phase slip at the wrap)
            int s0 = (int)Math.Round(k * period);
            double bestScore = double.PositiveInfinity;
            int sBest = s0;
            double[] bestOut = null;
            double bestEy = 0, bestEx = 0;
            for (int cand = Math.Max(8, s0 - 2); cand <= s0 + 2; cand++)
            {
                double rate = cand / (double)targetLength;
                double[] candidate = ClosureAtRate(table, rate, targetLength, cand / (double)k);
                double ey, ex;
                SeamErrors(candidate, out ey, out ex);
                double score = Math.Abs(ey) + Math.Abs(ex);
                if (score < bestScore)
                {
                    bestScore = score;
                    sBest = cand;
                    bestOut = candidate;
                    bestEy = ey;
                    bestEx = ex;
                }
            }

            // THE CONTINUOUS REFINEMENT — the secant on ey(rate) inside
            // the S bucket (± half a source sample), the sub-sample phase
            double r0 = sBest / (double)targetLength;
            double lo = (sBest - 0.5) / (double)targetLength;
            double hi = (sBest + 0.5) / (double)targetLength;
            double r1 = r0 + 0.25 / targetLength;
            double f0 = bestEy, f1 = ValueErrorsAt(table, r1, targetLength, k);
            double rateBest = r0;
            for (int iter = 0; iter < 24; iter++)
            {
                if (f1 == f0) break;
                double r2 = r1 - f1 * (r1 - r0) / (f1 - f0);
                if (r2 < lo) r2 = lo;
                if (r2 > hi) r2 = hi;
                double e2 = ValueErrorsAt(table, r2, targetLength, k);
                r0 = r1; f0 = f1;
                r1 = r2; f1 = e2;
                if (Math.Abs(f1) <= 1e-12) break;
            }
            if (Math.Abs(f1) < Math.Abs(bestEy))
            {
                bestOut = ClosureAtRate(table, r1, targetLength, r1 * targetLength / k);
                SeamErrors(bestOut, out bestEy, out bestEx);
                rateBest = r1;
                report.Path = "refined";
            }
            else
            {
                rateBest = sBest / (double)targetLength;   // the integer bucket's own rate
                report.Path = "integer";
            }
            report.Cycles = k;
            report.BasisLength = sBest;
            report.Rate = rateBest;
            report.ValueErrorAfter = bestEy;
            report.SlopeErrorAfter = bestEx;
            return bestOut;
        }

        private static double ValueErrorsAt(double[] table, double rate, int target, int k)
        {
            double[] candidate = ClosureAtRate(table, rate, target, rate * target / k);
            double ey, ex;
            SeamErrors(candidate, out ey, out ex);
            return ey;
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
            LoopClosureReport report;
            return SnapToLength(table, targetLength, out periodSamples, out strength,
                out seamRatioAfter, out cycleCount, out report);
        }

        /// <summary>The pinned snap WITH the closure report (the absolute
        /// wrap errors before/after — the editor's trust story).</summary>
        public static double[] SnapToLength(double[] table, int targetLength,
            out double periodSamples, out double strength, out double seamRatioAfter,
            out int cycleCount, out LoopClosureReport report)
        {
            double[] closed = CloseLoop(table, targetLength, out report);
            periodSamples = report.Period;
            strength = report.Strength;
            if (closed == null)
            {
                seamRatioAfter = double.NaN;
                cycleCount = 0;
                return null;
            }
            seamRatioAfter = SeamRatio(closed);
            cycleCount = report.Cycles;
            return closed;
        }

        // ------------------------------------------------------------------
        // CROSSFADE (a step becomes a ramp — for content you keep)
        // ------------------------------------------------------------------
        /// <summary>Blend the last W samples toward the head's content
        /// (a = j/(W+1)): the wrap step becomes a ramp of W samples. For
        /// content whose step you choose to smooth — never applied
        /// silently.</summary>
        // ------------------------------------------------------------------
        // R229: THE FIRST-RETURN CUT (ENF: «ما قانون پوینت ثابت نذاریم ...
        // نقطه شروع سیگنال رو در نظر می‌گیریم، اولین جایی دوباره که به
        // نقطه شروع سیگنال‌مون رسیدیم، با هم در نظر می‌گیریم، بعد همونو
        // کپچر کنیم و تعداد پوینت‌های بای‌مونده رو ازش پاک کنیم ... مثلاً
        // ممکنه ما 1024 نقطه داریم، روی نقطه 1000 سیگنالمون پیوسته می‌شه.
        // اون 24 نقطه رو در آب می‌کنیم ... توی سخت‌افزار مقدار دیتایی که
        // باید انتقال بشه (DMA) رو محدود می‌کنیم و برای فرکانس خروجی
        // مقدار تایمرها»). FREE THE LENGTH: the samples are NEVER touched
        // (a bit-exact prefix — no interpolation, no resample, no fold);
        // the loop simply ends at the signal's own first return, and the
        // exactness lives in the CLOCK: f = K·fs/S, and any other exact
        // target f* needs the sample clock fs' = f*·S/K (the timer law).
        // ------------------------------------------------------------------

        /// <summary>The cut's story. "exact" — the cut lands on the
        /// signal's own return (both wrap axes below one DAC LSB); "noop"
        /// — the table's own length is the best loop (the SAME array comes
        /// back, not one sample touched); "approx" — no exact return exists
        /// (a period that is not a whole number of samples): the best cut
        /// keeps a residual, reported in absolute volts; "refused".</summary>
        public sealed class FirstReturnReport
        {
            public string Path;
            /// <summary>S: the points kept — the loop length, i.e. the DMA count.</summary>
            public int CutLength;
            /// <summary>K: the whole cycles captured (the frequency numerator).</summary>
            public int Cycles;
            public int DroppedPoints;
            /// <summary>The wrap step of the CUT loop: |x[0] - x[S]| (V).</summary>
            public double SeamValueError;
            /// <summary>The slope kink at the cut's wrap (V).</summary>
            public double SeamSlopeError;
            /// <summary>The measured period (0 when unmeasurable — the cut
            /// still works from the full scan alone).</summary>
            public double Period;
            public double Strength;
        }

        /// <summary>Below any DAC's LSB (a 16-bit DAC at ±5 V steps
        /// 152.6 µV) — an exact return is a mathematical fact.</summary>
        private const double ExactReturnVolts = 1e-6;
        /// <summary>The best wrap error may not exceed a quarter of the
        /// table's range — beyond that there is no return structure.</summary>
        private const double RefuseShare = 0.25;
        /// <summary>Up to this length every candidate cut is judged (the
        /// ground truth); longer tables go through the period windows.</summary>
        private const int FullScanLimit = 8192;

        // An initial plateau contains many identical adjacent pairs. A
        // matching pair alone can be in the SAME plateau, or at the wrong
        // phase of a later one. Require a visible excursion and matching
        // continuation, and when the estimate is strong, a k*period window.
        // This is evidence from the supplied table, not a proof about the
        // physical output. The comparison budget bounds pathological inputs;
        // when exhausted we prefer no cut/refusal to an invented return.
        private static bool FlatReturnHasEvidence(double[] table, int s, int firstChange,
            double period, double strength, ref long budget)
        {
            if (firstChange < 1 || s <= firstChange || firstChange >= table.Length - s)
                return false;
            int compareLength = s;
            if (period > 0 && strength >= 0.75)
            {
                double cycles = Math.Round(s / period);
                if (cycles < 1 || Math.Abs(s - cycles * period) > Math.Max(1.0, 0.02 * cycles * period))
                    return false;
                compareLength = Math.Max(firstChange + 1, (int)Math.Ceiling(period));
            }
            if (compareLength > table.Length - s) return false;
            // Reject the common wrong phase in O(1), before a longer compare.
            if (Math.Abs(table[firstChange] - table[s + firstChange]) > ExactReturnVolts)
                return false;
            for (int i = 0; i < compareLength; i++)
            {
                if (budget-- <= 0) return false;
                if (Math.Abs(table[i] - table[s + i]) > ExactReturnVolts) return false;
            }
            return true;
        }

        /// <summary>Cut at the first supported return inside the requested
        /// range. Value and slope are checked at every short-table candidate;
        /// an initial plateau also needs an excursion and matching later
        /// samples, so another point in the same flat run is not a cycle.
        /// Long tables use period windows. A lack of evidence can result in
        /// refusal; a no-op returns the SAME array. Prefix samples are never
        /// resampled or altered.</summary>
        public static double[] CutToFirstReturn(double[] table, int minLength, int maxLength,
            out FirstReturnReport report)
        {
            report = new FirstReturnReport();
            report.Path = "refused";
            if (table == null) throw new ArgumentNullException("table");
            int n = table.Length;
            if (n < 16)
                throw new ArgumentException("The cut needs at least 16 samples.");
            double vmin = double.PositiveInfinity, vmax = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (table[i] < vmin) vmin = table[i];
                if (table[i] > vmax) vmax = table[i];
            }
            if (vmax - vmin <= 0) return null;   // constant: nothing to loop

            double strength;
            double period = EstimatePeriod(table, out strength);
            report.Period = period;
            report.Strength = strength;

            bool flatStart = Math.Abs(table[1] - table[0]) <= ExactReturnVolts;
            int firstChange = -1;
            if (flatStart)
            {
                for (int i = 1; i < n; i++)
                {
                    if (Math.Abs(table[i] - table[0]) > ExactReturnVolts) { firstChange = i; break; }
                }
            }
            long flatBudget = Math.Max(8192L, (long)n * 8);
            double bestScore = double.PositiveInfinity;
            int bestS = -1;
            double bestEy = 0, bestEx = 0;

            if (n <= FullScanLimit)
            {
                // Scan in ascending order. Exact-hit counting is used only
                // when the period is unavailable; flat starts additionally
                // require the observed continuation above.
                int exactHits = 0;
                for (int s = 8; s <= n - 2; s++)
                {
                    if (period > 0 && Math.Round(s / period) < 1) continue;
                    if (flatStart && !FlatReturnHasEvidence(table, s, firstChange, period, strength, ref flatBudget))
                        continue;
                    double ey = Math.Abs(table[0] - table[s]);
                    double ex = Math.Abs((table[1] - table[0]) - (table[s + 1] - table[s]));
                    if (ey <= ExactReturnVolts && ex <= ExactReturnVolts)
                    {
                        exactHits++;
                        if (s >= minLength && s <= maxLength)
                        {
                            report.Path = "exact";
                            report.CutLength = s;
                            report.Cycles = period > 0
                                ? (int)Math.Round(s / period) : exactHits;
                            report.DroppedPoints = n - s;
                            report.SeamValueError = ey;
                            report.SeamSlopeError = ex;
                            double[] prefix = new double[s];
                            Array.Copy(table, prefix, s);   // bit-exact — never touched
                            return prefix;
                        }
                    }
                    else if (s >= minLength && s <= maxLength && ey + ex < bestScore)
                    {
                        bestScore = ey + ex;
                        bestS = s;
                        bestEy = ey;
                        bestEx = ex;
                    }
                }
            }
            else
            {
                // the big-table path: the period estimate + the k·P windows
                if (period <= 0) return null;   // unmeasurable and too big to scan
                int kMax = (int)Math.Floor((n - 2) / period);
                for (int k = 1; k <= kMax; k++)
                {
                    int center = (int)Math.Round(k * period);
                    int w = Math.Max(1, (int)Math.Round(0.02 * k * period));
                    int lo = Math.Max(8, center - w), hi = Math.Min(n - 2, center + w);
                    for (int s = lo; s <= hi; s++)
                    {
                        if (s < minLength || s > maxLength) continue;
                        if (flatStart && !FlatReturnHasEvidence(table, s, firstChange, period, strength, ref flatBudget))
                            continue;
                        double ey = Math.Abs(table[0] - table[s]);
                        double ex = Math.Abs((table[1] - table[0]) - (table[s + 1] - table[s]));
                        if (ey <= ExactReturnVolts && ex <= ExactReturnVolts)
                        {
                            report.Path = "exact";
                            report.CutLength = s;
                            report.Cycles = (int)Math.Round(s / period);
                            report.DroppedPoints = n - s;
                            report.SeamValueError = ey;
                            report.SeamSlopeError = ex;
                            double[] prefix = new double[s];
                            Array.Copy(table, prefix, s);
                            return prefix;
                        }
                        if (ey + ex < bestScore)
                        {
                            bestScore = ey + ex;
                            bestS = s;
                            bestEy = ey;
                            bestEx = ex;
                        }
                    }
                }
            }

            // the table's own full length is also a candidate (the no-op)
            if (n >= minLength && n <= maxLength)
            {
                double eyf, exf;
                SeamErrors(table, out eyf, out exf);
                if (bestS < 0 || Math.Abs(eyf) + Math.Abs(exf) <= bestScore)
                {
                    report.Path = "noop";
                    report.CutLength = n;
                    report.Cycles = period > 0 ? (int)Math.Round(n / period) : 1;
                    report.DroppedPoints = 0;
                    report.SeamValueError = Math.Abs(eyf);
                    report.SeamSlopeError = Math.Abs(exf);
                    return table;   // THE SAME ARRAY — not one sample touched
                }
            }

            // the approx path needs a trustworthy structure (the R226 gate)
            if (period <= 0 || strength < 0.75 || bestS < 0 || bestScore > RefuseShare * (vmax - vmin))
                return null;
            report.Path = "approx";
            report.CutLength = bestS;
            report.Cycles = (int)Math.Round(bestS / period);
            report.DroppedPoints = n - bestS;
            report.SeamValueError = bestEy;
            report.SeamSlopeError = bestEx;
            double[] best = new double[bestS];
            Array.Copy(table, best, bestS);
            return best;
        }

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

        // ------------------------------------------------------------------
        // R647 (SL-04): WHAT THE SEAM COSTS, IN THE SPECTRUM
        // ------------------------------------------------------------------
        // An N-point table looping on the DAC is a PERIODIC signal with
        // period N. Its spectrum therefore lives entirely on the k·fs/N
        // grid, and the DFT of ONE period IS that line spectrum — exactly,
        // with no window, no leakage and no estimator in the way. So the
        // price of a seam is not a matter of opinion:
        //
        //   1008 samples, 21 whole cycles  -> ONE line. Worst other line
        //                                     -298.6 dBc: the double's floor.
        //   1024 samples, 21.333 cycles    -> the loop does not play the
        //                                     1000 Hz that was asked for. It
        //                                     plays bin 21 = 984.375 Hz with
        //                                     a spur forest 14.1 dB down.
        //   the same table, crossfaded     -> the step you can SEE is gone
        //                                     and the forest stays: the best
        //                                     window in a fifteen-point sweep
        //                                     buys 6.2 dB, and a window wide
        //                                     enough to do more starts moving
        //                                     the dominant line itself.
        //
        // The honest conclusion, which the product now states instead of
        // implying: the crossfade repairs the PICTURE; only changing the
        // LENGTH repairs the SPECTRUM, and that is exactly the repair that
        // moves the pitch onto the fs/N grid.
        // ------------------------------------------------------------------

        /// <summary>What one loop of a table costs in the spectrum.</summary>
        public sealed class SeamSpurReport
        {
            /// <summary>The table length that was measured.</summary>
            public int Length;
            /// <summary>The dominant line (bin index, k·fs/N).</summary>
            public int PeakBin;
            /// <summary>The dominant line in Hz, or 0 when no sample rate
            /// was supplied.</summary>
            public double PeakFrequencyHz;
            /// <summary>The worst line that is not the peak or one of its
            /// two immediate neighbours (a split tone is one tone, not a
            /// spur).</summary>
            public int WorstSpurBin;
            /// <summary>That line relative to the peak, in dB. More
            /// negative is cleaner; -300 is the arithmetic floor.</summary>
            public double WorstSpurDbc;
            /// <summary>Plain language, for the panel.</summary>
            public string Sentence;
        }

        /// <summary>The largest table this census will transform directly.
        /// A power-of-two length uses the FFT and has no such limit.</summary>
        public const int SpurDirectDftLimit = 8192;

        /// <summary>R647 (SL-04): measure the loop's own line spectrum and
        /// report the worst spur. Pass sampleRateHz = 0 when only the bin
        /// matters. Returns null when the length is neither a power of two
        /// nor small enough for a direct transform — an honest refusal, not
        /// a guess.</summary>
        public static SeamSpurReport MeasureSeamSpur(double[] table, double sampleRateHz)
        {
            if (table == null) throw new ArgumentNullException("table");
            int n = table.Length;
            if (n < 4) throw new ArgumentException("A loop spectrum needs at least 4 samples.");
            double[] power = LinePower(table);
            if (power == null) return null;

            int peak = 1;
            for (int k = 1; k < power.Length; k++) if (power[k] > power[peak]) peak = k;
            int worst = -1;
            for (int k = 1; k < power.Length; k++)
            {
                if (k == peak || k == peak - 1 || k == peak + 1) continue;
                if (worst < 0 || power[k] > power[worst]) worst = k;
            }
            var report = new SeamSpurReport();
            report.Length = n;
            report.PeakBin = peak;
            report.PeakFrequencyHz = sampleRateHz > 0.0 ? peak * sampleRateHz / n : 0.0;
            report.WorstSpurBin = worst < 0 ? 0 : worst;
            double top = power[peak];
            double spur = worst < 0 ? 0.0 : power[worst];
            report.WorstSpurDbc = (top <= 0.0 || spur <= 0.0)
                ? -300.0
                : Math.Max(-300.0, 10.0 * Math.Log10(spur / top));
            report.Sentence = report.WorstSpurDbc <= -250.0
                ? "This table is a single line: looping it costs nothing in the spectrum."
                : "Looping this table plays bin " + peak
                  + (sampleRateHz > 0.0
                     ? " (" + report.PeakFrequencyHz.ToString("0.###",
                           System.Globalization.CultureInfo.InvariantCulture) + " Hz)"
                     : "")
                  + " with a worst spur "
                  + (-report.WorstSpurDbc).ToString("0.0",
                        System.Globalization.CultureInfo.InvariantCulture)
                  + " dB down. A crossfade repairs the step you can see, not this; "
                  + "only a whole-cycle length removes it, and that moves the pitch "
                  + "onto the fs/N grid.";
            return report;
        }

        /// <summary>R647 (SL-04): the crossfade window, out of the standard
        /// ladder, that leaves the lowest worst spur — with the number, so
        /// the choice is measured instead of assumed. Returns -1 when the
        /// spectrum cannot be measured (see MeasureSeamSpur).</summary>
        public static int BestCrossfadeWindow(double[] table, out double worstSpurDbc)
        {
            if (table == null) throw new ArgumentNullException("table");
            worstSpurDbc = 0.0;
            int n = table.Length;
            if (n < 8) return -1;
            int[] ladder = new int[] { 1, 2, 4, 8, 16, 24, 32, 48, 64, 96, 128, 192, 256, 384, 512 };
            int bestWindow = -1;
            double best = double.PositiveInfinity;
            for (int i = 0; i < ladder.Length; i++)
            {
                int w = ladder[i];
                if (w >= n) break;
                SeamSpurReport report = MeasureSeamSpur(Crossfade(table, w), 0.0);
                if (report == null) return -1;
                if (report.WorstSpurDbc < best) { best = report.WorstSpurDbc; bestWindow = w; }
            }
            if (bestWindow < 0) return -1;
            worstSpurDbc = best;
            return bestWindow;
        }

        /// <summary>|X[k]|² of one loop. The FFT when the length allows it,
        /// a direct transform for a small odd length, null when neither.</summary>
        private static double[] LinePower(double[] table)
        {
            int n = table.Length;
            if (FftEngine.IsPowerOfTwo(n))
            {
                var re = new double[n / 2 + 1];
                var im = new double[n / 2 + 1];
                FftEngine.RealForward(table, re, im);
                var p = new double[n / 2 + 1];
                for (int k = 0; k < p.Length; k++) p[k] = re[k] * re[k] + im[k] * im[k];
                p[0] = 0.0;
                return p;
            }
            if (n > SpurDirectDftLimit) return null;
            int bins = n / 2 + 1;
            var power = new double[bins];
            // A spur floor is only meaningful if the TRANSFORM's own floor
            // is below it, so the angle is computed fresh from a reduced
            // argument instead of rotated forward. A rotation recurrence
            // measured -287 dBc on the 1008-sample fixture where this
            // measures -297 and an FFT measures -298.6: ten decibels of the
            // "spur" would have been the measuring instrument.
            for (int k = 1; k < bins; k++)
            {
                double re = 0.0, im = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double theta = -2.0 * Math.PI * (((long)k * i) % n) / n;
                    double v = table[i];
                    re += v * Math.Cos(theta);
                    im += v * Math.Sin(theta);
                }
                power[k] = re * re + im * im;
            }
            return power;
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
