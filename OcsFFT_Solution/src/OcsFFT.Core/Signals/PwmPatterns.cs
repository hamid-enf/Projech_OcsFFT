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
//   Sine       — unipolar SPWM: min + span·(1 − cos(2πi/N))/2. The
//                workhorse: LED fades, inverter-style modulation.
//   Triangle   — linear up then down (scan/brightness sweeps).
//   SawUp/Down — one ramp per table loop (the loop edge is the fall).
//   PulseTrain — Param pulses per table at max, min between (beeper /
//                strobe patterns; 50% within each pulse segment).
//   Breathe    — sin²(πi/N): zero-slope at both ends and at the crest
//                (the classic "breathing LED" ease curve).
//   Stairs     — Param plateaus from min to max (step response tests).
//
// The oracle is tools/mirrors/mirror_r151_pwm_patterns.py (its `gen`
// is this file's law, expression by expression). CcrTable maps duties
// through PwmClockSolver.CcrForDuty — the ONE duty→CCR law (the
// N-mirror rides it), so a preview and the uploaded words agree bit
// for bit.
// =====================================================================

using System;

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
        Stairs = 6
    }

    public static class PwmPatterns
    {
        /// <summary>The board's table ceiling (ENF_PAT_MAX_POINTS).</summary>
        public const int MaxPoints = 1024;

        /// <summary>Generate one table of duty fractions in [0, 1].
        /// points: 1..1024. minDuty/maxDuty: the curve's floor and
        /// ceiling (each 0..1, min &lt;= max). param: the shape integer
        /// (PulseTrain: pulses per table; Stairs: plateaus) — clamped
        /// into 1..points where a shape consumes it.</summary>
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
            for (int i = 0; i < points; i++)
            {
                double v;
                switch (kind)
                {
                    case PwmPatternKind.Sine:
                        v = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / points);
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
                        int pulses = Math.Max(1, Math.Min(param, points));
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
                    default:
                        throw new ArgumentOutOfRangeException("kind",
                            "Unknown pattern kind " + kind + ".");
                }
                table[i] = minDuty + span * v;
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
