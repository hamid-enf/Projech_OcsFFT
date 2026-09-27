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
        /// into (PSC+1)·(ARR+1). Exact when it is (the error is identically
        /// zero); otherwise the nearest factorable divider with the error
        /// reported honestly.</summary>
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
            if (targetHz <= 0 || timclkHz <= 0 || cycles < 1)
            {
                plan.Refusal = "the target, the clock and the cycle count must be positive";
                return plan;
            }

            double dIdeal = cycles * timclkHz / (loopLength * targetHz);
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

            int d0 = (int)Math.Round(dIdeal);
            double bestErr = double.PositiveInfinity;
            int bestD = -1, bestA = 0, bestB = 0;
            double bestFs = 0, bestF = 0;
            for (int off = -2; off <= 2; off++)
            {
                int d = d0 + off;
                if (d < 1) continue;
                int a, b;
                if (!TryFactor16(d, out a, out b)) continue;
                double fs = timclkHz / d;
                double f = cycles * fs / loopLength;
                double err = Math.Abs(f - targetHz);
                if (err <= 1e-9 * targetHz)
                {
                    bestErr = 0; bestD = d; bestA = a; bestB = b; bestFs = fs; bestF = f;
                    break;      // the unique exact divider — take it
                }
                if (err < bestErr)
                {
                    bestErr = err; bestD = d; bestA = a; bestB = b; bestFs = fs; bestF = f;
                }
            }
            if (bestD < 0)
            {
                plan.Refusal = "no factorable divider near d = " + d0 + " (not a product of two 16-bit values)";
                return plan;
            }

            plan.Path = bestErr <= 0 ? "exact" : "approx";
            plan.Psc = bestA - 1;
            plan.Arr = bestB - 1;
            plan.Fs = bestFs;
            plan.Fout = bestF;
            plan.ErrorHz = bestF - targetHz;
            plan.ErrorPpm = (bestF - targetHz) / targetHz * 1e6;
            plan.RateAboveSpec = bestFs > SpecMaxFs;
            plan.DmaBytes = loopLength * 2;
            return plan;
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
            lsbVolts = span / 4096.0;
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
    }
}
