// =====================================================================
// ENF OcsFFT — Core / Signals / PwmPatterns.cs
// ---------------------------------------------------------------------------
// R151 (his order: «الگوریتم‌های استاندارد PWM متغیر»): the
// variable-duty table generators. A pattern is one duty fraction per
// PWM period; the board's update-DMA loops the table forever (zero
// CPU) once EnfDevice.SetPwmPattern uploads it. The formulas are the
// standard modulation shapes, normalized so the curve lives between
// a caller-chosen min and max duty:
//
//   Sine       — unipolar SPWM: min + span·(1 − cos(2π·c·i/N))/2 with
//                c = Param cycles per table (R152; c=1 is R151's exact
//                curve). The workhorse: LED fades, inverter SPWM.
//   Triangle   — linear up then down (scan/brightness sweeps).
//   SawUp/Down — one ramp per table loop (the loop edge is the fall).
//   PulseTrain — Param pulses per table at max, min between (beeper /
//                strobe patterns; 50% within each pulse segment).
//   Breathe    — sin²(πi/N): zero-slope at both ends and at the crest
//                (the classic "breathing LED" ease curve).
//   Stairs     — Param plateaus from min to max (step response tests).
//   GammaSine  — (R152) the Sine curve raised to Param/10: the LED
//                perceptual law (Param 22 = γ2.2 — perceived-linear
//                brightness fades).
//   Heartbeat  — (R152) Param beats per table: a big raised-cosine
//                thump + a smaller echo + rest (status LEDs).
//   Exponential— (R152) (e^(k·x) − 1)/(e^k − 1), k = Param/4:
//                slow-start fast-finish ramps (inrush-style tests).
//   Random     — (R152) deterministic xorshift noise, Param = seed
//                (candle flicker, dither — same seed, same table).
//
// UartDuties (R152, his protocol ask): a TTL UART frame train as a
// duty table — idle/start/8×data(LSB first)/stop cells at 0%/100%.
// Played at carrier = baud rate, a pattern-capable pin IS a UART TX.
//
// The oracle is tools/mirrors/mirror_r151_pwm_patterns.py (its `gen`
// is this file's law, expression by expression). CcrTable maps duties
// through PwmClockSolver.CcrForDuty — the ONE duty→CCR law (the
// N-mirror rides it), so a preview and the uploaded words agree bit
// for bit.
// =====================================================================

