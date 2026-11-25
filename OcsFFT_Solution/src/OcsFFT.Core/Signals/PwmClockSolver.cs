// =====================================================================
// ENF OcsFFT — Core / Signals / PwmClockSolver.cs
// ---------------------------------------------------------------------------
// R148 (the Digital Output / PWM phase, his order): the integer clock
// law of the board's hardware PWM outputs. The HOST plans, the device
// obeys (the DacClock pattern): given the timer kernel clock and the
// desired frequency, solve f = fclk / ((PSC+1) * (ARR+1)) with the
// divider that keeps ARR+1 AS LARGE AS POSSIBLE (the duty resolution
// lives in ARR), convert a duty fraction to the channel's compare
// value, and encode/decode the BDTR dead-time generator's DTG byte.
//
// The oracle is tools/mirrors/mirror_r148_pwm_outputs.py — the
// arithmetic below is that solver's, exactly: the nearest divider
// first, ±8192 window, the smallest (PSC+1) that factors the divider
// (largest ARR wins), round-half-up everywhere it rounds. Any change
// here moves the mirror first.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    public static class PwmClockSolver
    {
        /// <summary>A solved PWM clock program (or an honest refusal).</summary>
        public sealed class PwmClockPlan
        {
            /// <summary>"exact" (identically the target), "approx" (the
            /// best factorable divider, error reported), "refused".</summary>
            public string Path;
            /// <summary>The honest refusal reason (empty when not refused).</summary>
            public string Refusal;
            public double TimerClockHz;
            public double TargetHz;
            public bool Wide32;
            /// <summary>The PSC register value to load.</summary>
            public int Psc;
            /// <summary>The ARR register value to load (long: TIM5 is 32-bit).</summary>
            public long Arr;
            /// <summary>The frequency the pin will actually play.</summary>
            public double Fout;
            public double ErrorHz;
            public double ErrorPpm;
            /// <summary>The total divider (PSC+1)·(ARR+1).</summary>
            public long Divider;

            public bool Refused { get { return Path == "refused"; } }
            public bool Exact { get { return Path == "exact"; } }
        }

        /// <summary>PSC+1 is a 16-bit value (1..65536) on every timer.</summary>
        public const long PscMaxPlus1 = 65536;
        /// <summary>The nearest-divider search window (the mirror's).</summary>
        public const long SearchRadius = 8192;

        /// <summary>The fastest PWM a timer can make: PSC=0, ARR=1 (the
        /// ARR ≥ 1 law — one compare tick is the minimum period shape).</summary>
        public static double MaxFrequencyHz(double timerClockHz)
        {
            return timerClockHz / 2.0;
        }

        /// <summary>The slowest PWM: the largest divider the registers hold.</summary>
        public static double MinFrequencyHz(double timerClockHz, bool wide32)
        {
            double maxDivider = 65536.0 * (wide32 ? 4294967296.0 : 65536.0);
            return timerClockHz / maxDivider;
        }

        /// <summary>Solve the divider law: d0 = round(fclk/f), then the
        /// nearest factorable d (the smallest (PSC+1) freeing the
        /// largest ARR+1). Never silent: an unsolvable target returns a
        /// refused plan with the reason.</summary>
        public static PwmClockPlan Solve(double timerClockHz, double targetHz, bool wide32)
        {
            var plan = new PwmClockPlan
            {
                Path = "refused",
                TimerClockHz = timerClockHz,
                TargetHz = targetHz,
                Wide32 = wide32
            };
            if (!(timerClockHz > 0) || !(targetHz > 0))
            {
                plan.Refusal = "the timer clock and the target frequency must be positive";
                return plan;
            }
            if (targetHz > MaxFrequencyHz(timerClockHz))
            {
                plan.Refusal = "the target is above the physics (f > fclk/2 = "
                    + MaxFrequencyHz(timerClockHz).ToString("N0", CultureInfo.InvariantCulture)
                    + " Hz — ARR would be below 1)";
                return plan;
            }
            if (targetHz < MinFrequencyHz(timerClockHz, wide32))
            {
                plan.Refusal = "the target is below the floor (the largest divider "
                    + (wide32 ? "65536 x 2^32" : "65536 x 65536") + " gives "
                    + MinFrequencyHz(timerClockHz, wide32).ToString("0.####", CultureInfo.InvariantCulture)
                    + " Hz; a 32-bit timer reaches lower)";
                return plan;
            }
            long limit = wide32 ? 4294967296L : 65536L;   // ARR+1 ceiling
            long d0 = (long)(timerClockHz / targetHz + 0.5);   // round-half-up (the mirror's int(x+0.5))
            if (d0 < 2)
            {
                plan.Refusal = "the target leaves no compare tick (the divider rounds below 2)";
                return plan;
            }
            for (long delta = 0; delta <= SearchRadius; delta++)
            {
                PwmClockPlan best = null;
                for (int side = 0; side < (delta == 0 ? 1 : 2); side++)
                {
                    long d = side == 0 ? d0 + delta : d0 - delta;
                    if (d < 2) continue;
                    long psc1, arr1;
                    if (!TryFactorMaxArr(d, limit, out psc1, out arr1)) continue;
                    double achieved = timerClockHz / d;
                    double err = Math.Abs(achieved - targetHz);
                    if (best == null || err < Math.Abs(best.ErrorHz))
                    {
                        best = new PwmClockPlan
                        {
                            TimerClockHz = timerClockHz,
                            TargetHz = targetHz,
                            Wide32 = wide32,
                            Psc = (int)(psc1 - 1),
                            Arr = arr1 - 1,
                            Divider = d,
                            Fout = achieved,
                            ErrorHz = achieved - targetHz
                        };
                    }
                }
                if (best != null)
                {
                    best.ErrorPpm = best.ErrorHz / targetHz * 1e6;
                    best.Path = best.ErrorHz == 0.0 ? "exact" : "approx";
                    return best;
                }
            }
            plan.Refusal = "no factorable divider within ±" +
                SearchRadius.ToString("N0", CultureInfo.InvariantCulture)
                + " of " + d0.ToString("N0", CultureInfo.InvariantCulture)
                + " (the divider law has no honest answer for this target)";
            return plan;
        }

        /// <summary>The factor law: the SMALLEST a = PSC+1 (so b =
        /// ARR+1 is the LARGEST) with a | d, a ≤ 65536, b ≤ limit —
        /// duty resolution lives in b.</summary>
        private static bool TryFactorMaxArr(long d, long limit, out long psc1, out long arr1)
        {
            psc1 = 0; arr1 = 0;
            if (d < 1) return false;
            long lo = (d + limit - 1) / limit;   // ceil(d/limit)
            if (lo < 1) lo = 1;
            for (long a = lo; a <= PscMaxPlus1; a++)
            {
                if (d % a != 0) continue;
                long b = d / a;
                if (b <= limit)
                {
                    psc1 = a; arr1 = b;
                    return true;
                }
                // b only shrinks as a grows; keep scanning
            }
            return false;
        }

        /// <summary>The frequency a pair of registers actually plays.</summary>
        public static double ActualFrequencyHz(double timerClockHz, long psc, long arr)
        {
            return timerClockHz / ((psc + 1.0) * (arr + 1.0));
        }

        /// <summary>Duty fraction → the compare value for THIS pin
        /// (an N output's high time is (ARR+1−CCR) — its reference is
        /// inverted in silicon). Clamps to 0..ARR+1 (CCR=ARR+1 is the
        /// honest 100% for a main output; CCR=0 the 100% for an N).</summary>
        public static long CcrForDuty(double duty, long arr, bool isNegative)
        {
            long period = arr + 1;
            long high = (long)(duty * period + 0.5);
            if (high < 0) high = 0;
            if (high > period) high = period;
            return isNegative ? period - high : high;
        }

        /// <summary>The duty a compare value actually plays on THIS pin.</summary>
        public static double DutyForCcr(long ccr, long arr, bool isNegative)
        {
            double period = arr + 1.0;
            return isNegative ? 1.0 - ccr / period : ccr / period;
        }

        /// <summary>Nanoseconds → the BDTR dead-time byte (RM0433: DTG
        /// 0..127 = DTG·tDTS; 10xxxxxx = (64+x)·2·tDTS; 110xxxxx =
        /// (32+x)·8·tDTS; 111xxxxx = (32+x)·16·tDTS, tDTS=1/fclk).
        /// Clamps at the largest encodable dead time.</summary>
        public static int DtgForNanos(double nanos, double timerClockHz)
        {
            double ticks = nanos * timerClockHz / 1e9;
            if (!(ticks > 0)) return 0;
            if (ticks <= 127) return (int)(ticks + 0.5);
            if (ticks <= 254) return 128 + ClampInt((int)(ticks / 2 - 64 + 0.5), 0, 63);
            if (ticks <= 504) return 192 + ClampInt((int)(ticks / 8 - 32 + 0.5), 0, 31);
            return 224 + ClampInt((int)(ticks / 16 - 32 + 0.5), 0, 31);
        }

        /// <summary>The dead time a DTG byte actually inserts, in ns.</summary>
        public static double NanosForDtg(int dtg, double timerClockHz)
        {
            long ticks;
            if (dtg < 128) ticks = dtg;
            else if (dtg < 192) ticks = (64 + (dtg & 0x3F)) * 2;
            else if (dtg < 224) ticks = (32 + (dtg & 0x1F)) * 8;
            else ticks = (32 + (dtg & 0x1F)) * 16;
            return ticks * 1e9 / timerClockHz;
        }

        /// <summary>The dead time a DTG byte inserts, in timer-clock
        /// ticks (the preview renderer works in ticks).</summary>
        public static long TicksForDtg(int dtg)
        {
            if (dtg < 128) return dtg;
            if (dtg < 192) return (64 + (dtg & 0x3F)) * 2;
            if (dtg < 224) return (32 + (dtg & 0x1F)) * 8;
            return (32 + (dtg & 0x1F)) * 16;
        }

        /// <summary>The largest dead time the generator can encode (ns).</summary>
        public static double MaxDeadTimeNanos(double timerClockHz)
        {
            return NanosForDtg(255, timerClockHz);
        }

        private static int ClampInt(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
