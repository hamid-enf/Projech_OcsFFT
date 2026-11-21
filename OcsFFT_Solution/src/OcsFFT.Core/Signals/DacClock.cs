// =====================================================================
// ENF OcsFFT — Core / Signals / DacClock.cs
// ---------------------------------------------------------------------------
// R230 — THE H7 CLOCK TRUTH (ENF: «سیگنال DAC تولید کنیم توی خروجی... هم
// فرکانسمون پیوسته در بیاد و هم دقیق؛ چیزی که اینجا به دست میاریم همون
// باشه که توی سخت‌افزار می‌بینیم. اول تحقیق کن DAC و قواعدش رو بفهم»).
//
// THE RESEARCHED LAWS (STM32H743IIT6, the canonical waveform engine):
//   TIM6/TIM7 (APB1) TRGO on update  ->  the DAC trigger
//   circular half-word DMA            ->  DHR12R1 (12-bit right-aligned)
//   fs = TIMxCLK / ((PSC+1)·(ARR+1))  —  PSC and ARR are 16-bit registers
//   H743 @ 480 MHz SYSCLK: APB1 = 120 MHz -> TIMxCLK = 240 MHz
//   f  = K · fs / S                    —  S = the seamless loop's points
//                                        (the R229 first-return cut), K =
//                                        its whole cycles; S/K is the
//                                        signal's own samples-per-cycle,
//                                        INVARIANT to which return was cut
//   d  = K·TIMxCLK/(S·f*)             —  EXACT iff d is a positive integer
//                                        that factors into two 16-bit
//                                        values (the prime 65537 cannot:
//                                        the timer has no such divider)
//   NDTR (the DMA count) is 16-bit    —  the table must be <= 65,535 points
//   the 12-bit DAC is specified to 1 Msps (AN4566) and the H743's output
//   buffer settles a full-scale step in ~1.7 µs typ — fs above 1 MHz gets
//   the honest warning, never silence
//   the pin is a ZERO-ORDER-HOLD staircase: the fundamental comes out
//   × sinc(f/fs) and the images live at n·fs ± f
//
// THE SOLVER: d_ideal = K·TIMxCLK/(S·f*). An integer that factors ->
// EXACT (the error is identically zero — every term is an integer);
// otherwise the nearest factorable d with the error reported in
// mHz/ppm honestly (the clock's granularity — the fix is a different
// TIMxCLK or a different table length, NEVER bent data). Twin:
// tools/mirrors/mirror_r230.py (18/18).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    public static class DacClock
    {
        /// <summary>The STM32H7 DAC waveform program: everything the firmware
        /// needs, and everything the editor must tell the truth about.</summary>
        public sealed class DacClockPlan
        {
            /// <summary>"exact" (the error is identically zero), "approx"
            /// (the best factorable divider, error reported), "refused".</summary>
            public string Path;
            /// <summary>The honest refusal reason (empty when not refused).</summary>
            public string Refusal;
            public double TimclkHz;
            public double TargetHz;
            /// <summary>S: the seamless loop's points (the DMA table length).</summary>
            public int LoopLength;
            /// <summary>K: the whole cycles in the loop.</summary>
            public int Cycles;
            /// <summary>The TIM6 prescaler to load (PSC register).</summary>
            public int Psc;
            /// <summary>The TIM6 autoreload to load (ARR register).</summary>
            public int Arr;
            /// <summary>The sample clock the timer produces.</summary>
            public double Fs;
            /// <summary>The output frequency the pin will actually play.</summary>
            public double Fout;
            public double ErrorHz;
            public double ErrorPpm;
            /// <summary>fs is above the DAC's 1 Msps spec — full-scale steps
            /// will not settle (the H743 buffer needs ~1.7 µs typ).</summary>
            public bool RateAboveSpec;
            /// <summary>S × 2 bytes — the circular DMA payload.</summary>
            public int DmaBytes;
            /// <summary>R666 (SL-05): the ZERO-ORDER-HOLD amplitude droop at
            /// the output frequency, in dB (always ≤ 0). The pin holds each
            /// code for one sample period, so the staircase multiplies the
            /// spectrum by sinc(f/fs) = sin(πf/fs)/(πf/fs). The FREQUENCY
            /// solver here is exact to 0 ppm and said so; the AMPLITUDE was
            /// never mentioned at all, so a tone the planner called perfect
            /// could come out of the pin several tenths of a dB low.</summary>
            public double ZohDroopDb;
            /// <summary>The linear ZOH gain at Fout: sinc(Fout/Fs), in (0, 1].</summary>
            public double ZohGain;
            /// <summary>R666 (SL-05): the pre-emphasis the TABLE would need
            /// to cancel the droop at Fout — 1/ZohGain. Above 1 it costs
            /// headroom: a full-scale table cannot be pre-compensated, and
            /// this says by how much it would have to shrink first.</summary>
            public double ZohPrecompGain;
            /// <summary>The first ZOH image, at Fs − Fout. It is real, it is
            /// in the output, and it is attenuated by sinc of ITS OWN
            /// frequency — not filtered away by anything on the board.</summary>
            public double FirstImageHz;
            /// <summary>The first image's own ZOH attenuation, in dB.</summary>
            public double FirstImageDb;
            /// <summary>R666 (SL-05): THE COUPLED CEILING. The table length S
            /// and the rate ceiling are one constraint, not two: Fout =
            /// K·Fs/S, so a longer table buys resolution and SPENDS
            /// frequency. This is the highest Fout this S and K can reach
            /// with Fs at or below the DAC's 1 Msps spec.</summary>
            public double MaxInSpecFoutHz;
        }


        /// <summary>The DMA count register (NDTR) is 16-bit: the table may
        /// not exceed 65,535 points.</summary>
        public const int NdtrMax = 65535;
        /// <summary>PSC+1 and ARR+1 are 16-bit values (1..65536).</summary>
        public const int TimerMax = 65536;
        /// <summary>The 12-bit DAC is specified to 1 Msps with its output
        /// buffer enabled (AN4566: full-scale settling ~1.7 µs typ).</summary>
        public const double SpecMaxFs = 1e6;
        /// <summary>Opt-in-by-frequency buffered planning extension for high
        /// tones: this is NOT a characterised analog bandwidth. The firmware
        /// can pace faster, but above 1 MS/s the buffer may not settle.
        /// Cap at 2 MS/s to permit 70/100 kHz with >=16 points/cycle
        /// without needlessly driving the buffered analog path at 24 MS/s.</summary>
        public const double BufferedHighFrequencyFs = 2e6;
        public static double BufferedPlanningCeiling(double frequencyHz)
        {
            return frequencyHz > SpecMaxFs / 16.0
                ? BufferedHighFrequencyFs : SpecMaxFs;
        }
        /// <summary>Maximum STM32H743 DAC DMA update rate when the firmware
        /// bypasses the internal output buffer (MODE=010) and enables HFSEL
        /// for APB1=120 MHz (>80 MHz): 24 MS/s (240 MHz / 10), unlocking
        /// high-speed waveforms > 100 kHz up to ~1.5 MHz.</summary>
        public const double MaxHardwareFs = 24.0e6;

        /// <summary>Solve the integer clock law for the target frequency:
        /// d = K·TIMxCLK/(S·f*) must be a positive integer that factors
        /// into (PSC+1)·(ARR+1). The reported error is in the numerical
        /// model; actual clock accuracy and pin behaviour require a device test.</summary>
        public static DacClockPlan Solve(double timclkHz, double targetHz,
            int loopLength, int cycles)
        {
            DacClockPlan plan = new DacClockPlan();
            plan.Path = "refused";
            plan.TimclkHz = timclkHz;
            plan.TargetHz = targetHz;
            plan.LoopLength = loopLength;
            plan.Cycles = cycles;
            if (loopLength < 16)
            {
                plan.Refusal = "the loop needs at least 16 points";
                return plan;
            }
            if (loopLength > NdtrMax)
            {
                plan.Refusal = "the loop (" + loopLength.ToString("N0") + " points) exceeds the DMA's 16-bit NDTR ("
                    + NdtrMax.ToString("N0") + ")";
                return plan;
            }
            if (!(targetHz > 0) || double.IsInfinity(targetHz)
                || !(timclkHz > 0) || double.IsInfinity(timclkHz) || cycles < 1)
            {
                plan.Refusal = "the target, the clock and the cycle count must be finite and positive";
                return plan;
            }

            double dIdeal = (timclkHz / targetHz) * (cycles / (double)loopLength);
            if (dIdeal < 1)
            {
                plan.Refusal = "the target is above the loop's ceiling (f* > K·TIMxCLK/S = "
                    + (cycles * timclkHz / loopLength).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " Hz)";
                return plan;
            }
            if (dIdeal > int.MaxValue - 8)
            {
                // a divider past 2^31 means fs < TIMxCLK/2^31 (0.11 Hz at 240 MHz)
                // — beyond the timer's practical integer reach; refuse honestly
                plan.Refusal = "the target is below the timer's integer reach (d > 2^31)";
                return plan;
            }

            var singleUseCache = new Dictionary<int, int[]>(8);
            return SolveCore(timclkHz, targetHz, loopLength, cycles,
                singleUseCache);
        }

        /// <summary>R107 (S17c-01): the d-scan body with the FACTOR CACHE —
        /// Solve's public shape (a fresh cache per call) and SelectPoints'
        /// sweep (one cache for every N) share this core.</summary>
        private static DacClockPlan SolveCore(double timclkHz, double targetHz,
            int loopLength, int cycles, Dictionary<int, int[]> factorCache)
        {
            // R113 (the compile round): SolveCore builds ITS OWN plan — the
            // R107 split carried the old Solve's assignments over but lost
            // the construction on the way (the compiler said CS0103 twelve
            // times, the dotnet-less battery could not). The identity
            // fields ride the core's result too, so SelectPoints' sweep
            // sees the same face Solve's callers always did.
            DacClockPlan plan = new DacClockPlan();
            plan.Path = "refused";
            plan.TimclkHz = timclkHz;
            plan.TargetHz = targetHz;
            plan.LoopLength = loopLength;
            plan.Cycles = cycles;
            // SelectPoints calls this core directly, so repeat the public
            // validation before any floating-point-to-int conversion.
            if (loopLength < 16 || loopLength > NdtrMax || cycles < 1
                || !(timclkHz > 0) || double.IsInfinity(timclkHz)
                || !(targetHz > 0) || double.IsInfinity(targetHz))
            {
                plan.Refusal = "the loop, clock, target and cycle count are outside the finite supported range";
                return plan;
            }
            double ratio = cycles / (double)loopLength;
            double dIdeal = (timclkHz / targetHz) * ratio;
            if (!(dIdeal >= 1) || double.IsInfinity(dIdeal) || dIdeal > int.MaxValue - 8)
            {
                plan.Refusal = "the target is outside the timer's supported integer divider reach";
                return plan;
            }
            int d0 = (int)Math.Round(dIdeal);
            double bestErr = double.PositiveInfinity;
            int bestD = -1;
            for (int off = -2; off <= 2; off++)
            {
                int d = d0 + off;
                if (d < 1) continue;
                int a, b;
                if (!TryFactor16Cached(d, factorCache, out a, out b)) continue;
                double err = Math.Abs((timclkHz / d) * ratio - targetHz);
                if (err < bestErr) { bestErr = err; bestD = d; }
                if (err == 0) break;
            }

            // The five-divisor shortcut is safe only when even the nearest
            // unexamined integer on BOTH sides cannot improve the result.
            // Frequency is monotone on each side of dIdeal. If that bound
            // fails, examine the two adjacent ARR candidates for every PSC;
            // this bounded fallback covers all representable register pairs.
            double below = d0 > 3 ? Math.Abs((timclkHz / (d0 - 3)) * ratio - targetHz) : double.PositiveInfinity;
            double above = Math.Abs((timclkHz / (d0 + 3)) * ratio - targetHz);
            if (bestD < 0 || below < bestErr || above < bestErr)
            {
                for (int a = 1; a <= TimerMax; a++)
                {
                    int maxB = Math.Min(TimerMax, int.MaxValue / a);
                    if (maxB < 1) break;
                    double idealB = dIdeal / a;
                    int lower = idealB < 1 ? 1 : (idealB >= maxB ? maxB : (int)Math.Floor(idealB));
                    int upper = Math.Min(maxB, lower + 1);
                    for (int b = lower; b <= upper; b++)
                    {
                        int d = (int)((long)a * b);
                        double err = Math.Abs((timclkHz / d) * ratio - targetHz);
                        if (err < bestErr) { bestErr = err; bestD = d; }
                    }
                }
            }
            int bestA, bestB;
            if (bestD < 1 || !TryFactor16Cached(bestD, factorCache, out bestA, out bestB))
            {
                plan.Refusal = "no representable finite timer divider was found";
                return plan;
            }
            double bestFs = timclkHz / bestD;
            double bestF = bestFs * ratio;
            // "Exact" is reserved for a zero numerical frequency error.
            // Half a divider step is NOT an exact divider (997 Hz is a
            // counterexample); do not advertise a nonzero residual as 0 ppm.
            plan.Path = bestF == targetHz ? "exact" : "approx";
            plan.Psc = bestA - 1;
            plan.Arr = bestB - 1;
            plan.Fs = bestFs;
            plan.Fout = bestF;
            plan.ErrorHz = bestF - targetHz;
            plan.ErrorPpm = (bestF - targetHz) / targetHz * 1e6;
            plan.RateAboveSpec = bestFs > SpecMaxFs;
            plan.DmaBytes = loopLength * 2;
            // R666 (SL-05): the amplitude half of the contract. The solver
            // above is about WHEN the samples come out; none of it says
            // anything about HOW BIG they are once the pin has held each
            // one for a whole sample period. At 10 samples per cycle the
            // fundamental is already 0.144 dB down, at 4 samples 0.91 dB,
            // at 2.5 samples 2.42 dB -- and the planner used to call all
            // three "exact".
            if (bestFs > 0.0 && plan.Fout > 0.0)
            {
                // ONE owner for the sinc law: DacClock.ZohGain, the same
                // method the editor already calls. The plan does not get a
                // private copy of it.
                plan.ZohGain = ZohGain(plan.Fout, bestFs);
                plan.ZohDroopDb = plan.ZohGain > 0.0
                    ? 20.0 * Math.Log10(plan.ZohGain) : double.NegativeInfinity;
                plan.ZohPrecompGain = plan.ZohGain > 0.0 ? 1.0 / plan.ZohGain : double.PositiveInfinity;
                plan.FirstImageHz = bestFs - plan.Fout;
                double imageGain = ZohGain(plan.FirstImageHz, bestFs);
                plan.FirstImageDb = imageGain > 0.0
                    ? 20.0 * Math.Log10(imageGain) : double.NegativeInfinity;
            }
            else
            {
                plan.ZohGain = double.NaN;
                plan.ZohDroopDb = double.NaN;
                plan.ZohPrecompGain = double.NaN;
                plan.FirstImageHz = double.NaN;
                plan.FirstImageDb = double.NaN;
            }
            // R666 (SL-05): the table length and the rate ceiling are ONE
            // constraint. Fout = K·Fs/S, so growing the table to buy
            // resolution spends the frequency ceiling in the same breath.
            plan.MaxInSpecFoutHz = loopLength > 0
                ? (double)cycles * SpecMaxFs / loopLength : double.NaN;
            return plan;
        }

        /// <summary>Lower bound before factoring: evaluate the integer
        /// dividers surrounding the ideal real-valued divider. Frequency is
        /// monotone on either side; the extra neighbours protect against
        /// rounding at the integer boundary. Infinity means unreachable.</summary>
        private static double BestIntegerError(double timclkHz, double targetHz, int loopLength)
        {
            double ratio = 1.0 / loopLength;
            double ideal = (timclkHz / targetHz) * ratio;
            if (!(ideal >= 1) || double.IsInfinity(ideal) || ideal > int.MaxValue - 8)
                return double.PositiveInfinity;
            int center = (int)Math.Floor(ideal);
            double best = double.PositiveInfinity;
            for (int off = -1; off <= 2; off++)
            {
                int d = center + off;
                if (d < 1) continue;
                double error = Math.Abs((timclkHz / d) * ratio - targetHz);
                if (error < best) best = error;
            }
            return best;
        }

        /// <summary>R107 (S17c-01): TryFactor16 behind the pure-function
        /// memo (null in the cache = no factorization; the array carries
        /// a and b).</summary>
        private static bool TryFactor16Cached(int d, Dictionary<int, int[]> cache,
            out int a, out int b)
        {
            int[] hit;
            if (cache.TryGetValue(d, out hit))
            {
                if (hit == null) { a = 0; b = 0; return false; }
                a = hit[0];
                b = hit[1];
                return true;
            }
            int fa, fb;
            bool ok = TryFactor16(d, out fa, out fb);
            cache[d] = ok ? new[] { fa, fb } : null;
            a = fa;
            b = fb;
            return ok;
        }

        /// <summary>The balanced 16-bit factorization a·b = d (PSC+1 = a,
        /// ARR+1 = b), scanning outward from √d. False when no divisor fits
        /// both 16-bit registers (the prime 65537, for instance).</summary>
        public static bool TryFactor16(int d, out int a, out int b)
        {
            a = 0; b = 0;
            // d is an int: it can never exceed TimerMax*TimerMax = 2^32 (the
            // old comparison against a long constant was dead code — CS0652)
            if (d < 1) return false;
            // (long) casts: d + 65535 can overflow int near int.MaxValue
            int lo = Math.Max(1, (int)(((long)d + TimerMax - 1) / TimerMax));   // ceil(d/65536)
            int root = (int)Math.Sqrt(d);
            for (int cand = root; cand >= lo; cand--)
            {
                if (d % cand == 0) { a = cand; b = d / cand; return true; }
            }
            for (int cand = root + 1; cand <= TimerMax; cand++)
            {
                if (d % cand == 0) { a = cand; b = d / cand; return true; }
            }
            return false;
        }

        /// <summary>Quantize the loop to the DAC's 12-bit codes using the
        /// full span (the standard AWG practice): the table's own
        /// [min..max] maps to 0..4095. Returns the codes; lsbVolts and
        /// worstVolts are in the table's own units (the worst deviation of
        /// the quantized pin table from the authored shape).</summary>
        public static int[] Quantize12(double[] table, out double lsbVolts, out double worstVolts)
        {
            lsbVolts = 0; worstVolts = 0;
            if (table == null || table.Length == 0) return new int[0];
            double vmin = double.PositiveInfinity, vmax = double.NegativeInfinity;
            for (int i = 0; i < table.Length; i++)
            {
                if (table[i] < vmin) vmin = table[i];
                if (table[i] > vmax) vmax = table[i];
            }
            double span = vmax - vmin;
            if (span <= 0) return new int[table.Length];
            // R107 (S17c-03, his V2 audit): ONE convention — the reported
            // LSB is the ACTUAL code step. The codes are built with the
            // 4095 full-span convention (code k maps back to vmin +
            // k*span/4095 — the standard AWG practice, the table's own
            // [min..max] on 0..4095), so the step between consecutive
            // codes is span/4095; the old span/4096 report was a 0.024%
            // lie beside its own back-map.
            lsbVolts = span / 4095.0;
            var codes = new int[table.Length];
            double worst = 0;
            for (int i = 0; i < table.Length; i++)
            {
                codes[i] = (int)Math.Round((table[i] - vmin) / span * 4095.0);
                double back = vmin + codes[i] * span / 4095.0;
                double err = Math.Abs(table[i] - back);
                if (err > worst) worst = err;
            }
            worstVolts = worst;
            return codes;
        }

        /// <summary>The zero-order-hold gain at f when the samples play at
        /// fs: sin(π·f/fs)/(π·f/fs) — the pin's staircase attenuates the
        /// fundamental by this factor (and nulls it exactly at fs).</summary>
        public static double ZohGain(double frequencyHz, double sampleRateHz)
        {
            if (frequencyHz <= 0 || sampleRateHz <= 0) return 0;
            double x = Math.PI * frequencyHz / sampleRateHz;
            if (x < 1e-12) return 1;
            return Math.Sin(x) / x;
        }

        // ==================================================================
        // R282m: THE AWG PLANNER (his Phase-3/4 order — «هر دو دک» + «خیلی
        // روی محاسبات دقت به خرج بده»). The smart point selector, the
        // phase-based shape generator and the DAC code encoder — the same
        // numbers the firmware will obey, in Core, console-tested.
        // ==================================================================

        /// <summary>The analytic shapes the panel can send straight to the
        /// pin. Generated PHASE-BASED (x[i] = f(2·pi·i/N), i = 0..N-1):
        /// one period in N samples, NO duplicated endpoint — the wrap
        /// x[N-1] -> x[0] supplies the closing step (the R229 law: the
        /// samples are never bent, the exactness lives in the clock).</summary>
        public enum WaveShapeKind
        {
            Sine = 0,
            Square = 1,
            Triangle = 2,
            Sawtooth = 3
        }

        /// <summary>The shape's honest quality floor — the smallest N that
        /// still draws the shape recognisably (his prompt's §7: a sine is
        /// cheap, edges are placement-critical, arbitrary tables want all
        /// the points they were authored with).</summary>
        public static int QualityFloor(WaveShapeKind shape)
        {
            switch (shape)
            {
                case WaveShapeKind.Sine: return 64;
                case WaveShapeKind.Square: return 128;
                case WaveShapeKind.Triangle: return 128;
                default: return 128;   // sawtooth: the wrap IS the shape
            }
        }

        /// <summary>Generate one period of a shape as VOLTS (amplitude and
        /// offset applied — the §18 law: shape, frequency, amplitude,
        /// offset are independent knobs; the frequency lives in the clock,
        /// never in the samples). The historical triangle begins at +1,
        /// opposite the zero-phase SignalGenerator triangle (-1). This helper
        /// does not band-limit square, triangle or sawtooth harmonics.</summary>
        public static double[] GenerateShape(WaveShapeKind shape, int points,
            double amplitudeVolts, double offsetVolts)
        {
            if (points < 16 || points > NdtrMax)
            {
                throw new ArgumentOutOfRangeException("points", "the table needs 16.." + NdtrMax + " points");
            }
            var table = new double[points];
            for (int i = 0; i < points; i++)
            {
                double p = (double)i / points;   // phase 0..<1
                double x;
                switch (shape)
                {
                    case WaveShapeKind.Sine:
                        x = Math.Sin(2.0 * Math.PI * p);
                        break;
                    case WaveShapeKind.Square:
                        // 50% duty; the edge falls BETWEEN samples (i = n/2
                        // is already low; the placement is sample-exact)
                        x = p < 0.5 ? 1.0 : -1.0;
                        break;
                    case WaveShapeKind.Triangle:
                        x = 4.0 * Math.Abs(p - 0.5) - 1.0;   // +1 at p=0, -1 at p=0.5, +1 at wrap
                        break;
                    default:   // Sawtooth
                        x = 2.0 * p - 1.0;                    // -1 .. +1, the wrap IS the flyback
                        break;
                }
                table[i] = offsetVolts + amplitudeVolts * x;
            }
            return table;
        }

        /// <summary>The DAC code encoder: volts -> the 12-bit right-aligned
        /// code (DHR12R). code = round(v/Vref × 4096), clamped 0..4095 —
        /// every clamp is COUNTED, never silent (his §20: clipping is
        /// validation, not a surprise on the pin).</summary>
        public static ushort[] EncodeCodes(double[] voltsTable, double vref,
            out int clippedCount)
        {
            return EncodeCodes(voltsTable, vref, 12, out clippedCount);
        }

        /// <summary>R282p (his «کانفیگ دک چند بیتی باشه و محاسباتش هم باید
        /// درست در نظر بگیری» order): the DAC's EFFECTIVE resolution. The
        /// silicon is 12-bit (DHR12Rx) — fewer bits quantize harder:
        /// code = round(v/Vref × 2^bits) clamped to 0..2^bits−1, then
        /// shifted left so the smaller scale still sweeps the pin's FULL
        /// 0..4095 range (an 8-bit table plays the same amplitudes, one
        /// 16×-coarser step: LSB = Vref/2^bits, SQNR = 6.02·bits + 1.76 dB).
        /// Every clamp is COUNTED (the R282m law). THE FREQUENCY NEVER
        /// DEPENDS ON THE BITS — the pacing timer makes it (his
        /// «این روی محاسبات فرکانسی هم تاثیر میذاره»: the bits set the
        /// noise floor, never the tone — stated, not faked).</summary>
        public static ushort[] EncodeCodes(double[] voltsTable, double vref, int bits,
            out int clippedCount)
        {
            if (voltsTable == null) throw new ArgumentNullException("voltsTable");
            if (voltsTable.Length < 16 || voltsTable.Length > NdtrMax)
            {
                throw new ArgumentOutOfRangeException("voltsTable", "the table needs 16.." + NdtrMax + " samples");
            }
            if (!(vref > 0)) throw new ArgumentOutOfRangeException("vref");
            if (bits < 1 || bits > 12)
            {
                throw new ArgumentOutOfRangeException("bits",
                    "the DAC's effective resolution runs 1..12 bits (the silicon is 12).");
            }
            clippedCount = 0;
            int levels = 1 << bits;
            int shift = 12 - bits;
            var codes = new ushort[voltsTable.Length];
            for (int i = 0; i < voltsTable.Length; i++)
            {
                // R78 (S17c-02, his V2 audit): a non-finite sample is
                // CLIPPED and COUNTED, never a silent cast — Math.Round(NaN)
                // is NaN, NaN fails both clamps below, and the unchecked
                // (int)NaN silently played code 0 while the clip counter
                // said nothing (the ±Inf samples were always clamped and
                // counted; only NaN was silent).
                double v = voltsTable[i];
                if (double.IsNaN(v))
                {
                    codes[i] = 0;
                    clippedCount++;
                    continue;
                }
                if (double.IsInfinity(v))
                {
                    codes[i] = (ushort)(((v < 0 ? 0 : levels - 1)) << shift);
                    clippedCount++;
                    continue;
                }
                double code = Math.Round(v / vref * levels);
                if (code < 0) { code = 0; clippedCount++; }
                else if (code > levels - 1) { code = levels - 1; clippedCount++; }
                codes[i] = (ushort)(((int)code) << shift);
            }
            return codes;
        }

        /// <summary>The smart point selector's verdict.</summary>
        public sealed class PointSelection
        {
            public bool Ok;
            public string Refusal;
            public int Points;
            public DacClockPlan Plan;
            /// <summary>The frequency wall forced N below the shape's
            /// quality floor — the plan is honest, the shape is coarser
            /// than the shape deserves (the note says the numbers).</summary>
            public bool BelowFloor;
            public int QualityFloor;
            public string Note;
            /// <summary>R700 (the DAC maths audit): how many WHOLE cycles
            /// of the shape the selected table holds. 1 for every
            /// single-cycle selection (the old law); above 1 when the
            /// only exact divider at this frequency is a multi-cycle loop
            /// — Fout = Cycles · fs / Points. A caller that emits the
            /// table MUST put this many complete periods into it.</summary>
            public int Cycles = 1;
        }

        /// <summary>R700: how many whole cycles a table of <paramref name="points"/>
        /// may carry before the shape degrades below its quality floor —
        /// Fout = K·fs/N, so the samples per cycle fall as K rises. At
        /// least one cycle, never more than half the table.</summary>
        private static int KMaxFor(int points, int qualityFloor)
        {
            int floor = Math.Max(4, qualityFloor);
            int kMax = points / floor;
            if (kMax < 1) kMax = 1;
            if (kMax > points / 2) kMax = Math.Max(1, points / 2);
            if (kMax > 64) kMax = 64;      // the divisor reach is bounded anyway
            return kMax;
        }

        /// <summary>Check the waveform actually transmitted (after calibration,
        /// clipping and quantization). The circular wrap must be no sharper than
        /// an ordinary step inside the table, allowing two DAC LSB for rounding.
        /// Intentional square-wave edges are allowed; an EXTRA wrap cliff is not.</summary>
        public static bool HasContinuousCodeSeam(ushort[] codes)
        {
            if (codes == null || codes.Length < 16) return false;
            int maxStep = 0;
            for (int i = 1; i < codes.Length; i++)
            {
                int step = Math.Abs((int)codes[i] - codes[i - 1]);
                if (step > maxStep) maxStep = step;
            }
            int wrap = Math.Abs((int)codes[0] - codes[codes.Length - 1]);
            return wrap <= 1.05 * maxStep + 2.0;
        }

        /// <summary>Choose a high-resolution periodic DMA table for an already-identified
        /// K-cycle loop. Keep K intact: changing N without changing K would change
        /// the pitch. Prefer an exact divider within 5% of the maximum N;
        /// otherwise choose the largest candidate within 50 ppm or the
        /// lowest-error fallback. Never exceed the selected output path's
        /// ACTUAL sample rate. The small search window also catches nearby exact
        /// divider lengths (e.g. 4000 instead of 4096 at K=6, 1 kHz).</summary>
        public static DacClockPlan SelectQualityLoop(double timclkHz, double targetHz,
            int cycles, int maxPoints, double maxSampleRateHz)
        {
            if (cycles < 1 || maxPoints < 16 || !(maxSampleRateHz > 0)
                || double.IsNaN(maxSampleRateHz) || double.IsInfinity(maxSampleRateHz)
                || !(targetHz > 0) || double.IsNaN(targetHz) || double.IsInfinity(targetHz))
                return new DacClockPlan { Path = "refused", Refusal = "Invalid frequency, cycles, table size or DAC rate ceiling." };
            int minimum = (int)Math.Min(int.MaxValue, Math.Max(16L, 16L * cycles));
            double upper = Math.Floor(maxSampleRateHz * cycles / targetHz);
            int cap = (int)Math.Min(Math.Min(maxPoints, 4096), Math.Min(int.MaxValue, upper));
            if (cap < minimum)
                return new DacClockPlan { Path = "refused", Refusal = "No continuous loop with at least 16 points per cycle fits the selected DAC buffer rate; reduce frequency or select the unbuffered output path with a suitable high-Z load." };
            DacClockPlan fallback = null;
            DacClockPlan preferred = null;
            int exactWindow = Math.Max(16, cap / 20); // spend <=5% of N for 0-ppm timing
            int end = Math.Max(minimum, cap - 512);
            for (int n = cap; n >= end; n--)
            {
                DacClockPlan candidate = Solve(timclkHz, targetHz, n, cycles);
                if (candidate.Path == "refused" || candidate.Fs > maxSampleRateHz
                    || candidate.Fs > MaxHardwareFs) continue;
                if (candidate.Path == "exact" && n >= cap - exactWindow) return candidate;
                if (preferred == null && Math.Abs(candidate.ErrorPpm) <= 50.0) preferred = candidate;
                if (fallback == null || Math.Abs(candidate.ErrorPpm) < Math.Abs(fallback.ErrorPpm))
                    fallback = candidate;
            }
            return preferred ?? fallback ?? new DacClockPlan { Path = "refused", Refusal = "No timer divider fits the selected DAC sample-rate ceiling." };
        }

        /// <summary>THE SMART N SELECTOR (his §4/§5/§6): choose the points
        /// per cycle for an ANALYTIC shape at a target frequency. The law:
        /// (1) prefer an EXACT clock (error identically zero) — the 240 MHz
        /// timer's divisor wealth makes one almost always exist;
        /// (2) among equals prefer the SMALLEST N that still meets the
        /// shape's quality floor (less memory, less DMA, faster retune);
        /// (3) never exceed the DAC's 1 Msps spec when a within-spec
        /// candidate exists; (4) when the frequency wall forces N below the
        /// floor, take the LARGEST N available and SAY so. The capability
        /// numbers (min/max points) are ARGUMENTS — never UI constants
        /// (his §5: the backend owns its caps).</summary>
        public static PointSelection SelectPoints(double timclkHz, double targetHz,
            WaveShapeKind shape, int minPoints, int maxPoints)
        {
            var sel = new PointSelection();
            sel.QualityFloor = QualityFloor(shape);
            int minimum = Math.Max(16, minPoints);
            int floor = Math.Max(minimum, sel.QualityFloor);
            // Hardware capability and NDTR are hard bounds, including in the
            // below-quality-floor fallback. Never promote a max below 16.
            int cap = Math.Min(maxPoints, NdtrMax);
            if (minimum > cap)
            {
                sel.Refusal = "the capability window is empty (min " + minimum + ", max " + cap + ")";
                return sel;
            }
            if (!(targetHz > 0) || double.IsInfinity(targetHz)
                || !(timclkHz > 0) || double.IsInfinity(timclkHz))
            {
                sel.Refusal = "the target and the clock must be finite and positive";
                return sel;
            }

            // regime 0: buffered in-spec (<= 1 MS/s); regime 1: unbuffered high-speed
            // (<= 24 MS/s) when targetHz exceeds the 1 MS/s buffered envelope (>62.5 kHz,
            // e.g. 100 kHz..1.5 MHz). Within each regime, pass 0 searches [floor..cap]
            // ascending and pass 1 falls back to [minimum..floor-1] descending.
            for (int regime = 0; regime < 2; regime++)
            {
                double rateLimitHz = regime == 0 ? SpecMaxFs : MaxHardwareFs;
                // Below the buffered envelope an overspec actual clock is
                // not a substitute for an unreachable in-spec request.
                if (regime == 1 && targetHz <= SpecMaxFs / 16.0) break;
                if (regime == 1 && minimum * targetHz > rateLimitHz) break;
                for (int pass = 0; pass < 2; pass++)
                {
                    int lo = pass == 0 ? floor : minimum;
                    int hi = pass == 0 ? cap : Math.Min(cap, floor - 1);
                    if (hi < lo) continue;
                    DacClockPlan best = null;
                    int bestN = 0;
                    int from = pass == 0 ? lo : hi;
                    int to = pass == 0 ? hi : lo;
                    int step = pass == 0 ? 1 : -1;
                    var factorCache = new Dictionary<int, int[]>(16);
                    // R700: the multi-cycle sweep is the expensive half (a
                    // SolveCore per (N,K)); a hard budget keeps the UI sweep
                    // interactive while still finding the exact loop at the
                    // coarse-divider frequencies the fix exists for.
                    int multiBudget = 4096; // includes N=480,K=7 for 350 kHz exact loop
                    for (int n = from; pass == 0 ? n <= to : n >= to; n += step)
                    {
                        // R700 (his 0.1..0.5 % high-frequency bench error):
                        // K used to be nailed to 1. The divider one cycle can
                        // reach is d = TIMCLK/(Fout·N) — at 350 kHz with N=64
                        // that is 10.7, so ONE ARR count is worth ~9 % and the
                        // best of the five neighbours still lands ~0.3 % off.
                        // A multi-cycle LUT (K whole cycles in N points, the
                        // DMA loop restarted every K periods) multiplies the
                        // reachable dividers by K: at 350 kHz, N=480 / K=7
                        // gives d = 10 and 68.6 points/cycle — 0 ppm while
                        // respecting the 64-point sine quality floor. The K sweep is
                        // entered ONLY where K=1 is coarse (a wide divider is
                        // already exact to the last ppm, and the sweep is the
                        // expensive part), and it is capped so a UI sweep
                        // stays interactive.
                        // R700: this bound only prunes N once the plan in
                        // hand is already good (<= 50 ppm). In the coarse
                        // regime it used to prune the very N values whose
                        // multi-cycle loop is exact — the reason a 350 kHz
                        // ask settled for 0.3 % instead of 0 ppm.
                        bool bestIsFine = best != null && Math.Abs(best.ErrorPpm) <= 50.0;
                        if (best != null && bestIsFine && KMaxFor(n, sel.QualityFloor) == 1
                            && BestIntegerError(timclkHz, targetHz, n) >= Math.Abs(best.ErrorHz)) continue;
                        DacClockPlan candidate = SolveCore(timclkHz, targetHz, n, 1, factorCache);
                        bool usableSingle = candidate.Path != "refused" && candidate.Fs <= rateLimitHz;
                        if (usableSingle)
                        {
                            bool betterK = best == null;
                            if (!betterK && candidate.Path == "exact" && best.Path != "exact") betterK = true;
                            else if (!betterK && candidate.Path == best.Path
                                && Math.Abs(candidate.ErrorHz) < Math.Abs(best.ErrorHz)) betterK = true;
                            if (betterK) { best = candidate; bestN = n; }
                            if (best.Path == "exact") break;
                        }
                        // A too-fast ONE-cycle table may still run within
                        // budget with K>1: 350 kHz needs N=480, K=7,
                        // d=10 and fs=24 MS/s. Do not discard N=480 here.
                        if (usableSingle && Math.Abs(candidate.ErrorPpm) <= 50.0
                            && targetHz <= SpecMaxFs / 16.0) continue;
                        int kMax = KMaxFor(n, sel.QualityFloor);
                        for (int k = 2; k <= kMax && multiBudget > 0; k++)
                        {
                            multiBudget--;
                            // fs = Fout·N/K: a bigger K lowers the pace, so a
                            // table too fast for one cycle may ride several.
                            if (n * targetHz > rateLimitHz * k) continue;
                            DacClockPlan multi = SolveCore(timclkHz, targetHz, n, k, factorCache);
                            if (multi.Path == "refused" || multi.Fs > rateLimitHz) continue;
                            bool betterMulti = best == null;
                            if (!betterMulti && multi.Path == "exact" && best.Path != "exact") betterMulti = true;
                            else if (!betterMulti && multi.Path == best.Path
                                && Math.Abs(multi.ErrorHz) < Math.Abs(best.ErrorHz)) betterMulti = true;
                            if (betterMulti) { best = multi; bestN = n; }
                            if (best.Path == "exact") break;
                        }
                        if (best != null && best.Path == "exact") break;
                    }
                    if (best != null)
                    {
                        sel.Ok = true;
                        sel.Points = bestN;
                        sel.Cycles = best.Cycles;
                        sel.Plan = best;
                        sel.BelowFloor = bestN < sel.QualityFloor;
                        // R700: the output buffer is the USER's switch now
                        // (the DAC buffer ON/OFF control in both editors).
                        // Above 1 MS/s the plan names the spec and the
                        // choice — it never claims a bypass the button did
                        // not ask for.
                        string hsSuffix = best.RateAboveSpec
                            ? " (fs > 1 MS/s: above the DAC's 1 Msps buffered spec — keep DAC buffer ON for the internal buffer, or OFF for the unbuffered MODE=010 path)"
                            : "";
                        string loopSuffix = best.Cycles > 1
                            ? " Loop: K=" + best.Cycles + " whole cycles in " + bestN + " points."
                            : "";
                        if (sel.BelowFloor)
                        {
                            sel.Note = "N=" + bestN + " is below the " + shape + " quality floor ("
                                + sel.QualityFloor + ") \u2014 the "
                                + (best.RateAboveSpec ? "24 MS/s DMA ceiling" : "DAC's 1 Msps buffered spec")
                                + " caps this frequency at N\u2264"
                                + (rateLimitHz / targetHz).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                                + "; the clock is still " + best.Path + loopSuffix + hsSuffix + ".";
                        }
                        else
                        {
                            sel.Note = (best.Path == "exact"
                                ? "exact clock in the numeric model: " + best.Fout.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture)
                                    + " Hz (modeled error zero; PSC=" + best.Psc + ", ARR=" + best.Arr + ")"
                                : "best integer clock: error " + best.ErrorHz.ToString("+0.######;-0.######", System.Globalization.CultureInfo.InvariantCulture)
                                    + " Hz (" + best.ErrorPpm.ToString("+0.0;-0.0", System.Globalization.CultureInfo.InvariantCulture) + " ppm)")
                                + loopSuffix + hsSuffix;
                        }
                        return sel;
                    }
                }
            }

            // nothing within the 24 MS/s hardware DMA/DAC ceiling: honest wall
            double nMaxHw = MaxHardwareFs / targetHz;
            if (nMaxHw < 16)
            {
                sel.Refusal = "the target (" + targetHz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                    + " Hz) needs N\u2264" + nMaxHw.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + " to stay inside the 24 MS/s DMA/DAC ceiling \u2014 below the 16-point engine floor "
                    + "(unbuffered cycle-based mode tops out at 1.5 MHz with 16 points).";
            }
            else
            {
                sel.Refusal = "no reachable clock was found within 24 MS/s for N = " + minimum + ".." + cap
                    + " \u2014 check the actual sample rate and try a nearby frequency.";
            }
            return sel;
        }
    }
}