using System;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum PwmPatternKind
    {
        Sine = 0,
        Triangle = 1,
        SawUp = 2,
        SawDown = 3,
        PulseTrain = 4,
        Breathe = 5,
        Stairs = 6,
        GammaSine = 7,
        Heartbeat = 8,
        Exponential = 9,
        Random = 10
    }

    public static class PwmPatterns
    {
        /// <summary>The board's table ceiling (ENF_PAT_MAX_POINTS);
        /// R152 grew it 1024 -&gt; 4096 for long custom tables.</summary>
        public const int MaxPoints = 4096;

        /// <summary>Generate one table of duty fractions in [0, 1].
        /// points: 1..MaxPoints. minDuty/maxDuty: the curve's floor and
        /// ceiling (each 0..1, min &lt;= max). param: the shape integer
        /// (Sine: cycles per table; PulseTrain: pulses; Stairs:
        /// plateaus; GammaSine: gamma ×10; Heartbeat: beats;
        /// Exponential: steepness ×4; Random: seed) — clamped into the
        /// shape's own sane range where a shape consumes it.</summary>
        public static double[] Generate(PwmPatternKind kind, int points,
                                        double minDuty, double maxDuty, int param)
        {
            if (points < 1 || points > MaxPoints)
            {
                throw new ArgumentOutOfRangeException("points",
                    "A pattern table holds 1.." + MaxPoints + " points, got " + points + ".");
            }
            if (double.IsNaN(minDuty) || double.IsInfinity(minDuty)
                || minDuty < 0.0 || minDuty > 1.0)
            {
                throw new ArgumentOutOfRangeException("minDuty",
                    "minDuty must be a finite 0..1 fraction, got " + minDuty + ".");
            }
            if (double.IsNaN(maxDuty) || double.IsInfinity(maxDuty)
                || maxDuty < 0.0 || maxDuty > 1.0)
            {
                throw new ArgumentOutOfRangeException("maxDuty",
                    "maxDuty must be a finite 0..1 fraction, got " + maxDuty + ".");
            }
            if (minDuty > maxDuty)
            {
                throw new ArgumentException(
                    "minDuty (" + minDuty + ") must not exceed maxDuty (" + maxDuty + ").",
                    "minDuty");
            }
            if (param < 1)
            {
                throw new ArgumentOutOfRangeException("param",
                    "The shape parameter must be >= 1, got " + param + ".");
            }

            var table = new double[points];
            double span = maxDuty - minDuty;
            // R152: the per-kind parameter, resolved once (the mirror
            // carries the same clamps — one law, two spellings).
            int cycles = Math.Max(1, Math.Min(param, Math.Max(1, points / 2)));
            double gamma = Math.Max(1, Math.Min(param, 100)) / 10.0;
            int beats = Math.Max(1, Math.Min(param, 64));
            double expK = Math.Max(1, Math.Min(param, 40)) * 0.25;
            double expDen = Math.Exp(expK) - 1.0;
            uint seedState = (uint)param * 2654435761u | 1u;
            for (int i = 0; i < points; i++)
            {
                double v;
                switch (kind)
                {
                    case PwmPatternKind.Sine:
                        v = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * cycles * i / points);
                        break;
                    case PwmPatternKind.Triangle:
                    {
                        double ph = (double)i / points;
                        v = ph < 0.5 ? 2.0 * ph : 2.0 - 2.0 * ph;
                        break;
                    }
                    case PwmPatternKind.SawUp:
                        v = points > 1 ? (double)i / (points - 1) : 0.0;
                        break;
                    case PwmPatternKind.SawDown:
                        v = 1.0 - (points > 1 ? (double)i / (points - 1) : 0.0);
                        break;
                    case PwmPatternKind.PulseTrain:
                    {
                        // R173 (his bench: n = 8 and 16 on a short table
                        // painted a FLAT HIGH lane, not a train): at
                        // pulses == points the phase i*n/points is exactly
                        // i, whose fraction is always 0 — every sample 1.0.
                        // A table of `points` samples can show points/2
                        // pulses and not one more (a pulse needs a high and
                        // a low sample), so that is the honest clamp.
                        int pulses = Math.Max(1, Math.Min(param, Math.Max(1, points / 2)));
                        double f = (double)i * pulses / points;
                        f -= Math.Floor(f);
                        v = f < 0.5 ? 1.0 : 0.0;
                        break;
                    }
                    case PwmPatternKind.Breathe:
                    {
                        double s = Math.Sin(Math.PI * i / points);
                        v = s * s;
                        break;
                    }
                    case PwmPatternKind.Stairs:
                    {
                        int steps = Math.Max(1, Math.Min(param, points));
                        if (steps == 1)
                        {
                            v = 0.0;
                        }
                        else
                        {
                            int idx = i * steps / points;
                            v = (double)idx / (steps - 1);
                        }
                        break;
                    }
                    case PwmPatternKind.GammaSine:
                    {
                        double s = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / points);
                        v = Math.Pow(s, gamma);
                        break;
                    }
                    case PwmPatternKind.Heartbeat:
                    {
                        double p = (double)i * beats / points;
                        p -= Math.Floor(p);
                        v = Math.Max(HeartbeatBump(p, 0.10, 0.10, 1.0),
                                     HeartbeatBump(p, 0.28, 0.08, 0.55));
                        break;
                    }
                    case PwmPatternKind.Exponential:
                    {
                        double x = points > 1 ? (double)i / (points - 1) : 0.0;
                        v = (Math.Exp(expK * x) - 1.0) / expDen;
                        break;
                    }
                    case PwmPatternKind.Random:
                    {
                        seedState ^= seedState << 13;
                        seedState ^= seedState >> 17;
                        seedState ^= seedState << 5;
                        v = (seedState >> 8) * (1.0 / 16777216.0);
                        break;
                    }
                    default:
                        throw new ArgumentOutOfRangeException("kind",
                            "Unknown pattern kind " + kind + ".");
                }
                table[i] = minDuty + span * v;
            }
            return table;
        }

        // One raised-cosine thump: height h at phase c, zero at ±w.
        private static double HeartbeatBump(double phase, double center,
                                            double halfWidth, double height)
        {
            double d = phase - center;
            if (d <= -halfWidth || d >= halfWidth) return 0.0;
            return height * (0.5 + 0.5 * Math.Cos(Math.PI * d / halfWidth));
        }

        /// <summary>R152: a TTL UART frame train as a raw 0/1 duty
        /// table (his protocol-generator ask): idleBits of leading 1s,
        /// then per byte — start 0, 8 data bits LSB-first, stop 1,
        /// idleBits of 1s. Played at carrier = baud this IS a UART TX
        /// waveform (idle-high TTL). Non-ASCII characters become '?'
        /// (the ASCII encoder's own replacement). The returned table
        /// is FULL-SWING — callers must not min/max-map it.</summary>
        public static double[] UartDuties(string text, int idleBits)
        {
            if (text == null) throw new ArgumentNullException("text");
            if (idleBits < 0 || idleBits > 1000)
            {
                throw new ArgumentOutOfRangeException("idleBits",
                    "Idle bits between frames: 0..1000, got " + idleBits + ".");
            }
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            long total = (long)idleBits + (long)bytes.Length * (10 + idleBits);
            if (total < 1 || total > MaxPoints)
            {
                throw new ArgumentException(
                    "The UART text needs " + total + " table points but the table holds "
                    + MaxPoints + " — shorten the text or the idle bits.", "text");
            }
            var table = new double[(int)total];
            int at = 0;
            for (int k = 0; k < idleBits; k++) table[at++] = 1.0;
            foreach (byte b in bytes)
            {
                table[at++] = 0.0;                       // start bit
                for (int bit = 0; bit < 8; bit++)
                {
                    table[at++] = ((b >> bit) & 1) != 0 ? 1.0 : 0.0;
                }
                table[at++] = 1.0;                       // stop bit
                for (int k = 0; k < idleBits; k++) table[at++] = 1.0;
            }
            return table;
        }

        /// <summary>Map a duty table to the board's CCR words for one
        /// solved ARR (the PwmClockSolver law — an N pin's own high
        /// time is mirrored before the upload).</summary>
        public static uint[] CcrTable(double[] duties, long arr, bool isNegative)
        {
            if (duties == null) throw new ArgumentNullException("duties");
            if (arr < 1 || arr > 4294967295L)
            {
                throw new ArgumentOutOfRangeException("arr",
                    "ARR must be 1..4294967295, got " + arr + ".");
            }
            var words = new uint[duties.Length];
            for (int i = 0; i < duties.Length; i++)
            {
                words[i] = (uint)PwmClockSolver.CcrForDuty(duties[i], arr, isNegative);
            }
            return words;
        }
    }
}
