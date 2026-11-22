// =====================================================================
// Enf.OcsFFT — WaveformLibrary (R160, Epoch 4.7, gap G6)
// ---------------------------------------------------------------------------
// The built-in arb library: Sinc, Gaussian, Lorentz, Exp Rise, Exp
// Decay, Haversine, Cardiac — the scan's named set (Keysight ships 17
// built-ins, Rigol 150). THE CREATIVE ANGLE: every preset is a PURE
// EXPRESSION over the phase t in [0,1), evaluated by the SAME
// ExpressionEvaluator the user's own formulas go through — one engine
// (the R159 philosophy). The competitors' libraries are closed lists;
// ours is 7 named + UNBOUNDED: every preset's formula is visible and
// editable in the UI, and any formula is a new waveform.
//
// Table semantics (pinned by mirror_r160.py, written BEFORE this file):
//   - Build(name, points) samples the preset formula at t = i/points,
//     i = 0..points-1 — ONE period of the waveform, normalized peak 1.
//   - Play it looping (ArbitrarySignal with loop = true) at any rate.
//   - Points pin: 2..1,000,000 (the Keysight 33600A's 1M-point arb —
//     the largest scan anchor).
//   - Sinc uses the evaluator's UNNORMALIZED sinc (sin(x)/x with the
//     exact 0/0 -> 1 guard), 10*pi*(t-0.5) — five lobes each side,
//     zeros at t = 0.5 +/- k/10.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The built-in arb preset library + the expression path
    /// (R160, G6). Every preset IS an expression — one engine.</summary>
    public static class WaveformLibrary
    {
        /// <summary>The points pin: 2..1,000,000 (the 33600A anchor).</summary>
        public const int MinPoints = 2;
        public const int MaxPoints = 1000000;

        /// <summary>The recipe/UI sentinel meaning "the user's own formula".</summary>
        public const string ExpressionKind = "Expression";

        /// <summary>The twelve named presets, in catalog order (R719/F-16:
        /// Formula() has always known twelve; this list named seven, so the
        /// R222 family packs were refused by every recipe/profile/UI path
        /// while the header advertised them. ONE list, used everywhere —
        /// the Signal Lab's combo and the Arb Editor's library both read it,
        /// so the packs are now reachable instead of dead code).</summary>
        public static readonly string[] Presets =
        {
            "Sinc", "Gaussian", "Lorentz", "Exp Rise", "Exp Decay", "Haversine", "Cardiac",
            "Dual Tone", "Chirp", "Pulse Train", "ECG", "PAL Bars"
        };

        /// <summary>True when the name is one of the named presets.
        ///
        /// R719 (build fix): this used to read
        /// <c>Array.IndexOf(Presets, name) >= 0 || Formula(name) != null</c>,
        /// and the second clause could never be false — <c>Formula</c> THROWS
        /// for an unknown name rather than returning null, so the <c>||</c>
        /// only ever did one of two things: short-circuit (a preset, fine) or
        /// throw. Every caller that asked "is this a preset?" with a
        /// non-preset — <c>SignalRecipe.Describe()</c> with the
        /// <c>Expression</c> kind, for one — got an ArgumentException out of
        /// the Pulse/arb self-test instead of the word "no".
        ///
        /// The catalogue is <see cref="Presets"/> and nothing else; that array
        /// is the single list the Signal Lab combo and the Arb Editor both
        /// read (R719/F-16). An unbounded formula is <see cref="ExpressionKind"/>,
        /// which is deliberately NOT a preset.</summary>
        public static bool IsPreset(string name)
        {
            return name != null && Array.IndexOf(Presets, name) >= 0;
        }

        /// <summary>The preset's formula over the phase t in [0,1) —
        /// visible and editable in the UI (the library's source of
        /// truth is the formula, not a hidden table).</summary>
        public static string Formula(string name)
        {
            switch (name)
            {
                case "Sinc":
                    return "sinc(10*pi*(t-0.5))";
                case "Gaussian":
                    return "exp(-((t-0.5)/0.1)^2)";
                case "Lorentz":
                    return "1/(1+((t-0.5)/0.1)^2)";
                case "Exp Rise":
                    return "(1-exp(-6*t))/(1-exp(-6))";
                case "Exp Decay":
                    return "exp(-6*t)";
                case "Haversine":
                    return "(1-cos(2*pi*t))/2";
                case "Cardiac":
                    // P bump, Q dip, R spike, S dip, T wave — five gaussians.
                    return "0.15*exp(-((t-0.2)/0.03)^2)"
                         + "-0.1*exp(-((t-0.34)/0.008)^2)"
                         + "+exp(-((t-0.37)/0.012)^2)"
                         + "-0.15*exp(-((t-0.4)/0.01)^2)"
                         + "+0.3*exp(-((t-0.6)/0.05)^2)";

                // R222 (SL-9): the FAMILY PACKS — video / radar / medical /
                // dual-tone, all as expressions over t in [0,1] (one period).
                case "Dual Tone":
                    return "0.5*sin(2*pi*3*t)+0.5*sin(2*pi*7*t)";
                case "Chirp":
                    // R225: a linear chirp over exactly 4 whole cycles
                    // (1 -> 7 cycles/period) — the 3.5 coefficient ended the
                    // period at 4.5 cycles, a half-cycle DISCONTINUITY at
                    // every loop wrap. 3 lands the wrap on the same phase
                    // it started (the loop-seam law, mirror_r225).
                    return "sin(2*pi*(t+3*t^2))";
                case "Pulse Train":
                    // 50 Hz bursts at a 5 Hz rate, 20% duty
                    return "sin(2*pi*50*t)*(1-min(floor((5*t-floor(5*t))*5),1))";
                case "ECG":
                    // a sharper medical ECG: P wave, QRS complex, T wave
                    return "0.15*exp(-((t-0.2)/0.025)^2)-0.3*exp(-((t-0.315)/0.008)^2)"
                         + "+1.0*exp(-((t-0.33)/0.01)^2)-0.25*exp(-((t-0.345)/0.01)^2)"
                         + "+0.3*exp(-((t-0.55)/0.05)^2)";
                case "PAL Bars":
                    // the 8-step staircase, white to black
                    return "1-floor((t-floor(t))*8)/7";
                default:
                    throw new ArgumentException(
                        "Unknown preset '" + name + "'. The library ships: "
                        + string.Join(", ", Presets) + ".");
            }
        }

        /// <summary>Build one period of a named preset: points samples
        /// of the preset's formula at t = i/points.</summary>
        public static double[] Build(string name, int points)
        {
            return SamplePoints(Formula(name), points);
        }

        /// <summary>Build one period of the USER'S formula (the unbounded
        /// library). Syntax errors surface honestly (FormatException from
        /// the evaluator, with the 1-based position).</summary>
        public static double[] BuildExpression(string expression, int points)
        {
            if (expression == null || expression.Trim().Length == 0)
                throw new ArgumentException("The expression is empty - write a formula over the phase t in [0,1).");
            return SamplePoints(expression, points);
        }

        private static double[] SamplePoints(string expression, int points)
        {
            if (points < MinPoints || points > MaxPoints)
                throw new ArgumentOutOfRangeException("points",
                    "The arb table needs " + MinPoints + ".." + MaxPoints
                    + " points (the instrument anchor).");
            // One period: fs = points, so t = i/points is the PHASE 0..1.
            return ExpressionEvaluator.Sample(expression, points, points);
        }
    }
}
