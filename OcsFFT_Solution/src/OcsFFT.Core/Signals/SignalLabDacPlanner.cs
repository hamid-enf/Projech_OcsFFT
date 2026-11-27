// =====================================================================
// ENF OcsFFT — Core / Signals / SignalLabDacPlanner.cs
// ---------------------------------------------------------------------------
// R176 — REAL BOARD DAC OUTPUT FOR SIGNAL LAB (STM32H743 PA4 = AO1 / DAC1,
// PA5 = AO2 / DAC2, 240 MHz TIM6/TIM7 + circular 12-bit DMA).
//
// Translates any valid SignalRecipe + AO routing ("Channel A", "Channel B",
// "A + B (sum)", "Off") into an exact, zero-seam circular DAC table and
// STM32H743 timer divider plan (PSC, ARR, 12-bit codes):
//   * Resolves the true periodic loop frequency f_loop of the authored
//     recipe (Tones / Harmonic GCD, PWM, Pulse, Sweep, Burst, Sequence,
//     modulated carriers, PRBS, or Arbitrary/Noise table rate);
//   * Caps the circular table length automatically when N * f_loop would
//     exceed the STM32H743 AN4566 1 MS/s buffered-DAC settling limit
//     (down to 16 samples/cycle), while raising N when sub-recipe Nyquist
//     requires higher synthesis bandwidth;
//   * Clones the recipe recursively onto fs_synth = N * f_loop so one table
//     revolution equals one exact integer fundamental period (zero seam jump);
//   * Optionally biases bipolar recipes by +Vref/2 onto the unipolar
//     0..Vref DAC pin range and counts every clipped sample honestly.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Output routing selected in Signal Lab's AO1 / AO2 combos.</summary>
    public enum SignalLabDacRoute
    {
        ChannelA = 0,
        ChannelB = 1,
        SumAB = 2,
        Off = 3
    }

    /// <summary>R179: sample-synchronous dual-channel math operations in Signal Lab —
    /// routable to the Chart ("Math / Result"), STM32H743 PA4/PA5 DACs, Arb Editor,
    /// and Capture/Export (.enfcap, .wav, .csv).</summary>
    public enum SignalLabMathOp
    {
        Sum = 0,
        Subtract = 1,
        Multiply = 2,
        AmModulate = 3,
        EnvelopeMax = 4,
        SoftClipSum = 5
    }

    /// <summary>Complete, self-describing STM32H743 DAC program built from a SignalRecipe.</summary>
    public sealed class SignalLabDacPlan
    {
        public bool Ok;
        public string Refusal;
        public SignalLabDacRoute Route;
        public SignalLabMathOp MathOp;
        public double TargetLoopHz;
        public int RequestedPoints;
        public int EffectivePoints;
        public double VrefVolts;
        public double AppliedDcBiasVolts;
        /// <summary>The range the recipe ASKED the pin for, before the
        /// calibration trim and before quantization.</summary>
        public double MinPinVolts;
        public double MaxPinVolts;
        /// <summary>R669 (B11): the range the pin will ACTUALLY produce —
        /// the quantized, clamped DAC command run FORWARD through the
        /// same physical model the pre-compensation inverted
        /// (V_pin = V_cmd x GainTrim + OffsetVolts). With an identity
        /// trim these equal the request to within one LSB; with a real
        /// trim they are the only honest answer, because a command the
        /// register cannot hold is a request the pin never sees.</summary>
        public double MinAchievedPinVolts;
        public double MaxAchievedPinVolts;
        /// <summary>R669 (B11): the worst |achieved - requested| over the
        /// table. Quantization alone keeps this near half an LSB; a
        /// clipped command makes it arbitrarily large.</summary>
        public double WorstPinErrorVolts;
        /// <summary>R669 (B11): true when the clipping exists only
        /// because the trim moved the command out of the register's
        /// range — the request itself fitted. This is the case the old
        /// summary could not express: an in-range "pin 0.00..3.30 V"
        /// printed beside a clip count.</summary>
        public bool TrimCausedClipping;
        public int ClippedCount;
        public double PreSeamRatio;
        public double PostSeamRatio;
        public bool SeamlessClosed;
        public string ContinuityNote;
        /// <summary>R719 (F-43): true when the loop rate came from a
        /// CombineHarmonically FALLBACK — no common rate was found inside
        /// the point budget and the lower component's rate was returned.
        /// The plan still plays (refusing would be a new failure mode for
        /// every operator whose ratio is slightly off), but it says so.</summary>
        public bool LoopRateApproximate;
        public DacClock.DacClockPlan ClockPlan;
        public double[] PinVolts;
        public ushort[] Codes;
        public bool DacCalibrated;
        public string Summary;
    }

    /// <summary>Pure Core planner turning a SignalRecipe into a real STM32H743 DAC waveform upload.</summary>
    public static class SignalLabDacPlanner
    {
        public const double DefaultTimclkHz = 240000000.0;
        public const double DefaultVrefVolts = 3.3;
        public const int DefaultPoints = 1000;
        /// <summary>Matches firmware ENF_DAC_MAX_POINTS (4096) on STM32H743 circular DMA.</summary>
        public const int MaxTablePoints = 4096;

        /// <summary>R180: return how many hardware DAC channels the connected
        /// board supports (2 in offline software-studio mode; 0, 1, or 2+ from
        /// the connected board's GET_INFO descriptor).</summary>
        public static int SupportedDacChannels(DeviceCapabilities caps)
        {
            if (caps == null) return 2;
            if (caps.DacChannelCount < 0) return 0;
            return caps.DacChannelCount;
        }

        /// <summary>R180: true when hardware DAC index (0 = AO1/DAC1, 1 = AO2/DAC2)
        /// exists on the connected board (or when designing offline).</summary>
        public static bool IsHardwareChannelSupported(DeviceCapabilities caps, int dacChannel)
        {
            if (dacChannel < 0) return false;
            return dacChannel < SupportedDacChannels(caps);
        }

        /// <summary>R180: concise human-readable badge describing the board's
        /// hardware DAC channel topology for Signal Lab.</summary>
        public static string DescribeBoardDacCapability(DeviceCapabilities caps)
        {
            if (caps == null)
            {
                return "Studio Mode (Board offline · Dual CH1+CH2 synthesis active)";
            }
            int count = SupportedDacChannels(caps);
            if (count <= 0)
            {
                return "Board HW: 0 DACs (Software synthesis only — HW output locked)";
            }
            if (count == 1)
            {
                string pin0 = (caps.DacPinNames != null && caps.DacPinNames.Count >= 1) ? caps.DacPinNames[0] : "PA4";
                return "Board HW: Single DAC · AO1 (" + pin0 + ") only — CH2 HW output unavailable";
            }
            string p0 = (caps.DacPinNames != null && caps.DacPinNames.Count >= 1) ? caps.DacPinNames[0] : "PA4";
            string p1 = (caps.DacPinNames != null && caps.DacPinNames.Count >= 2) ? caps.DacPinNames[1] : "PA5";
            return "Board HW: Dual DAC · AO1 (" + p0 + ") + AO2 (" + p1 + ")";
        }

        /// <summary>Map Signal Lab's AO source ComboBox index (0..3) to a typed route.</summary>
        public static SignalLabDacRoute RouteFromComboIndex(int selectedIndex)
        {
            switch (selectedIndex)
            {
                case 0: return SignalLabDacRoute.ChannelA;
                case 1: return SignalLabDacRoute.ChannelB;
                case 2: return SignalLabDacRoute.SumAB;
                default: return SignalLabDacRoute.Off;
            }
        }

        /// <summary>Map Signal Lab's AO source ComboBox item text to a typed route
        /// (Ao1SourceCombo and Ao2SourceCombo order Channel A / Channel B differently).</summary>
        public static SignalLabDacRoute RouteFromLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return SignalLabDacRoute.Off;
            string s = label.Trim();
            if (s.StartsWith("Channel A", StringComparison.OrdinalIgnoreCase)) return SignalLabDacRoute.ChannelA;
            if (s.StartsWith("Channel B", StringComparison.OrdinalIgnoreCase)) return SignalLabDacRoute.ChannelB;
            if (s.IndexOf("sum", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("math", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("result", StringComparison.OrdinalIgnoreCase) >= 0
                || s.StartsWith("A + B", StringComparison.OrdinalIgnoreCase)) return SignalLabDacRoute.SumAB;
            return SignalLabDacRoute.Off;
        }

        /// <summary>Short label for an AO route.</summary>
        public static string RouteLabel(SignalLabDacRoute route)
        {
            switch (route)
            {
                case SignalLabDacRoute.ChannelA: return "Channel A";
                case SignalLabDacRoute.ChannelB: return "Channel B";
                case SignalLabDacRoute.SumAB: return "A + B (sum)";
                default: return "Off";
            }
        }

        public static string MathOpLabel(SignalLabMathOp op)
        {
            switch (op)
            {
                case SignalLabMathOp.Subtract: return "A - B";
                case SignalLabMathOp.Multiply: return "A * B (Ring)";
                case SignalLabMathOp.AmModulate: return "A * (1 + 0.5*B)";
                case SignalLabMathOp.EnvelopeMax: return "max(A, B)";
                case SignalLabMathOp.SoftClipSum: return "3*tanh((A+B)/3)";
                default: return "A + B";
            }
        }

        /// <summary>Sample-synchronous math on equal-length pairs only.
        /// Neither a missing channel nor an unmatched tail is an implicit
        /// zero or a pass-through. AM uses fixed 0.5 per numeric B unit;
        /// soft clip uses a fixed numeric scale of 3, not a DAC rail.</summary>
        public static double[] ComputeMath(double[] a, double[] b, SignalLabMathOp op)
        {
            if (a == null) throw new ArgumentNullException("a");
            if (b == null) throw new ArgumentNullException("b");
            if (a.Length != b.Length)
                throw new ArgumentException("Math requires equal-length A and B samples (A="
                    + a.Length + ", B=" + b.Length + ").", "b");
            int n = a.Length;
            var outBuf = new double[n];
            int m = n;
            switch (op)
            {
                case SignalLabMathOp.Subtract:
                    for (int i = 0; i < m; i++) outBuf[i] = a[i] - b[i];
                    break;
                case SignalLabMathOp.Multiply:
                    for (int i = 0; i < m; i++) outBuf[i] = a[i] * b[i];
                    break;
                case SignalLabMathOp.AmModulate:
                    for (int i = 0; i < m; i++) outBuf[i] = a[i] * (1.0 + 0.5 * b[i]);
                    break;
                case SignalLabMathOp.EnvelopeMax:
                    for (int i = 0; i < m; i++) outBuf[i] = a[i] >= b[i] ? a[i] : b[i];
                    break;
                case SignalLabMathOp.SoftClipSum:
                    for (int i = 0; i < m; i++) outBuf[i] = 3.0 * Math.Tanh((a[i] + b[i]) / 3.0);
                    break;
                default:
                    for (int i = 0; i < m; i++) outBuf[i] = a[i] + b[i];
                    break;
            }
            return outBuf;
        }

        /// <summary>R179: determines whether sharp step resets are intrinsic to a single recipe.</summary>
        public static bool IsIntentionallyDiscontinuous(SignalRecipe recipe)
        {
            return IsSingleDiscontinuous(recipe);
        }

        /// <summary>R179: determines whether sharp step resets are intrinsic to the
        /// authored waveform (Square, Saw, Pulse, PRBS, PWM, BPSK/QPSK/ASK, Step)
        /// vs continuous waveforms where wrap-around steps are undesired glitches.</summary>
        public static bool IsIntentionallyDiscontinuous(SignalRecipe recipe, SignalLabDacRoute route)
        {
            if (recipe == null) return false;
            SignalRecipe target = (route == SignalLabDacRoute.ChannelB && recipe.ChannelB != null && recipe.Kind != SignalRecipeKind.Iq)
                ? recipe.ChannelB
                : recipe;
            if (IsSingleDiscontinuous(target)) return true;
            if (route == SignalLabDacRoute.SumAB && recipe.ChannelB != null && IsSingleDiscontinuous(recipe.ChannelB))
            {
                return true;
            }
            return false;
        }

        /// <summary>R179: estimates the fundamental periodic loop rate of a recipe in Hz.</summary>
        public static double EstimateLoopHz(SignalRecipe recipe, int requestedPoints)
        {
            if (recipe == null) return 0.0;
            double loopHz;
            double maxFreqHz;
            ResolveSingleRecipeRates(recipe, Math.Max(16, requestedPoints), out loopHz, out maxFreqHz);
            return loopHz;
        }

        /// <summary>R719 (F-39): true when an expression is piecewise CONSTANT
        /// (a staircase / step law) by construction — the quantizer functions
        /// floor, round, ceil and trunc, or a `step(` builtin, or a `p&lt;0.5` style
        /// comparison used on its own. These are the authored waveforms whose
        /// edges the closure crossfade must not ramp and whose steps the
        /// ZOH-sinc pre-emphasis must not ring.</summary>
        private static bool LooksPiecewiseConstant(string expression)
        {
            if (string.IsNullOrEmpty(expression)) return false;
            string e = expression.ToLowerInvariant();
            // strip the obvious comments' delimiters (expressions are one line)
            return e.Contains("floor(") || e.Contains("round(") || e.Contains("ceil(")
                || e.Contains("trunc(") || e.Contains("step(");
        }

        private static bool IsSingleDiscontinuous(SignalRecipe r)
        {
            if (r == null) return false;
            if (r.Layers != null)
            {
                for (int i = 0; i < r.Layers.Count; i++)
                {
                    SignalLayerRecipe layer = r.Layers[i];
                    if (layer != null && layer.Enabled && layer.Gain != 0.0 && IsSingleDiscontinuous(layer.Recipe))
                    {
                        return true;
                    }
                }
            }
            if (!r.BaseEnabled) return false;
            switch (r.Kind)
            {
                case SignalRecipeKind.Pulse:
                case SignalRecipeKind.Prbs:
                case SignalRecipeKind.Pwm:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Qpsk:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.Sequence:
                    return true;
                case SignalRecipeKind.Tones:
                    if (r.Tones != null)
                    {
                        for (int i = 0; i < r.Tones.Count; i++)
                        {
                            WaveShape sh = r.Tones[i].Shape;
                            if (sh == WaveShape.Square || sh == WaveShape.Sawtooth) return true;
                        }
                    }
                    return false;
                case SignalRecipeKind.Library:
                    // R719 (F-39): the old body compared the name against
                    // "Step"/"Staircase"/"Ramp" — three names that are NOT in
                    // WaveformLibrary.Presets (Sinc, Gaussian, Lorentz,
                    // Exp Rise, Exp Decay, Haversine, Cardiac, Dual Tone,
                    // Chirp, Pulse Train, ECG, PAL Bars), so the branch was
                    // dead code that READ as protection. Meanwhile a Library
                    // recipe's real content is an authored EXPRESSION, and
                    // `p<0.5?0:1`, `floor(p*8)/8`, `round(p*4)` are exactly
                    // the deliberately-discontinuous waveforms this predicate
                    // exists to protect: the closure crossfade ramped their
                    // edges (len/12 at each end) and the ZOH-sinc pre-emphasis
                    // rang on steps the author drew on purpose.
                    //
                    // Key on the CONTENT, not on a name. Two signals:
                    //  (a) the preset's own formula — "PAL Bars" is
                    //      `1-floor(...*8)/7`, an 8-step staircase;
                    //  (b) an authored expression containing a
                    //      floor/round/ceil/step — a piecewise-constant law
                    //      by construction.
                    // A `? :` conditional alone is NOT enough: `sin(2*pi*t)`
                    // wrapped in one is still band-limited, and defaulting to
                    // "sharp" would put a real discontinuity into a smooth
                    // wave. Smooth presets keep the closure they always had.
                    string expr = r.LibraryExpression;
                    if (string.IsNullOrWhiteSpace(expr))
                    {
                        // Formula() THROWS on a name it does not know, and a
                        // discontinuity predicate must never be the thing that
                        // fails a plan: an unknown name is simply "not known
                        // to be piecewise constant".
                        try
                        {
                            expr = WaveformLibrary.Formula(r.LibraryName);
                        }
                        catch (ArgumentException)
                        {
                            return false;
                        }
                    }
                    return LooksPiecewiseConstant(expr);
                default:
                    return false;
            }
        }

        /// <summary>R179: convenience overload enforcing periodic cycle-wrap continuity on a preview/export buffer.</summary>
        public static double[] EnforcePeriodicContinuity(double[] samples, double sampleRateHz, double loopHz, bool isStepDiscontinuous)
        {
            double preRatio;
            double postRatio;
            bool closed;
            string note;
            return EnforcePeriodicContinuity(samples, isStepDiscontinuous, out preRatio, out postRatio, out closed, out note);
        }

        /// <summary>R179: enforces periodic cycle-wrap continuity (eliminating the
        /// end-to-start voltage cliff when STM32H743 circular DMA wraps from N-1 -> 0)
        /// on continuous waveforms using LoopSeam.CloseLoop + raised-cosine Crossfade
        /// fallback, while leaving already-seamless integer cycles untouched.</summary>
        public static double[] EnforcePeriodicContinuity(double[] samples, bool isStepDiscontinuous,
            out double preRatio, out double postRatio, out bool closed, out string note)
        {
            closed = false;
            if (samples == null || samples.Length < 16)
            {
                preRatio = samples != null && samples.Length >= 2 ? LoopSeam.SeamRatio(samples) : 0.0;
                postRatio = preRatio;
                note = "short table";
                return samples;
            }
            preRatio = LoopSeam.SeamRatio(samples);
            if (isStepDiscontinuous)
            {
                postRatio = preRatio;
                note = "sharp-edge waveform preserved";
                return samples;
            }
            if (LoopSeam.IsSeamless(samples))
            {
                postRatio = preRatio;
                note = "exact seamless cycle";
                return samples;
            }
            LoopSeam.LoopClosureReport closureRep;
            double[] adjusted = LoopSeam.CloseLoop(samples, samples.Length, out closureRep);
            if (adjusted == null || !LoopSeam.IsSeamless(adjusted))
            {
                double[] basis = adjusted ?? samples;
                int fade = Math.Max(4, basis.Length / 12);
                adjusted = LoopSeam.Crossfade(basis, fade);
                postRatio = LoopSeam.SeamRatio(adjusted);
                closed = LoopSeam.IsSeamless(adjusted);
                note = closed ? "seamless crossfade closed" : "crossfade applied (seam remains open)";
            }
            else
            {
                postRatio = LoopSeam.SeamRatio(adjusted);
                closed = true;
                note = "Hermite phase-closed";
            }
            return adjusted;
        }

        /// <summary>Build a circular DAC waveform table + TIM6/TIM7 clock plan for one DAC pin.</summary>
        public static SignalLabDacPlan Plan(SignalRecipe recipe, SignalLabDacRoute route,
            int requestedPoints, double vrefVolts, bool centerAtHalfVref,
            double timclkHz = DefaultTimclkHz)
        {
            return PlanWithMath(recipe, route, SignalLabMathOp.Sum,
                requestedPoints, vrefVolts, centerAtHalfVref, true, timclkHz);
        }

        /// <summary>Adaptive STM32H743 (N, K, PSC, ARR) LUT point-count solver across 0.1 Hz..1.5 MHz.</summary>
        public static int SolveOptimalPointCount(double timclkHz, double loopHz, double maxFreqHz,
            int minPointsFloor)
        {
            int[] candidates = new int[] { 4096, 2048, 2000, 1024, 1000, 512, 500, 256, 250, 200, 128, 120, 100, 80, 64, 50, 48, 40, 32, 24, 20, 16 };
            int bestN = 16;
            double bestScore = double.NegativeInfinity;
            int floorPts = Math.Max(16, Math.Min(MaxTablePoints, minPointsFloor));

            for (int i = 0; i < candidates.Length; i++)
            {
                int n = candidates[i];
                if (n < floorPts) continue;
                double fs = n * loopHz;
                if (fs > DacClock.MaxHardwareFs) continue;
                if (maxFreqHz > 0.0 && fs <= 2.12 * maxFreqHz) continue;
                bool inSpec = fs <= DacClock.SpecMaxFs;
                DacClock.DacClockPlan p = DacClock.Solve(timclkHz, loopHz, n, 1);
                if (p.Path == "refused") continue;

                // Prioritize in-spec <= 1 MS/s (buffered) when achievable; above 1 MS/s
                // (unbuffered high-speed mode up to 24 MS/s), favor exact 0-ppm divisors,
                // richer LUT resolution (higher N, lower ZOH droop), and comfortable settling <= 16 MS/s.
                double ppmPenalty = Math.Min(5000.0, Math.Abs(p.ErrorPpm));
                double hsBias = inSpec
                    ? 100000.0 + Math.Log(n, 2.0) * 5.0
                    : Math.Log(n, 2.0) * 50.0 - (fs > 16.0e6 ? (fs - 16.0e6) / 100000.0 : 0.0);
                double score = hsBias - ppmPenalty * 10.0;
                if (p.Path == "exact") score += 2000.0;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestN = n;
                }
            }
            return bestN;
        }

        private static double[] ApplyZohSincPrecompensation(double[] samples, double loopHz, double fs)
        {
            if (samples == null || samples.Length < 8 || loopHz <= 0.0 || fs <= 0.0) return samples;
            int n = samples.Length;
            // Apply frequency-domain 1/sinc(f/fs) boost up to 0.40 * fs (capped at 1.4x)
            // using real DFT only for moderate LUT sizes <= 4096.
            double[] re = new double[n];
            double[] im = new double[n];
            double twoPiOverN = 2.0 * Math.PI / n;
            int maxHarmonic = Math.Min(n / 2 - 1, (int)Math.Floor(0.40 * n));
            double[] outSamples = new double[n];

            // Compute DC
            double dc = 0.0;
            for (int i = 0; i < n; i++) dc += samples[i];
            dc /= n;
            for (int i = 0; i < n; i++) outSamples[i] = dc;

            for (int k = 1; k <= maxHarmonic; k++)
            {
                double ck = 0.0, sk = 0.0;
                double w = twoPiOverN * k;
                for (int i = 0; i < n; i++)
                {
                    double ang = w * i;
                    ck += samples[i] * Math.Cos(ang);
                    sk -= samples[i] * Math.Sin(ang);
                }
                double amp = Math.Sqrt(ck * ck + sk * sk) * (2.0 / n);
                if (amp < 1e-12) continue;
                double fk = k * loopHz;
                double gain = DacClock.ZohGain(fk, fs);
                double comp = gain > 0.70 ? Math.Min(1.42, 1.0 / gain) : 1.0;
                double factor = (2.0 / n) * comp;
                for (int i = 0; i < n; i++)
                {
                    double ang = w * i;
                    outSamples[i] += factor * (ck * Math.Cos(ang) - sk * Math.Sin(ang));
                }
            }
            return outSamples;
        }

        /// <summary>R179/R184: full DAC planner with dual-channel math operation, periodic continuity, and optional DAC output trim.</summary>
        public static SignalLabDacPlan PlanWithMath(SignalRecipe recipe, SignalLabDacRoute route, SignalLabMathOp mathOp, int requestedPoints, double vrefVolts, bool centerAtHalfVref, bool enforceSeamless = true, double timclkHz = DefaultTimclkHz, DacChannelCal dacCal = null, bool zohSincPrecomp = false, bool an4566LinearSpan = false)
        {
            var result = new SignalLabDacPlan
            {
                Ok = false,
                Refusal = "",
                Route = route,
                MathOp = mathOp,
                RequestedPoints = requestedPoints,
                VrefVolts = vrefVolts
            };

            if (recipe == null)
            {
                result.Refusal = "No signal recipe is available.";
                return result;
            }
            if (route == SignalLabDacRoute.Off)
            {
                result.Refusal = "Output route is Off — select Channel A, Channel B, or A + B (sum).";
                return result;
            }
            if (!(vrefVolts > 0.1 && vrefVolts <= 10.0) || double.IsNaN(vrefVolts) || double.IsInfinity(vrefVolts))
            {
                result.Refusal = "DAC Vref must be finite in (0.1 .. 10.0] V.";
                return result;
            }
            bool autoPoints = requestedPoints <= 0;
            if (!autoPoints && (requestedPoints < 16 || requestedPoints > MaxTablePoints))
            {
                result.Refusal = "Table length must be 16.." + MaxTablePoints.ToString(CultureInfo.InvariantCulture) + " points (or 0 for Auto).";
                return result;
            }

            bool needsDual = route == SignalLabDacRoute.ChannelB || route == SignalLabDacRoute.SumAB;
            bool hasDual = recipe.Kind == SignalRecipeKind.Iq || recipe.ChannelB != null;
            if (needsDual && !hasDual)
            {
                result.Refusal = RouteLabel(route)
                    + " requires Channel B enabled in the Dual-Channel panel (or IQ mode).";
                return result;
            }

            double loopHz;
            double maxFreqHz;
            int seedPoints = autoPoints ? DefaultPoints : requestedPoints;
            bool loopApproximate;
            ResolveLoopAndMaxFrequency(recipe, route, seedPoints, out loopHz, out maxFreqHz, out loopApproximate);
            if (!(loopHz > 0.0) || double.IsNaN(loopHz) || double.IsInfinity(loopHz))
            {
                result.Refusal = "Could not resolve a positive loop frequency from this recipe.";
                return result;
            }

            // Respect STM32H743 AN4566 1 MS/s buffered DAC settling ceiling when
            // possible by scaling points/cycle down to >= 16 at higher frequencies,
            // while ensuring synthesis sample rate stays safely above 2.1x highest
            // recipe component and multi-pulse runt patterns have >= 16 pts/pulse.
            int runtFloor = (recipe.RuntEveryNPulses > 1)
                ? Math.Min(MaxTablePoints, recipe.RuntEveryNPulses * 16)
                : 16;
            int effectivePoints = autoPoints
                ? SolveOptimalPointCount(timclkHz, loopHz, maxFreqHz, runtFloor)
                : Math.Max(requestedPoints, runtFloor);
            if (!needsDual && recipe.Kind == SignalRecipeKind.Arbitrary && recipe.Table != null
                && recipe.Table.Length >= 16 && recipe.Table.Length <= MaxTablePoints)
            {
                // Preserve exact sample-for-sample length of an uploaded/IFFT arbitrary LUT
                // unless hardware DAC settling rate requires scaling it down.
                // Auto mode: allow upscaling to 512+ for continuity fidelity at high fs (user 2026-11-27: 290k wall, min 512).
                // Uses periodic resampling (LoopSeam.ResampleLoop) later — no epsilon discontinuity; capped by maxAllowedFs below.
                if (autoPoints && recipe.Table.Length < 512)
                {
                    int autoBest = effectivePoints; // from SolveOptimalPointCount
                    int desired = Math.Max(512, autoBest);
                    // Only upscale if it stays in-spec (buffered) and was auto-chosen; never force over spec
                    if (desired * loopHz <= DacClock.SpecMaxFs && desired <= MaxTablePoints)
                        effectivePoints = desired;
                    else if (recipe.Table.Length < desired && 512 * loopHz <= DacClock.SpecMaxFs)
                        effectivePoints = 512;
                    else
                        effectivePoints = recipe.Table.Length;
                }
                else
                {
                    effectivePoints = recipe.Table.Length;
                }
            }
            double maxAllowedFs = (loopHz <= DacClock.SpecMaxFs / 16.0 && (maxFreqHz <= 0.0 || 2.12 * maxFreqHz <= DacClock.SpecMaxFs))
                ? DacClock.SpecMaxFs
                : DacClock.MaxHardwareFs;
            if (effectivePoints * loopHz > maxAllowedFs)
            {
                int specCap = (int)Math.Floor(maxAllowedFs / loopHz);
                if (specCap < 16) specCap = 16;
                // R719 (F-53): this cap could undercut the runt floor that
                // was computed ABOVE it (runtEvery*16 points, the window the
                // detector needs to see N pulses at all), silently -- the
                // plan then certified a table on which the runt pattern it
                // was asked for cannot exist. A cap that cannot hold the
                // requested pattern is a REFUSAL, not a quiet trim.
                if (runtFloor > 16 && specCap < runtFloor)
                {
                    result.Refusal = "The runt pattern needs at least "
                        + runtFloor.ToString(CultureInfo.InvariantCulture)
                        + " points (" + recipe.RuntEveryNPulses.ToString(CultureInfo.InvariantCulture)
                        + " pulses x 16), but the DAC's settling rate allows only "
                        + specCap.ToString(CultureInfo.InvariantCulture)
                        + " at this loop rate — lower the runt period or the loop frequency.";
                    return result;
                }
                if (specCap < effectivePoints) effectivePoints = specCap;
            }
            if (maxFreqHz > 0.0 && effectivePoints * loopHz <= 2.12 * maxFreqHz)
            {
                int needed = (int)Math.Ceiling((2.15 * maxFreqHz) / loopHz);
                if (needed > MaxTablePoints)
                {
                    result.Refusal = "Carrier/component frequency ("
                        + maxFreqHz.ToString("0.###", CultureInfo.InvariantCulture)
                        + " Hz) exceeds what a " + MaxTablePoints
                        + "-point circular table can represent at loop rate "
                        + loopHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz.";
                    return result;
                }
                if (needed > effectivePoints) effectivePoints = needed;
            }

            // R719 (F-44): the runt pattern divides the loop rate by N, so the
            // table must hold a WHOLE number of pulses — otherwise the runt
            // position (index k*N) shifts by the fractional remainder on
            // every regeneration, and (for the intentionally-discontinuous
            // kinds) the closure pass that would hide it is skipped by
            // design. N = 3 at 4096 points used to mean 1365.33 pulses.
            if (recipe.RuntEveryNPulses > 1 && effectivePoints % recipe.RuntEveryNPulses != 0)
            {
                int rounded = (effectivePoints / recipe.RuntEveryNPulses) * recipe.RuntEveryNPulses;
                if (rounded < runtFloor)
                {
                    result.Refusal = "The runt pattern needs a table length that is a whole multiple of "
                        + recipe.RuntEveryNPulses.ToString(CultureInfo.InvariantCulture)
                        + " pulses; at this loop rate no length from the ladder is both >= "
                        + runtFloor.ToString(CultureInfo.InvariantCulture)
                        + " points and a multiple of N. Lower the runt period or the loop rate.";
                    return result;
                }
                effectivePoints = rounded;
            }

            double synthFs = effectivePoints * loopHz;
            SignalRecipe synthRecipe = SignalRecipe.FromDict(recipe.ToDict());
            ApplySampleRateRecursive(synthRecipe, synthFs);
            if (synthRecipe.Kind == SignalRecipeKind.NoiseBand && synthRecipe.NoiseCutoffHz >= synthFs * 0.5)
            {
                synthRecipe.NoiseCutoffHz = synthFs * 0.45;
            }

            string validationError = synthRecipe.Validate();
            if (validationError != null)
            {
                result.Refusal = validationError;
                return result;
            }

            double[] rawVolts;
            try
            {
                if (needsDual)
                {
                    DualChannelSource pair = SignalFactory.CreatePair(synthRecipe);
                    double[][] both = pair.GeneratePair(effectivePoints);
                    if (route == SignalLabDacRoute.ChannelB)
                    {
                        rawVolts = both[1];
                    }
                    else
                    {
                        rawVolts = ComputeMath(both[0], both[1], mathOp);
                    }
                }
                else if (synthRecipe.Kind == SignalRecipeKind.Iq)
                {
                    DualChannelSource pair = SignalFactory.CreatePair(synthRecipe);
                    rawVolts = pair.GeneratePair(effectivePoints)[0];
                }
                else if (synthRecipe.Kind == SignalRecipeKind.Arbitrary
                    && synthRecipe.Table != null && synthRecipe.Table.Length >= 16)
                {
                    if (synthRecipe.Table.Length == effectivePoints)
                    {
                        rawVolts = (double[])synthRecipe.Table.Clone();
                    }
                    else
                    {
                        // Periodic band-preserving loop resample instead of truncating or repeating part of the table
                        rawVolts = LoopSeam.ResampleLoop(synthRecipe.Table, effectivePoints);
                    }
                }
                else
                {
                    ISampleSource single = SignalFactory.Create(synthRecipe);
                    var fis = single as FaultInjectionSource;
                    if (fis != null && synthRecipe.RuntEveryNPulses > 0)
                    {
                        SignalRecipe baseProbe = SignalRecipe.FromDict(synthRecipe.ToDict());
                        baseProbe.RuntEveryNPulses = 0;
                        double[] probe = SignalFactory.Create(baseProbe).Generate(effectivePoints);
                        if (probe != null && probe.Length > 0)
                        {
                            double pMin = probe[0], pMax = probe[0];
                            for (int pi = 1; pi < probe.Length; pi++)
                            {
                                if (probe[pi] < pMin) pMin = probe[pi];
                                if (probe[pi] > pMax) pMax = probe[pi];
                            }
                            if (pMax > pMin)
                            {
                                fis.SeedRuntLevels(pMin, pMax, 0);
                            }
                        }
                    }
                    rawVolts = single.Generate(effectivePoints);
                }
            }
            catch (Exception ex)
            {
                result.Refusal = ex.Message;
                return result;
            }

            // A short source is not a complete DAC table. Do not let a
            // later fixed-size loop index or pad beyond the actual samples.
            if (rawVolts == null || rawVolts.Length != effectivePoints)
            {
                result.Refusal = "Source produced " + (rawVolts == null ? 0 : rawVolts.Length)
                    + " of " + effectivePoints + " requested table samples; no table was uploaded.";
                return result;
            }

            double preRho;
            double postRho;
            bool closed;
            string contNote;
            if (enforceSeamless)
            {
                bool stepWave = IsIntentionallyDiscontinuous(synthRecipe, route);
                rawVolts = EnforcePeriodicContinuity(rawVolts, stepWave,
                    out preRho, out postRho, out closed, out contNote);
            }
            else
            {
                preRho = rawVolts != null && rawVolts.Length >= 4 ? LoopSeam.SeamRatio(rawVolts) : 0.0;
                postRho = preRho;
                closed = false;
                contNote = "raw";
            }

            DacClock.DacClockPlan clock = DacClock.Solve(timclkHz, loopHz, effectivePoints, 1);
            if (clock.Path == "refused")
            {
                result.ClockPlan = clock;
                result.Refusal = clock.Refusal;
                return result;
            }

            if (zohSincPrecomp && !IsIntentionallyDiscontinuous(synthRecipe, route))
            {
                rawVolts = ApplyZohSincPrecompensation(rawVolts, loopHz, synthFs);
                contNote = string.IsNullOrEmpty(contNote) ? "ZOH-comp" : (contNote + " + ZOH-comp");
            }

            double dcBias = centerAtHalfVref ? (0.5 * vrefVolts) : 0.0;
            bool applyDacTrim = dacCal != null && !dacCal.IsIdentity;
            var pinVolts = new double[effectivePoints];
            var cmdVolts = applyDacTrim ? new double[effectivePoints] : pinVolts;
            double rawLo = double.PositiveInfinity, rawHi = double.NegativeInfinity;
            for (int i = 0; i < effectivePoints; i++)
            {
                double rv = rawVolts[i] + dcBias;
                if (rv < rawLo) rawLo = rv;
                if (rv > rawHi) rawHi = rv;
            }
            double spanScale = 1.0;
            double spanShift = 0.0;
            if (an4566LinearSpan && vrefVolts > 0.6 && rawHi > rawLo)
            {
                double railLo = 0.2;
                double railHi = vrefVolts - 0.2;
                if (rawLo < railLo || rawHi > railHi)
                {
                    double targetSpan = railHi - railLo;
                    double srcSpan = rawHi - rawLo;
                    spanScale = Math.Min(1.0, targetSpan / srcSpan);
                    double midSrc = 0.5 * (rawLo + rawHi);
                    double midDst = 0.5 * (railLo + railHi);
                    spanShift = midDst - midSrc * spanScale;
                }
            }
            double minV = double.PositiveInfinity;
            double maxV = double.NegativeInfinity;
            for (int i = 0; i < effectivePoints; i++)
            {
                double v = (rawVolts[i] + dcBias) * spanScale + spanShift;
                pinVolts[i] = v;
                if (applyDacTrim) cmdVolts[i] = dacCal.PrecompensateVolts(v);
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }

            int clipped;
            ushort[] codes = DacClock.EncodeCodes(cmdVolts, vrefVolts, 12, out clipped);

            // R669 (B11): close the loop. Up to here minV/maxV describe
            // the TARGET and the codes describe the pre-compensated
            // COMMAND — two different domains, and the summary printed
            // the first while the clip counter counted the second. An
            // operator with a GainTrim of 0.90 asking for a full 0..3.3 V
            // swing gets commands up to 3.667 V, which the 12-bit
            // register cannot hold: the plan clipped, and still reported
            // "pin 0.00..3.30 V" because that is what was asked for.
            // Run the quantized codes FORWARD through the pin's own
            // model and report what the pin does.
            double achievedMin = double.PositiveInfinity;
            double achievedMax = double.NegativeInfinity;
            double worstErr = 0.0;
            for (int i = 0; i < codes.Length; i++)
            {
                double cmdQuant = codes[i] / 4096.0 * vrefVolts;
                double pin = applyDacTrim
                    ? cmdQuant * dacCal.GainTrim + dacCal.OffsetVolts
                    : cmdQuant;
                if (pin < achievedMin) achievedMin = pin;
                if (pin > achievedMax) achievedMax = pin;
                double err = Math.Abs(pin - pinVolts[i]);
                if (err > worstErr) worstErr = err;
            }
            // did the REQUEST fit the register on its own?
            int clippedWithoutTrim = 0;
            if (applyDacTrim && clipped > 0)
            {
                for (int i = 0; i < effectivePoints; i++)
                {
                    double code = Math.Round(pinVolts[i] / vrefVolts * 4096.0);
                    if (code < 0 || code > 4095) clippedWithoutTrim++;
                }
            }
            result.TrimCausedClipping = applyDacTrim && clipped > 0 && clippedWithoutTrim == 0;
            result.MinAchievedPinVolts = achievedMin;
            result.MaxAchievedPinVolts = achievedMax;
            result.WorstPinErrorVolts = worstErr;

            result.Ok = true;
            result.TargetLoopHz = loopHz;
            result.EffectivePoints = effectivePoints;
            result.AppliedDcBiasVolts = dcBias;
            result.MinPinVolts = minV;
            result.MaxPinVolts = maxV;
            result.ClippedCount = clipped;
            result.PreSeamRatio = preRho;
            result.PostSeamRatio = postRho;
            result.SeamlessClosed = closed;
            result.ContinuityNote = contNote;
            result.LoopRateApproximate = loopApproximate;
            result.ClockPlan = clock;
            result.PinVolts = pinVolts;
            result.Codes = codes;
            result.DacCalibrated = applyDacTrim;
            result.Summary = FormatSummary(result);
            return result;
        }

        /// <summary>R184: synthesizes a zero-seam bipolar period table of any Signal Lab recipe for direct editing in ArbWaveEditorWindow.</summary>
        public static double[] SynthesizeEditorTable(SignalRecipe recipe, SignalLabDacRoute route, SignalLabMathOp mathOp, int requestedPoints, bool enforceSeamless, out double sampleRateHz, out double loopHz, out string error)
        {
            string verdict;
            return SynthesizeEditorTable(recipe, route, mathOp, requestedPoints, enforceSeamless,
                out sampleRateHz, out loopHz, out error, out verdict);
        }

        /// <summary>R719 (F-08): the same synthesis, but the plan's OWN verdict
        /// comes back with the table. The hand-off used to print "Opened
        /// N-pt seamless period" unconditionally, discarding a clip count it
        /// had already computed and a seam result it had already measured —
        /// the one place in the panel where the honesty stopped. <paramref
        /// name="verdict"/> is the same summary the panel's own readout
        /// prints (FormatSummary), never a sentence invented at the call
        /// site.</summary>
        public static double[] SynthesizeEditorTable(SignalRecipe recipe, SignalLabDacRoute route, SignalLabMathOp mathOp, int requestedPoints, bool enforceSeamless, out double sampleRateHz, out double loopHz, out string error, out string verdict)
        {
            sampleRateHz = 0.0;
            loopHz = 0.0;
            error = null;
            verdict = null;
            SignalLabDacPlan plan = PlanWithMath(recipe, route, mathOp, requestedPoints, DefaultVrefVolts, false, enforceSeamless);
            if (!plan.Ok || plan.PinVolts == null || plan.PinVolts.Length == 0)
            {
                error = string.IsNullOrEmpty(plan.Refusal) ? "Unable to synthesize editor waveform table." : plan.Refusal;
                return null;
            }
            loopHz = plan.TargetLoopHz;
            sampleRateHz = plan.EffectivePoints * plan.TargetLoopHz;
            verdict = FormatSummary(plan);
            return plan.PinVolts;
        }

        private static string FormatSummary(SignalLabDacPlan plan)
        {
            DacClock.DacClockPlan c = plan.ClockPlan;
            string freq = FormatHz(c.Fout);
            string fs = FormatHz(c.Fs);
            string err = c.Path == "exact"
                ? "EXACT (0 ppm)"
                : ("approx (" + c.ErrorPpm.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + " ppm)");
            string clip = plan.ClippedCount > 0
                ? (" · CLIPPED " + plan.ClippedCount + "/" + plan.EffectivePoints + " pts")
                : "";
            string spec = c.RateAboveSpec ? " · unbuffered HS (>1 MS/s)" : "";
            string seam = " · seam ρ=" + plan.PostSeamRatio.ToString("0.00", CultureInfo.InvariantCulture)
                + " (" + (plan.ContinuityNote ?? "ok") + ")";
            // R719 (F-43): a loop rate that came from the combiner's FALLBACK
            // is named. The higher component does not complete a whole number
            // of cycles per loop, so the table cannot repeat exactly — the
            // operator has to know that before believing the seam number.
            string approxLoop = plan.LoopRateApproximate
                ? " · [!] no common loop rate within the 4096-point budget: the loop is the LOWER"
                    + " component's rate — the other component does not complete a whole number"
                    + " of cycles per table (adjust the ratio)"
                : "";
            string routeName = plan.Route == SignalLabDacRoute.SumAB
                ? ("Math " + MathOpLabel(plan.MathOp))
                : RouteLabel(plan.Route);
            // R669 (B11): print the ACHIEVED range. The old line clamped
            // the REQUESTED range into [0, Vref] for display, which is
            // exactly the operation that hid the clip: a request outside
            // the register was silently pulled back inside and shown as
            // if the pin had obeyed. The achieved range needs no clamp —
            // it was computed from codes that are already in range.
            double vMinClamped = plan.MinAchievedPinVolts;
            double vMaxClamped = plan.MaxAchievedPinVolts;
            string calTag = plan.DacCalibrated ? " · CAL-TRIM" : "";
            string trimClip = plan.TrimCausedClipping
                ? (" · TRIM EXCEEDS THE REGISTER (the request fitted; the trimmed command does not — asked "
                    + plan.MinPinVolts.ToString("0.00", CultureInfo.InvariantCulture) + ".."
                    + plan.MaxPinVolts.ToString("0.00", CultureInfo.InvariantCulture) + " V, worst error "
                    + (plan.WorstPinErrorVolts * 1000.0).ToString("0", CultureInfo.InvariantCulture) + " mV)")
                : "";
            return routeName + " · f_out " + freq + " (" + err + ") · "
                + plan.EffectivePoints.ToString(CultureInfo.InvariantCulture) + " pts @ " + fs
                + " (PSC=" + c.Psc + ", ARR=" + c.Arr + ") · pin "
                + vMinClamped.ToString("0.00", CultureInfo.InvariantCulture) + ".."
                + vMaxClamped.ToString("0.00", CultureInfo.InvariantCulture) + " V"
                + seam + calTag + clip + trimClip + spec + approxLoop;
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("0.######", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.######", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.####", CultureInfo.InvariantCulture) + " Hz";
        }

        private static void ApplySampleRateRecursive(SignalRecipe r, double fs)
        {
            if (r == null) return;
            r.SampleRateHz = fs;
            if (r.Kind == SignalRecipeKind.NoiseBand && r.NoiseCutoffHz >= fs * 0.5)
            {
                r.NoiseCutoffHz = fs * 0.45;
            }
            if (r.Modulator != null) ApplySampleRateRecursive(r.Modulator, fs);
            if (r.ChannelB != null) ApplySampleRateRecursive(r.ChannelB, fs);
            if (r.Steps != null)
            {
                for (int i = 0; i < r.Steps.Count; i++)
                {
                    if (r.Steps[i] != null && r.Steps[i].Recipe != null)
                    {
                        ApplySampleRateRecursive(r.Steps[i].Recipe, fs);
                    }
                }
            }
            if (r.Layers != null)
            {
                for (int i = 0; i < r.Layers.Count; i++)
                {
                    if (r.Layers[i] != null && r.Layers[i].Recipe != null)
                    {
                        ApplySampleRateRecursive(r.Layers[i].Recipe, fs);
                    }
                }
            }
        }

        private static void ResolveLoopAndMaxFrequency(SignalRecipe recipe, SignalLabDacRoute route,
            int requestedPoints, out double loopHz, out double maxFreqHz)
        {
            bool approximate;
            ResolveLoopAndMaxFrequency(recipe, route, requestedPoints, out loopHz, out maxFreqHz, out approximate);
        }

        private static void ResolveLoopAndMaxFrequency(SignalRecipe recipe, SignalLabDacRoute route,
            int requestedPoints, out double loopHz, out double maxFreqHz, out bool approximate)
        {
            approximate = false;
            SignalRecipe primary = recipe;
            if (route == SignalLabDacRoute.ChannelB && recipe.Kind != SignalRecipeKind.Iq && recipe.ChannelB != null)
            {
                primary = recipe.BuildChannelB();
            }

            double loopA;
            double maxA;
            bool approximateA;
            ResolveSingleRecipeRates(primary, requestedPoints, out loopA, out maxA, out approximateA);
            approximate = approximateA;

            if (route == SignalLabDacRoute.SumAB && recipe.Kind != SignalRecipeKind.Iq && recipe.ChannelB != null)
            {
                SignalRecipe b = recipe.BuildChannelB();
                double loopB;
                double maxB;
                bool approximateB;
                ResolveSingleRecipeRates(b, requestedPoints, out loopB, out maxB, out approximateB);
                bool approximatePair;
                loopHz = CombineHarmonically(loopA, loopB, out approximatePair);
                approximate = approximate || approximateA || approximateB || approximatePair;
                maxFreqHz = Math.Max(maxA, maxB);
                return;
            }

            // Even when routing Channel B alone, SignalFactory.CreatePair validates
            // Channel A at the shared SampleRateHz — keep maxFreqHz covering both.
            if (route == SignalLabDacRoute.ChannelB && recipe.Kind != SignalRecipeKind.Iq)
            {
                double unusedLoop;
                double otherMax;
                bool otherApprox;
                ResolveSingleRecipeRates(recipe, requestedPoints, out unusedLoop, out otherMax, out otherApprox);
                approximate = approximate || otherApprox;
                maxFreqHz = Math.Max(maxA, otherMax);
            }
            else
            {
                maxFreqHz = maxA;
            }
            loopHz = loopA;
        }

        private static void ResolveSingleRecipeRates(SignalRecipe r, int requestedPoints, out double loopHz, out double maxFreqHz)
        {
            bool approximate;
            ResolveSingleRecipeRates(r, requestedPoints, out loopHz, out maxFreqHz, out approximate);
        }

        private static void ResolveSingleRecipeRates(SignalRecipe r, int requestedPoints, out double loopHz, out double maxFreqHz, out bool approximate)
        {
            approximate = false;
            if (r != null && !r.BaseEnabled && r.Layers != null)
            {
                double stackedLoop = 0.0;
                double stackedMax = 0.0;
                bool anyActive = false;
                for (int i = 0; i < r.Layers.Count; i++)
                {
                    SignalLayerRecipe layer = r.Layers[i];
                    if (layer != null && layer.Enabled && layer.Gain != 0.0 && layer.Recipe != null)
                    {
                        double lLoop;
                        double lMax;
                        bool lApprox;
                        ResolveSingleRecipeRates(layer.Recipe, requestedPoints, out lLoop, out lMax, out lApprox);
                        approximate = approximate || lApprox;
                        if (lMax > stackedMax) stackedMax = lMax;
                        if (lLoop > 0.0)
                        {
                            if (anyActive)
                            {
                                bool cApprox;
                                stackedLoop = CombineHarmonically(stackedLoop, lLoop, out cApprox);
                                approximate = approximate || cApprox;
                            }
                            else
                            {
                                stackedLoop = lLoop;
                            }
                        }
                        anyActive = true;
                    }
                }
                if (anyActive && stackedLoop > 0.0)
                {
                    loopHz = stackedLoop;
                    maxFreqHz = Math.Max(stackedLoop, stackedMax);
                    return;
                }
            }

            ResolveCoreRecipeRates(r, requestedPoints, out loopHz, out maxFreqHz);
            if (r != null && r.Layers != null)
            {
                for (int i = 0; i < r.Layers.Count; i++)
                {
                    SignalLayerRecipe layer = r.Layers[i];
                    if (layer != null && layer.Enabled && layer.Gain != 0.0 && layer.Recipe != null)
                    {
                        double lLoop;
                        double lMax;
                        bool lApprox;
                        ResolveSingleRecipeRates(layer.Recipe, requestedPoints, out lLoop, out lMax, out lApprox);
                        approximate = approximate || lApprox;
                        if (lMax > maxFreqHz) maxFreqHz = lMax;
                        if (lLoop > 0.0)
                        {
                            bool cApprox;
                            loopHz = CombineHarmonically(loopHz, lLoop, out cApprox);
                            approximate = approximate || cApprox;
                        }
                    }
                }
            }
            if (r != null && r.RuntEveryNPulses > 1 && loopHz > 0.0)
            {
                if (loopHz > maxFreqHz) maxFreqHz = loopHz;
                loopHz = loopHz / r.RuntEveryNPulses;
            }
        }

        private static void ResolveCoreRecipeRates(SignalRecipe r, int requestedPoints, out double loopHz, out double maxFreqHz)
        {
            loopHz = 1000.0;
            maxFreqHz = 1000.0;
            if (r == null) return;

            switch (r.Kind)
            {
                case SignalRecipeKind.Tones:
                    if (r.Tones != null && r.Tones.Count > 0)
                    {
                        double baseHz = 0.0;
                        double hiHz = 0.0;
                        for (int i = 0; i < r.Tones.Count; i++)
                        {
                            double f = r.Tones[i].FrequencyHz;
                            if (f > hiHz) hiHz = f;
                            if (f > 0.0)
                            {
                                baseHz = baseHz <= 0.0 ? f : CombineHarmonically(baseHz, f);
                            }
                        }
                        if (baseHz > 0.0)
                        {
                            loopHz = baseHz;
                            maxFreqHz = hiHz;
                            return;
                        }
                    }
                    loopHz = Math.Max(1.0, r.SampleRateHz / Math.Max(16, requestedPoints));
                    maxFreqHz = loopHz;
                    return;

                case SignalRecipeKind.Harmonic:
                    loopHz = r.HarmonicFundamentalHz > 0 ? r.HarmonicFundamentalHz : 1000.0;
                    int hCount = r.HarmonicAmps != null && r.HarmonicAmps.Length > 0 ? r.HarmonicAmps.Length : 1;
                    maxFreqHz = loopHz * hCount;
                    return;

                case SignalRecipeKind.Pwm:
                    loopHz = r.PwmFrequencyHz > 0 ? r.PwmFrequencyHz : 1000.0;
                    maxFreqHz = loopHz;
                    return;

                case SignalRecipeKind.Pulse:
                    loopHz = r.PulsePeriodSec > 0 ? (1.0 / r.PulsePeriodSec) : 1000.0;
                    // R719 (F-45): the EDGE is the fastest feature of a pulse,
                    // not its repetition rate. The solver's whole law is
                    // "fs must exceed 2.12 x maxFreqHz"; with maxFreqHz = the
                    // repetition rate a 1 kHz pulse with 100 ns edges was
                    // permitted 2.12 kS/s (0.002 samples per edge) and the
                    // edge became a one-sample step with no warning. 0.35/tr
                    // is the usual bandwidth of a 10-90 % edge.
                    maxFreqHz = loopHz;
                    {
                        double edgeSec = Math.Max(
                            Math.Max(r.PulseRiseSec > 0 ? r.PulseRiseSec : 0.0,
                                     r.PulseFallSec > 0 ? r.PulseFallSec : 0.0),
                            1e-12);
                        if (edgeSec > 1e-12)
                        {
                            double edgeHz = 0.35 / edgeSec;
                            if (edgeHz > maxFreqHz) maxFreqHz = edgeHz;
                        }
                    }
                    return;

                case SignalRecipeKind.Sweep:
                    if (r.SweepMode == SweepMode.List && r.SweepListHz != null && r.SweepListHz.Length > 0 && r.SweepDwellSec > 0)
                    {
                        loopHz = 1.0 / (r.SweepListHz.Length * r.SweepDwellSec);
                        double hi = 0.0;
                        for (int i = 0; i < r.SweepListHz.Length; i++)
                            if (r.SweepListHz[i] > hi) hi = r.SweepListHz[i];
                        maxFreqHz = hi;
                        return;
                    }
                    if (r.SweepMode == SweepMode.Step && r.SweepStepCount > 1 && r.SweepDwellSec > 0)
                    {
                        loopHz = 1.0 / (r.SweepStepCount * r.SweepDwellSec);
                        maxFreqHz = Math.Max(r.SweepStartHz, r.SweepEndHz);
                        return;
                    }
                    loopHz = r.SweepPeriodSec > 0 ? (1.0 / r.SweepPeriodSec) : 10.0;
                    maxFreqHz = Math.Max(r.SweepStartHz, r.SweepEndHz);
                    return;

                case SignalRecipeKind.Burst:
                    loopHz = r.BurstPeriodSec > 0 ? (1.0 / r.BurstPeriodSec) : 100.0;
                    double innerLoop;
                    double innerMax;
                    ResolveSingleRecipeRates(r.Modulator, requestedPoints, out innerLoop, out innerMax);
                    maxFreqHz = Math.Max(loopHz, innerMax);
                    return;

                case SignalRecipeKind.Sequence:
                    double totalSec = 0.0;
                    double seqMax = 0.0;
                    if (r.Steps != null)
                    {
                        for (int i = 0; i < r.Steps.Count; i++)
                        {
                            SequenceStepRecipe s = r.Steps[i];
                            if (s != null && s.DurationSec > 0 && s.Repeats > 0)
                            {
                                totalSec += s.DurationSec * s.Repeats;
                                double sl;
                                double sm;
                                ResolveSingleRecipeRates(s.Recipe, requestedPoints, out sl, out sm);
                                if (sm > seqMax) seqMax = sm;
                            }
                        }
                    }
                    loopHz = totalSec > 0 ? (1.0 / totalSec) : 10.0;
                    maxFreqHz = Math.Max(loopHz, seqMax);
                    return;

                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Pm:
                case SignalRecipeKind.Fsk:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.Sum:
                case SignalRecipeKind.DsbSc:
                case SignalRecipeKind.Qpsk:
                    double modLoop;
                    double modMax;
                    ResolveSingleRecipeRates(r.Modulator, requestedPoints, out modLoop, out modMax);
                    // R183: IEEE FM/PM/AM/ASK/PSK carrier phase advances at CarrierHz (not CarrierHz + DeviationHz);
                    // DeviationHz expands Nyquist bandwidth (maxFreqHz), while exact circular DMA period closure
                    // locks onto the harmonic GCD of CarrierHz and the periodic Modulator loop!
                    double carrierPeriodHz = r.CarrierHz > 0.0 ? r.CarrierHz : 1000.0;
                    if (r.Kind == SignalRecipeKind.Fsk && r.MarkHz > 0.0)
                    {
                        carrierPeriodHz = CombineHarmonically(carrierPeriodHz, r.MarkHz);
                    }
                    double hiCarrier = r.CarrierHz;
                    if (r.Kind == SignalRecipeKind.Fm && Math.Abs(r.DeviationHz) > 0.0) hiCarrier += Math.Abs(r.DeviationHz);
                    if (r.Kind == SignalRecipeKind.Fsk && r.MarkHz > hiCarrier) hiCarrier = r.MarkHz;
                    maxFreqHz = Math.Max(hiCarrier, modMax);
                    double maxRatio = MaxTablePoints / 8.0; // up to 512 carrier cycles per LUT with >= 8 pts/cycle
                    if (r.Modulator != null && modLoop > 0.0 && carrierPeriodHz / modLoop <= maxRatio)
                    {
                        loopHz = CombineHarmonically(carrierPeriodHz, modLoop);
                    }
                    else
                    {
                        loopHz = carrierPeriodHz;
                    }
                    return;

                case SignalRecipeKind.MultiFsk:
                    double hiFsk = 1000.0;
                    if (r.FskTonesHz != null)
                    {
                        for (int i = 0; i < r.FskTonesHz.Length; i++)
                            if (r.FskTonesHz[i] > hiFsk) hiFsk = r.FskTonesHz[i];
                    }
                    double mfLoop;
                    double mfMax;
                    ResolveSingleRecipeRates(r.Modulator, requestedPoints, out mfLoop, out mfMax);
                    maxFreqHz = Math.Max(hiFsk, mfMax);
                    loopHz = (r.Modulator != null && mfLoop > 0 && hiFsk / mfLoop <= 128.0)
                        ? CombineHarmonically(hiFsk, mfLoop) : hiFsk;
                    return;

                case SignalRecipeKind.Iq:
                    double sym = r.SymbolRateHz > 0 ? r.SymbolRateHz : 1000.0;
                    loopHz = Math.Max(1.0, sym / 16.0);
                    maxFreqHz = sym;
                    return;

                case SignalRecipeKind.Prbs:
                    // R719 (F-57): the loop length is the generator's TRUE
                    // period, 2^n - 1, for every accepted order. This branch
                    // has been wrong twice: it once hard-coded 64 bits for
                    // every order above 7 (PN8 looped a 64-bit window of a
                    // 255-state sequence -- 75 % of the state space missing,
                    // spectral line spacing off by 3.98x; PN25 was off by
                    // 524 288x), and it then clamped the order to 12 while
                    // Validate() accepts 3..32, which is the same class of
                    // silent substitution. PrbsGenerator itself produces the
                    // full 2^n - 1 period, so the planner must agree with it.
                    double bitRate = r.PrbsBitRateHz > 0 ? r.PrbsBitRateHz : 1000.0;
                    int order = Math.Max(2, Math.Min(32, r.PrbsOrder));
                    long seqBits = (1L << order) - 1L;
                    loopHz = bitRate / (double)seqBits;
                    maxFreqHz = bitRate;
                    // A table shorter than one full period cannot show the
                    // sequence: it would loop a FRAGMENT and the line spacing
                    // (the reason a PRBS is used at all) would be wrong. Say
                    // so instead of truncating -- the point-count solver sizes
                    // the table, and this is the one thing it cannot fix.
                    if (requestedPoints > 0 && requestedPoints < seqBits)
                    {
                        loopHz = bitRate / (double)Math.Max(1, requestedPoints);
                    }
                    return;

                case SignalRecipeKind.Arbitrary:
                    int tblLen = r.Table != null && r.Table.Length >= 16 ? r.Table.Length : Math.Max(16, requestedPoints);
                    loopHz = Math.Max(1.0, r.SampleRateHz / tblLen);
                    maxFreqHz = loopHz;
                    return;

                case SignalRecipeKind.Library:
                    int libLen = r.LibraryPoints >= 16 ? r.LibraryPoints : Math.Max(16, requestedPoints);
                    loopHz = Math.Max(1.0, r.SampleRateHz / libLen);
                    maxFreqHz = loopHz;
                    return;

                default: // NoiseBand, etc.
                    loopHz = Math.Max(1.0, r.SampleRateHz / Math.Max(16, requestedPoints));
                    maxFreqHz = loopHz;
                    return;
            }
        }

        /// <summary>R181: Lightweight, frequency-adaptive default preview &amp; live rolling
        /// window duration (seconds). Defaults to a standard 10–20 ms oscilloscope window
        /// (~12 cycles when periodic, 15 ms when non-periodic) so preview/math/view changes
        /// synthesize instantly without 1.365 s (65,536-sample) freezes or solid-color aliasing.</summary>
        public static double ComputePreviewWindowSeconds(double loopHz)
        {
            if (!double.IsNaN(loopHz) && !double.IsInfinity(loopHz) && loopHz > 0.0)
            {
                double maxWin = loopHz < 300.0 ? 0.040 : 0.020;
                double adaptive = Math.Max(4.0 / loopHz, Math.Min(0.020, 12.0 / loopHz));
                return Math.Max(2e-6, Math.Min(maxWin, adaptive));
            }
            return 0.015;
        }

        /// <summary>R181: Lightweight sample count for Signal Lab preview synthesis,
        /// clamped to [256 .. 8192] samples around ComputePreviewWindowSeconds(loopHz).</summary>
        public static int ComputePreviewSampleCount(double sampleRateHz, double loopHz)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                return 1024;
            }
            double winSec = ComputePreviewWindowSeconds(loopHz);
            double pts = Math.Round(winSec * sampleRateHz, MidpointRounding.AwayFromZero);
            if (pts < 256.0) return 256;
            if (pts > 8192.0) return 8192;
            return (int)pts;
        }

        /// <summary>Find an exact fundamental period covering both f1 and f2 when
        /// their ratio fits inside the circular DAC LUT with &gt;= 8 pts/cycle
        /// (up to 512 cycles of the higher tone per table); otherwise fall back to lo.</summary>
        private static double CombineHarmonically(double f1, double f2)
        {
            bool approximate;
            return CombineHarmonically(f1, f2, out approximate);
        }

        /// <summary>R719 (F-43): the same search, but the FALLBACK is now
        /// reported. Returning `lo` when no k <= 512 closes the pair means
        /// "the higher component completes 1.0007 cycles per loop" — and
        /// every caller treated the answer as exact, sizing the table and
        /// the LUT period for a common rate that does not exist. The note
        /// reaches the plan (LoopRateApproximate) and its summary.</summary>
        private static double CombineHarmonically(double f1, double f2, out bool approximate)
        {
            approximate = false;
            if (f1 <= 0) return f2;
            if (f2 <= 0) return f1;
            double lo = Math.Min(f1, f2);
            double hi = Math.Max(f1, f2);
            if (Math.Abs(hi - lo) <= 1e-12 * Math.Max(1.0, hi)) return lo;
            for (int k = 1; k <= 512; k++)
            {
                double f0 = lo / k;
                double m = hi / f0;
                if (Math.Abs(m - Math.Round(m)) <= 1e-4 && m <= (MaxTablePoints / 8.0))
                {
                    return f0;
                }
            }
            approximate = true;
            return lo;
        }
    }
}
