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
        /// <summary>The 12-bit DAC is specified to 1 Msps (AN4566); the
        /// H743's output buffer settles a full-scale step in ~1.7 µs typ.</summary>
        public const double SpecMaxFs = 1e6;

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

            // pass 1: the quality window [floor..cap]; pass 2: below the
            // floor only when the wall forces it (the frequency ceiling
            // N <= spec/f squeezes high targets down).
            for (int pass = 0; pass < 2; pass++)
            {
                int lo = pass == 0 ? floor : minimum;
                int hi = pass == 0 ? cap : Math.Min(cap, floor - 1);
                if (hi < lo) continue;
                DacClockPlan best = null;
                int bestN = 0;
                // pass 0 scans ASCENDING (among equals the SMALLEST N wins —
                // memory, DMA, retune latency); pass 1 — the wall already
                // forced us below the shape's floor, so quality is all that
                // is left: scan DESCENDING so among equals the LARGEST N
                // holds (the doc's own law; the numeric sim caught the old
                // ascending scan handing a 20 kHz square N=16 when N=50
                // was sitting right there, equally exact)
                int from = pass == 0 ? lo : hi;
                int to = pass == 0 ? hi : lo;
                int step = pass == 0 ? 1 : -1;
                // R107 (S17c-01, his V2 audit): THE FACTOR CACHE — one
                // dictionary spans the whole N-sweep (TryFactor16 is pure,
                // and successive Ns revisit the same d values: d(N) = C/N
                // falls by less than 1 per step once N > sqrt(C), so the
                // large-N tail — the billion-op region — is where the
                // repeats cluster).
                var factorCache = new Dictionary<int, int[]>(16);
                for (int n = from; pass == 0 ? n <= to : n >= to; n += step)
                {
                    // the spec wall: fs = n·f must stay inside 1 Msps when
                    // any within-spec candidate exists — skip the overspec
                    // Ns entirely in the search (they are only a fallback)
                    if (n * targetHz > SpecMaxFs) continue;
                    // Even a hypothetical unrestricted integer divider cannot
                    // beat this pass's current plan: factoring cannot help.
                    if (best != null && BestIntegerError(timclkHz, targetHz, n) >= Math.Abs(best.ErrorHz)) continue;
                    DacClockPlan plan = SolveCore(timclkHz, targetHz, n, 1, factorCache);
                    if (plan.Path == "refused" || plan.RateAboveSpec) continue;
                    if (best == null) { best = plan; bestN = n; }
                    else
                    {
                        // the §6 priority: (1) least frequency error — an
                        // EXACT plan beats any approx; among approx, the
                        // smaller |error| wins; (2) on a tie the SMALLER N
                        // wins (memory, DMA, retune latency) — the ascending
                        // scan already holds the smaller N, so only a
                        // strictly better plan replaces it.
                        bool better = false;
                        if (plan.Path == "exact" && best.Path != "exact") better = true;
                        else if (plan.Path == "approx" && best.Path == "approx"
                            && Math.Abs(plan.ErrorHz) < Math.Abs(best.ErrorHz)) better = true;
                        if (better) { best = plan; bestN = n; }
                    }
                    // R107 (S17c-01): THE EARLY EXACT — the scan's own
                    // priority makes the FIRST exact plan final (a second
                    // exact is never 'better', and no approx beats one), so
                    // the sweep returns the moment it holds one: pass 0
                    // ascending = the smallest-N exact, pass 1 descending =
                    // the largest-N exact — both the scan's own tie laws.
                    if (plan.Path == "exact") break;
                }
                if (best != null)
                {
                    sel.Ok = true;
                    sel.Points = bestN;
                    sel.Plan = best;
                    sel.BelowFloor = bestN < sel.QualityFloor;
                    if (sel.BelowFloor)
                    {
                        sel.Note = "N=" + bestN + " is below the " + shape + " quality floor ("
                            + sel.QualityFloor + ") \u2014 the DAC's 1 Msps spec caps this frequency at N\u2264"
                            + (SpecMaxFs / targetHz).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                            + "; the clock is still " + best.Path + ".";
                    }
                    else
                    {
                        sel.Note = best.Path == "exact"
                            ? "exact clock in the numeric model: " + best.Fout.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture)
                                + " Hz (modeled error zero; PSC=" + best.Psc + ", ARR=" + best.Arr + ")"
                            : "best integer clock: error " + best.ErrorHz.ToString("+0.######;-0.######", System.Globalization.CultureInfo.InvariantCulture)
                                + " Hz (" + best.ErrorPpm.ToString("+0.0;-0.0", System.Globalization.CultureInfo.InvariantCulture) + " ppm)";
                    }
                    return sel;
                }
            }

            // nothing within the spec: the honest wall, with the numbers
            double nSpec = SpecMaxFs / targetHz;
            if (nSpec < 16)
            {
                sel.Refusal = "the target (" + targetHz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                    + " Hz) needs N\u2264" + nSpec.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + " to stay inside the DAC's 1 Msps spec \u2014 below the 16-point engine floor. "
                    + "This silicon tops out near 15.6 kHz in cycle-based mode (DDS or an external "
                    + "reconstruction amplifier is the next door).";
            }
            else
            {
                sel.Refusal = "no in-spec reachable clock was found for N = " + minimum + ".." + cap
                    + " \u2014 check the actual sample rate and try a nearby frequency.";
            }
            return sel;
        }
    }
}
