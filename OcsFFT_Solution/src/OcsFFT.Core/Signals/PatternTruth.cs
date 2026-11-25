// =====================================================================
// ENF OcsFFT — Core / Signals / PatternTruth.cs
// ---------------------------------------------------------------------------
// R174.3 — what a PWM PATTERN really plays, one home.
//
// His doubt, said plainly: «من شک دارم … آیا واقعاً این فرقی که اونجا تنظیم
// می‌شه همون فرکانس کار می‌کنه، تعداد پوینت‌هاش واقعاً در نظر گرفته می‌شه».
//
// A pattern is not a second frequency. The DMA rewrites CCR once per
// CARRIER PERIOD (the timer's update event triggers the stream), so:
//
//   carrier   = timerClock / ((PSC+1) · (ARR+1))       — the pin's frequency
//   update    = carrier                               — one table entry per period
//   loop      = tableLen / carrier                    — the time one table lasts
//   perPoint  = 1 / carrier                           — the resolution of the shape
//
// The table's LENGTH is therefore a TIME, and the shape's detail is bound to
// the carrier: a slow carrier cannot paint a fast shape, whatever the table
// says. This class states those numbers so the screen can print them instead
// of the user having to trust a feeling — and it refuses to pretend for a
// timer without a DMA request (TIM12 on this silicon): that pin has no
// pattern path at all.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R174.3: the honest arithmetic of one patterned output.</summary>
    public sealed class PatternFacts
    {
        /// <summary>The frequency the pin plays (the carrier), in Hz.</summary>
        public double CarrierHz;
        /// <summary>How often the table is advanced (one entry per carrier
        /// period), in Hz — equal to the carrier by law.</summary>
        public double UpdateHz;
        /// <summary>How long one whole table lasts, in seconds.</summary>
        public double LoopSeconds;
        /// <summary>The table's length, in entries.</summary>
        public int Points;
        /// <summary>The smallest shape detail the carrier can express, in
        /// seconds (one carrier period).</summary>
        public double PointSeconds;
        /// <summary>Empty when the plan is honest; otherwise the reason it
        /// cannot be played at all.</summary>
        public string Refusal = "";
        /// <summary>The plan's own frequency error, in ppm (0 for exact).</summary>
        public double ErrorPpm;

        public bool Ok { get { return Refusal.Length == 0; } }
    }

    public static class PatternTruth
    {
        /// <summary>Describe the pattern a plan + a table length will play.
        /// <paramref name="divider"/> is (PSC+1)·(ARR+1) in timer ticks —
        /// the solver's own Divider, never a re-derivation.</summary>
        public static PatternFacts Describe(double timerClockHz, long divider, int points,
                                            double errorPpm)
        {
            var facts = new PatternFacts { Points = points, ErrorPpm = errorPpm };
            if (!(timerClockHz > 0) || divider <= 0)
            {
                facts.Refusal = "no solvable carrier";
                return facts;
            }
            if (points < 1)
            {
                facts.Refusal = "the pattern table is empty";
                return facts;
            }
            facts.CarrierHz = timerClockHz / divider;
            facts.UpdateHz = facts.CarrierHz;          // the law: one entry per period
            facts.PointSeconds = 1.0 / facts.CarrierHz;
            facts.LoopSeconds = points / facts.CarrierHz;
            return facts;
        }

        /// <summary>A timer with no DMA request on this silicon (TIM12)
        /// cannot play a pattern — the truth, not a fallback.</summary>
        public static string NoDmaReason(int timer)
        {
            return "TIM" + timer.ToString(CultureInfo.InvariantCulture)
                + " has no DMA request on this MCU — the pattern engine cannot drive it";
        }

        /// <summary>One line for the screen: "20.00 kHz carrier · 4096 points ·
        /// 204.80 ms loop · 50.00 µs per point".</summary>
        public static string Sentence(PatternFacts facts)
        {
            if (facts == null) return "";
            if (!facts.Ok) return "\u26a0 " + facts.Refusal;
            return FormatHz(facts.CarrierHz) + " carrier \u00b7 "
                + facts.Points.ToString("N0", CultureInfo.InvariantCulture) + " points \u00b7 "
                + FormatSeconds(facts.LoopSeconds) + " loop \u00b7 "
                + FormatSeconds(facts.PointSeconds) + " per point"
                + (Math.Abs(facts.ErrorPpm) >= 1.0
                    ? " \u00b7 " + facts.ErrorPpm.ToString("0", CultureInfo.InvariantCulture) + " ppm off target"
                    : "");
        }

        public static string FormatHz(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
        }

        public static string FormatSeconds(double seconds)
        {
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.####", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s";
            return (seconds * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
        }
    }
}
