// =====================================================================
// ENF OcsFFT — Core / Signals / MsoMathEngine.cs
// ---------------------------------------------------------------------------
// R180 — DYNAMIC CROSS-DOMAIN MSO MATH & CHANGE ANALYTICS ENGINE.
//
// Evaluates arbitrary cross-domain expressions combining Analog waveforms
// (CH1..CH4), Digital lanes (D0..D12 projected onto [0 .. LogicHighVolts]),
// and cascaded Math channels (M1..M6) on a unified sample grid, and produces
// a quantitative impact report explaining exactly how the output changed
// relative to Source A (ΔVpp, ΔVrms in % and dB, ΔDC, duty/gate ratio,
// crossings, estimated frequency, and Pearson correlation).
// =====================================================================

using System;
using System.Runtime.CompilerServices;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Cross-domain MSO math operators available on each dynamic Math card.</summary>
    public enum MsoMathOp
    {
        Add = 0,
        Subtract = 1,
        Multiply = 2,
        Divide = 3,
        GateHigh = 4,
        SampleHoldRise = 5,
        DigitalAnd = 6,
        DigitalOr = 7,
        DigitalXor = 8,
        Derivative = 9,         // legacy, display-scaled differences
        IntegralAc = 10,       // legacy, display-scaled AC accumulator
        DerivativePerSecond = 11,
        IntegralSeconds = 12
    }

    /// <summary>R668 (MS-08): THE UNIT OF A CHAIN.
    ///
    /// The old engine labelled every result from the OPERATOR ALONE:
    /// Multiply printed "[A]*[B]", dA/dt printed "[A]/s", and Add printed
    /// nothing at all. "[A]" meant "whatever A was", which is exactly the
    /// quantity nobody was tracking, so a two-card chain
    ///
    ///     M1 = dCH1/dt          really V/s
    ///     M2 = M1 + CH2         really (V/s) + V  — not a quantity
    ///
    /// rendered as a clean "[A]" with the apology "input units/provenance
    /// unverified" underneath it. The apology was true and useless: the
    /// engine had all the information needed to know M2 is nonsense and
    /// chose to print a span, an RMS and a mean for it instead.
    ///
    /// This is the smallest algebra that fixes it: exponents of VOLTS and
    /// SECONDS, plus one contamination flag for quantities the legacy
    /// display-scaled operators produce (those are scaled by the plot, not
    /// by the clock, so they have no dimension at all and may not be
    /// combined with anything that does). Multiplying adds exponents,
    /// dividing subtracts them, and the identity that proves it works is
    /// the one the owner can check by eye:
    ///
    ///     integral of (dA/dt) dt  ==  V/s * s  ==  V
    ///
    /// — the unit comes home. Adding requires both sides to be the SAME
    /// quantity, which is the clause that catches the chain above.</summary>
    public sealed class MsoMathUnit
    {
        /// <summary>Exponent of volts.</summary>
        public readonly int VoltExponent;
        /// <summary>Exponent of seconds.</summary>
        public readonly int SecondExponent;
        /// <summary>True for the legacy display-scaled operators, whose
        /// output is scaled by the plot. Such a value has no dimension
        /// and must not be added to one that has.</summary>
        public readonly bool DisplayScaled;
        /// <summary>False once an operation combined two quantities that
        /// are not the same kind. It never becomes true again — a chain
        /// does not recover from adding volts to volts-per-second.</summary>
        public readonly bool Coherent;

        public static readonly MsoMathUnit Volts = new MsoMathUnit(1, 0, false, true);
        public static readonly MsoMathUnit Dimensionless = new MsoMathUnit(0, 0, false, true);
        public static readonly MsoMathUnit Display = new MsoMathUnit(0, 0, true, true);
        public static readonly MsoMathUnit Incoherent = new MsoMathUnit(0, 0, false, false);

        public MsoMathUnit(int voltExponent, int secondExponent, bool displayScaled, bool coherent)
        {
            VoltExponent = voltExponent;
            SecondExponent = secondExponent;
            DisplayScaled = displayScaled;
            Coherent = coherent;
        }

        public bool SameKindAs(MsoMathUnit other)
        {
            if (other == null) return false;
            return VoltExponent == other.VoltExponent
                && SecondExponent == other.SecondExponent
                && DisplayScaled == other.DisplayScaled;
        }

        public MsoMathUnit Times(MsoMathUnit other)
        {
            if (other == null) return Incoherent;
            return new MsoMathUnit(VoltExponent + other.VoltExponent,
                SecondExponent + other.SecondExponent,
                DisplayScaled || other.DisplayScaled,
                Coherent && other.Coherent);
        }

        public MsoMathUnit DividedBy(MsoMathUnit other)
        {
            if (other == null) return Incoherent;
            return new MsoMathUnit(VoltExponent - other.VoltExponent,
                SecondExponent - other.SecondExponent,
                DisplayScaled || other.DisplayScaled,
                Coherent && other.Coherent);
        }

        /// <summary>The rendered unit: "V", "V/s", "V*s", "V^2", "1" for a
        /// cancelled ratio, and the honest refusal when the chain stopped
        /// being a quantity.</summary>
        public string Symbol()
        {
            if (!Coherent) return "MIXED UNITS (not a quantity)";
            if (DisplayScaled) return "display-scaled (no unit)";
            if (VoltExponent == 0 && SecondExponent == 0) return "1";
            string numV = Part("V", VoltExponent > 0 ? VoltExponent : 0);
            string numS = Part("s", SecondExponent > 0 ? SecondExponent : 0);
            string denV = Part("V", VoltExponent < 0 ? -VoltExponent : 0);
            string denS = Part("s", SecondExponent < 0 ? -SecondExponent : 0);
            string num = numV.Length > 0 && numS.Length > 0 ? numV + "*" + numS : numV + numS;
            string den = denV.Length > 0 && denS.Length > 0 ? denV + "*" + denS : denV + denS;
            if (num.Length == 0) num = "1";
            return den.Length == 0 ? num : (num + "/"
                + (denV.Length > 0 && denS.Length > 0 ? "(" + den + ")" : den));
        }

        private static string Part(string name, int exponent)
        {
            if (exponent <= 0) return string.Empty;
            return exponent == 1 ? name
                : (name + "^" + exponent.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The unit of one operation's RESULT, given its operands.
        /// The single place in the tree that knows these rules.</summary>
        public static MsoMathUnit Result(MsoMathOp op, MsoMathUnit a, MsoMathUnit b)
        {
            if (a == null) a = Incoherent;
            if (b == null) b = Incoherent;
            switch (op)
            {
                case MsoMathOp.Add:
                case MsoMathOp.Subtract:
                    // The clause that catches the chain in the summary
                    // above: a sum is only a quantity when both sides are
                    // the same quantity.
                    return a.SameKindAs(b) && a.Coherent && b.Coherent ? a : Incoherent;
                case MsoMathOp.Multiply:
                    return a.Times(b);
                case MsoMathOp.Divide:
                    return a.DividedBy(b);
                case MsoMathOp.GateHigh:
                case MsoMathOp.SampleHoldRise:
                    // B only decides WHEN; the samples that survive are A's.
                    return a.Coherent ? a : Incoherent;
                case MsoMathOp.DigitalAnd:
                case MsoMathOp.DigitalOr:
                case MsoMathOp.DigitalXor:
                    // The output is the logic-high rail: volts again, but
                    // a rail chosen by the window rather than measured.
                    return Volts;
                case MsoMathOp.DerivativePerSecond:
                    return a.DividedBy(new MsoMathUnit(0, 1, false, true));
                case MsoMathOp.IntegralSeconds:
                    return a.Times(new MsoMathUnit(0, 1, false, true));
                case MsoMathOp.Derivative:
                case MsoMathOp.IntegralAc:
                    return Display;
                default:
                    return Incoherent;
            }
        }
    }

    /// <summary>Legacy numeric impact fields. The historical *Volts names and
    /// delta fields are retained for compatibility; inputs can be cascaded
    /// math, so dimensional compatibility or calibration is NOT guaranteed.
    /// SummaryText labels output units relative to A/B and omits potentially
    /// dimensionally invalid voltage/dB comparisons.</summary>
    public sealed class MsoMathImpact
    {
        public double MinVolts;
        public double MaxVolts;
        public double VppVolts;
        public double VrmsVolts;
        public double MeanVolts;
        public double SourceAVppVolts;
        public double SourceAVrmsVolts;
        public double SourceAMeanVolts;
        public double DeltaVppVolts;
        public double DeltaVppPercent;
        public double DeltaVrmsDb;
        public double DeltaMeanVolts;
        public double ActivePercent;
        public int EdgeCount;
        public double EstimatedFreqHz;
        public double CorrelationWithA;
        public string SummaryText;
    }

    /// <summary>Complete output of one dynamic MSO Math channel evaluation.</summary>
    public sealed class MsoMathResult
    {
        public double[] Samples;
        public MsoMathImpact Impact;

        /// <summary>R668 (MS-08): the unit of these samples, tracked
        /// through the whole chain rather than guessed from the last
        /// operator. Never null.</summary>
        public MsoMathUnit Unit = MsoMathUnit.Incoherent;
    }

    /// <summary>Pure cross-domain MSO math &amp; delta-analytics engine.</summary>
    public static class MsoMathEngine
    {
        public const double DefaultLogicHighVolts = 3.3;
        public const double DefaultLogicThresholdVolts = 1.65;

        public static string OperatorSymbol(MsoMathOp op)
        {
            switch (op)
            {
                case MsoMathOp.Subtract: return "A \u2212 B";
                case MsoMathOp.Multiply: return "A \u00d7 B";
                case MsoMathOp.Divide: return "A / B";
                case MsoMathOp.GateHigh: return "Gate(A | B=1)";
                case MsoMathOp.SampleHoldRise: return "S&H(A @ B\u2191)";
                case MsoMathOp.DigitalAnd: return "AND(A, B)";
                case MsoMathOp.DigitalOr: return "OR(A, B)";
                case MsoMathOp.DigitalXor: return "XOR(A, B)";
                case MsoMathOp.Derivative: return "difference (display-scaled)";
                case MsoMathOp.IntegralAc: return "AC accumulator (display-scaled)";
                case MsoMathOp.DerivativePerSecond: return "dA/dt ([A]/s)";
                case MsoMathOp.IntegralSeconds: return "integral of A ([A]*s)";
                default: return "A + B";
            }
        }

        public static bool UsesSecondOperand(MsoMathOp op)
        {
            return op != MsoMathOp.Derivative && op != MsoMathOp.IntegralAc
                && op != MsoMathOp.DerivativePerSecond && op != MsoMathOp.IntegralSeconds;
        }

        /// <summary>R666 (MS-02): WHAT PUTTING TWO DOMAINS ON ONE GRID
        /// ACTUALLY DID. A digital lane is sampled on the digital clock and
        /// an analog channel on the analog clock; making them one array is
        /// a RESAMPLE, and the only resample here is nearest-sample index
        /// truncation -- idx = (int)(i * srcLen / targetLength). That is
        /// not interpolation and never was. It costs up to one whole source
        /// sample of timing error per point, it is not a filter so it
        /// aliases whatever sits above the new Nyquist, and on top of all
        /// of it the SKEW between the two acquisition domains is unknown
        /// unless a shared trigger and clock were proved -- which this code
        /// cannot prove and must not assume.
        ///
        /// The arithmetic is unchanged (changing it would change every
        /// shipped result). What changes is that it now SAYS what it did,
        /// and callers carry that sentence to the face. Describe() is the
        /// one place that sentence is written.</summary>
        public sealed class GridProvenance
        {
            /// <summary>True when the source already sat on the target grid
            /// and not a single sample was invented or dropped.</summary>
            public bool Native;
            public int SourceLength;
            public int TargetLength;
            /// <summary>Upper bound for floor-mapping error in source samples
            /// (0 when native); independent of the resampling ratio.</summary>
            public double WorstShiftSamples;
            public string Note;
        }

        /// <summary>R666 (MS-02): the sentence that must travel with any
        /// vector this class put on a foreign grid.</summary>
        public static GridProvenance Describe(int sourceLength, int targetLength, string what)
        {
            var p = new GridProvenance
            {
                SourceLength = sourceLength,
                TargetLength = targetLength,
                Native = sourceLength == targetLength && targetLength > 0
            };
            if (p.Native)
            {
                p.WorstShiftSamples = 0.0;
                p.Note = null;
                return p;
            }
            if (targetLength <= 0 || sourceLength <= 0)
            {
                p.WorstShiftSamples = double.NaN;
                p.Note = what + ": no samples to place on the grid.";
                return p;
            }
            // floor(i * sourceLength / targetLength) differs from the ideal
            // fractional source index by less than one source sample.
            p.WorstShiftSamples = 1.0;
            p.Note = what + " was nearest-sample resampled "
                + sourceLength.ToString("N0", CultureInfo.InvariantCulture) + " \u2192 "
                + targetLength.ToString("N0", CultureInfo.InvariantCulture)
                + " (no interpolation, no anti-alias filter; "
                + "less than 1 source sample of floor-mapping error per point;"
                + " coarse source spacing and aliasing remain), and the skew between the"
                + " acquisition domains is unknown unless a shared trigger and clock were proved.";
            return p;
        }

        /// <summary>Project a digital lane bit out of packed bus words onto an analog-compatible
        /// voltage array [0 .. logicHighVolts] aligned to targetLength.</summary>
        public static double[] DigitalLaneToVolts(uint[] digitalWords, int lane, int targetLength, double logicHighVolts)
        {
            if (targetLength <= 0) return new double[0];
            if (digitalWords == null || digitalWords.Length == 0 || lane < 0 || lane >= 32)
                return null;
            var res = new double[targetLength];
            double vHigh = (double.IsNaN(logicHighVolts) || double.IsInfinity(logicHighVolts) || logicHighVolts <= 0.0)
                ? DefaultLogicHighVolts : logicHighVolts;
            uint mask = 1u << lane;
            int srcLen = digitalWords.Length;
            if (srcLen == targetLength)
            {
                for (int i = 0; i < targetLength; i++)
                    res[i] = (digitalWords[i] & mask) != 0u ? vHigh : 0.0;
            }
            else
            {
                // Integer-exact floor mapping: idx = floor(i * srcLen / targetLength) — no FP drift at n=4M.
                for (int i = 0; i < targetLength; i++)
                {
                    int idx = (int)((long)i * srcLen / targetLength);
                    // bounds are structurally guaranteed, but keep clamp for safety
                    if ((uint)idx >= (uint)srcLen) idx = srcLen - 1;
                    res[i] = (digitalWords[idx] & mask) != 0u ? vHigh : 0.0;
                }
            }
            return res;
        }

        /// <summary>Resample/pad an analog array onto targetLength using nearest-sample mapping.</summary>
        public static double[] AlignAnalogLength(double[] source, int targetLength)
        {
            if (targetLength <= 0) return new double[0];
            if (source == null || source.Length == 0) return null;
            if (source.Length == targetLength)
            {
                var copy = new double[targetLength];
                Array.Copy(source, copy, targetLength);
                return copy;
            }
            var res = new double[targetLength];
            int srcLen = source.Length;
            for (int i = 0; i < targetLength; i++)
            {
                int idx = (int)((long)i * srcLen / targetLength);
                if ((uint)idx >= (uint)srcLen) idx = srcLen - 1;
                res[i] = source[idx];
            }
            return res;
        }

        /// <summary>Evaluate a cross-domain MSO math operation and compute its analytical impact report.</summary>
        public static MsoMathResult Evaluate(
            double[] a,
            double[] b,
            MsoMathOp op,
            double sampleRateHz,
            double logicHighVolts = DefaultLogicHighVolts,
            double thresholdVolts = DefaultLogicThresholdVolts)
        {
            // R668 (MS-08): a caller that does not track units gets the
            // old behaviour with the old label — both operands assumed to
            // be volts, which is true for every raw channel and false for
            // every cascaded math channel. The overload below is how a
            // chain says what it actually holds.
            return Evaluate(a, b, op, sampleRateHz, logicHighVolts, thresholdVolts,
                MsoMathUnit.Volts, MsoMathUnit.Volts);
        }

        /// <summary>R668 (MS-08): the same evaluation, told the units of
        /// its two operands so the result can carry the unit of the CHAIN
        /// instead of the unit of the last operator.</summary>
        public static MsoMathResult Evaluate(
            double[] a,
            double[] b,
            MsoMathOp op,
            double sampleRateHz,
            double logicHighVolts,
            double thresholdVolts,
            MsoMathUnit unitA,
            MsoMathUnit unitB)
        {
            if (op < MsoMathOp.Add || op > MsoMathOp.IntegralSeconds)
                return Unavailable("Unknown MSO math operation.");
            if (a == null || a.Length == 0)
                return Unavailable("Source A has no samples.");
            int n = a.Length;
            if (UsesSecondOperand(op) && (b == null || b.Length != n))
                return Unavailable("Source B is missing or has a different sample count; alignment is unknown.");
            if (!IsFinite(sampleRateHz) || !(sampleRateHz > 0.0))
                return Unavailable("The sample rate is not positive and finite.");
            // Fused finite check is done inside each op loop below to avoid a separate full pass (saves ~1M checks per card at 1M samples).
            // A separate pre-scan is retained only for the zero-cost early refusal of NaN at index 0 when n is huge and the
            // operation would otherwise allocate y before refusing — we check lazily instead.
            bool logicOutput = op == MsoMathOp.DigitalAnd || op == MsoMathOp.DigitalOr || op == MsoMathOp.DigitalXor;
            bool needsThreshold = logicOutput || op == MsoMathOp.GateHigh || op == MsoMathOp.SampleHoldRise;
            if (logicOutput && (!IsFinite(logicHighVolts) || !(logicHighVolts > 0.0)))
                return Unavailable("The logic-high voltage is not positive and finite.");
            if (needsThreshold && !IsFinite(thresholdVolts))
                return Unavailable("The logic threshold is not finite.");
            double vHigh = logicHighVolts;
            double vTh = thresholdVolts;
            double fs = sampleRateHz;

            var y = new double[n];
            switch (op)
            {
                case MsoMathOp.Add:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = va + vb;
                    }
                    break;

                case MsoMathOp.Subtract:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = va - vb;
                    }
                    break;

                case MsoMathOp.Multiply:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = va * vb;
                    }
                    break;

                case MsoMathOp.Divide:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (vb == 0.0) return Unavailable("Division by zero at sample " + i.ToString(CultureInfo.InvariantCulture) + "; no clipped value was substituted.");
                        y[i] = va / vb;
                    }
                    break;

                case MsoMathOp.GateHigh:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = vb >= vTh ? va : 0.0;
                    }
                    break;

                case MsoMathOp.SampleHoldRise:
                {
                    double a0 = a[0], b0 = b[0];
                    if (!IsFinite(a0)) return Unavailable("Source A contains a non-finite sample at index 0.");
                    if (!IsFinite(b0)) return Unavailable("Source B contains a non-finite sample at index 0.");
                    double held = a0;
                    bool prevHigh = b0 >= vTh;
                    y[0] = held;
                    for (int i = 1; i < n; i++)
                    {
                        double av = a[i], bv = b[i];
                        if (!IsFinite(av)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(bv)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        bool nowHigh = bv >= vTh;
                        if (nowHigh && !prevHigh) held = av;
                        prevHigh = nowHigh;
                        y[i] = held;
                    }
                    break;
                }

                case MsoMathOp.DigitalAnd:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = (va >= vTh && vb >= vTh) ? vHigh : 0.0;
                    }
                    break;

                case MsoMathOp.DigitalOr:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = (va >= vTh || vb >= vTh) ? vHigh : 0.0;
                    }
                    break;

                case MsoMathOp.DigitalXor:
                    for (int i = 0; i < n; i++)
                    {
                        double va = a[i], vb = b[i];
                        if (!IsFinite(va)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(vb)) return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        y[i] = ((va >= vTh) ^ (vb >= vTh)) ? vHigh : 0.0;
                    }
                    break;

                case MsoMathOp.Derivative:
                {
                    if (n == 1)
                    {
                        if (!IsFinite(a[0])) return Unavailable("Source A contains a non-finite sample at index 0.");
                        y[0] = 0.0;
                    }
                    else
                    {
                        if (!IsFinite(a[0])) return Unavailable("Source A contains a non-finite sample at index 0.");
                        double maxAbsDiff = 0.0;
                        for (int i = 1; i < n; i++)
                        {
                            double av = a[i], av1 = a[i-1];
                            if (!IsFinite(av)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                            if (!IsFinite(av1)) return Unavailable("Source A contains a non-finite sample at index " + (i-1).ToString(CultureInfo.InvariantCulture) + ".");
                            double d = av - av1;
                            y[i] = d;
                            double ad = Math.Abs(d);
                            if (ad > maxAbsDiff) maxAbsDiff = ad;
                        }
                        y[0] = y[1];
                        if (maxAbsDiff > 1e-12)
                        {
                            double refVpp = PeakToPeak(a);
                            double targetPeak = refVpp > 1e-9 ? (0.5 * refVpp) : 1.0;
                            double gain = targetPeak / maxAbsDiff;
                            for (int i = 0; i < n; i++) y[i] *= gain;
                        }
                    }
                    break;
                }

                case MsoMathOp.IntegralAc:
                {
                    double meanA = 0.0;
                    for (int i = 0; i < n; i++)
                    {
                        double av = a[i];
                        if (!IsFinite(av)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        meanA += av;
                    }
                    meanA /= n;
                    double acc = 0.0;
                    double maxAbsAcc = 0.0;
                    double dt = 1.0 / fs;
                    for (int i = 0; i < n; i++)
                    {
                        double av = a[i];
                        // finite already validated above
                        acc += (av - meanA) * dt;
                        y[i] = acc;
                        double aa = Math.Abs(acc);
                        if (aa > maxAbsAcc) maxAbsAcc = aa;
                    }
                    if (maxAbsAcc > 1e-12)
                    {
                        double refVpp = PeakToPeak(a);
                        double targetPeak = refVpp > 1e-9 ? (0.5 * refVpp) : 1.0;
                        double gain = targetPeak / maxAbsAcc;
                        for (int i = 0; i < n; i++) y[i] *= gain;
                    }
                    break;
                }

                case MsoMathOp.DerivativePerSecond:
                {
                    if (n < 2) return Unavailable("A derivative needs at least two samples.");
                    for (int i = 1; i < n; i++)
                    {
                        double av = a[i], av1 = a[i-1];
                        if (!IsFinite(av)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(av1)) return Unavailable("Source A contains a non-finite sample at index " + (i-1).ToString(CultureInfo.InvariantCulture) + ".");
                        double diff = av - av1;
                        y[i] = IsFinite(diff) ? diff * fs : av * fs - av1 * fs;
                    }
                    y[0] = y[1];
                    break;
                }

                case MsoMathOp.IntegralSeconds:
                {
                    double acc = 0.0;
                    if (!IsFinite(a[0])) return Unavailable("Source A contains a non-finite sample at index 0.");
                    y[0] = 0.0;
                    for (int i = 1; i < n; i++)
                    {
                        double av = a[i], av1 = a[i-1];
                        if (!IsFinite(av)) return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                        if (!IsFinite(av1)) return Unavailable("Source A contains a non-finite sample at index " + (i-1).ToString(CultureInfo.InvariantCulture) + ".");
                        double diff = av - av1;
                        double avg = IsFinite(diff) ? av1 + diff * 0.5 : av1 * 0.5 + av * 0.5;
                        acc += avg / fs;
                        y[i] = acc;
                    }
                    break;
                }
            }

            for (int i = 0; i < n; i++)
                if (!IsFinite(y[i]))
                    return Unavailable("The math result is non-finite at sample " + i.ToString(CultureInfo.InvariantCulture) + ".");
            MsoMathUnit unit = MsoMathUnit.Result(op, unitA, unitB);
            MsoMathImpact impact = BuildImpact(y, a, fs, op, unit);
            if (!IsFinite(impact.MinVolts) || !IsFinite(impact.MaxVolts) || !IsFinite(impact.VppVolts)
                || !IsFinite(impact.VrmsVolts) || !IsFinite(impact.MeanVolts)
                || !IsFinite(impact.SourceAVppVolts) || !IsFinite(impact.SourceAVrmsVolts)
                || !IsFinite(impact.SourceAMeanVolts) || !IsFinite(impact.DeltaVppVolts)
                || !IsFinite(impact.DeltaVppPercent) || !IsFinite(impact.DeltaVrmsDb)
                || !IsFinite(impact.DeltaMeanVolts) || !IsFinite(impact.ActivePercent)
                || !IsFinite(impact.EstimatedFreqHz) || !IsFinite(impact.CorrelationWithA))
                return Unavailable("Math impact is outside the finite numerical range.");
            return new MsoMathResult
            {
                Samples = y,
                Impact = impact,
                Unit = unit
            };
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static MsoMathResult Unavailable(string reason)
        {
            // Null propagates through the MSO math chain and clears its chart.
            // NaN metrics and -1 edges prevent zero from masquerading as data.
            return new MsoMathResult
            {
                Samples = null,
                Impact = new MsoMathImpact
                {
                    MinVolts = double.NaN, MaxVolts = double.NaN, VppVolts = double.NaN,
                    VrmsVolts = double.NaN, MeanVolts = double.NaN,
                    SourceAVppVolts = double.NaN, SourceAVrmsVolts = double.NaN,
                    SourceAMeanVolts = double.NaN, DeltaVppVolts = double.NaN,
                    DeltaVppPercent = double.NaN, DeltaVrmsDb = double.NaN,
                    DeltaMeanVolts = double.NaN, ActivePercent = double.NaN,
                    EdgeCount = -1, EstimatedFreqHz = double.NaN,
                    CorrelationWithA = double.NaN, SummaryText = "Unavailable: " + reason
                }
            };
        }

        private static double SafeVal(double[] arr, int index)
        {
            if (arr == null || arr.Length == 0) return 0.0;
            int idx = index < arr.Length ? index : arr.Length - 1;
            if (idx < 0) return 0.0;
            double v = arr[idx];
            return (double.IsNaN(v) || double.IsInfinity(v)) ? 0.0 : v;
        }

        private static double PeakToPeak(double[] arr)
        {
            if (arr == null || arr.Length == 0) return 0.0;
            double lo = double.PositiveInfinity;
            double hi = double.NegativeInfinity;
            for (int i = 0; i < arr.Length; i++)
            {
                double v = SafeVal(arr, i);
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
            return hi >= lo ? (hi - lo) : 0.0;
        }

        private static MsoMathImpact BuildImpact(double[] y, double[] a, double fs, MsoMathOp op, MsoMathUnit unit)
        {
            int n = y.Length;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            double sumY = 0.0, sumSqY = 0.0;
            double minA = double.PositiveInfinity, maxA = double.NegativeInfinity;
            double sumA = 0.0, sumSqA = 0.0;
            int activeCount = 0;

            for (int i = 0; i < n; i++)
            {
                double vy = y[i];
                if (vy < minY) minY = vy;
                if (vy > maxY) maxY = vy;
                sumY += vy;
                sumSqY += vy * vy;
                if (Math.Abs(vy) > 1e-4) activeCount++;

                double va = SafeVal(a, i);
                if (va < minA) minA = va;
                if (va > maxA) maxA = va;
                sumA += va;
                sumSqA += va * va;
            }

            double vppY = maxY >= minY ? (maxY - minY) : 0.0;
            double meanY = sumY / n;
            double rmsY = Math.Sqrt(sumSqY / n);

            double vppA = maxA >= minA ? (maxA - minA) : 0.0;
            double meanA = sumA / n;
            double rmsA = Math.Sqrt(sumSqA / n);

            double midY = 0.5 * (minY + maxY);
            double hyst = 0.1 * vppY;
            int edges = 0;
            int firstRise = -1, lastRise = -1, riseCount = 0;
            if (vppY > 1e-6 && n >= 2)
            {
                int state = y[0] >= midY ? 1 : 0;
                for (int i = 1; i < n; i++)
                {
                    double vy = y[i];
                    if (state == 0 && vy >= midY + hyst)
                    {
                        state = 1;
                        edges++;
                        if (firstRise < 0) firstRise = i;
                        lastRise = i;
                        riseCount++;
                    }
                    else if (state == 1 && vy <= midY - hyst)
                    {
                        state = 0;
                        edges++;
                    }
                }
            }
            double estFreq = (riseCount >= 2 && lastRise > firstRise)
                ? ((riseCount - 1) * fs / (lastRise - firstRise))
                : 0.0;

            double cov = 0.0, varY = 0.0, varA = 0.0;
            for (int i = 0; i < n; i++)
            {
                double dy = y[i] - meanY;
                double da = SafeVal(a, i) - meanA;
                cov += dy * da;
                varY += dy * dy;
                varA += da * da;
            }
            bool correlationAvailable = varY > 1e-18 && varA > 1e-18;
            double corr = correlationAvailable
                ? ((cov / Math.Sqrt(varY)) / Math.Sqrt(varA))
                : 0.0; // legacy field; the text below does not call this a measured r

            double dVpp = vppY - vppA;
            double dVppPct = vppA > 1e-9 ? (100.0 * dVpp / vppA) : 0.0;
            double dRmsDb = (rmsA > 1e-9 && rmsY > 1e-9)
                ? (20.0 * Math.Log10(rmsY / rmsA))
                : 0.0;
            double dMean = meanY - meanA;
            double activePct = 100.0 * activeCount / n;

            // R668 (MS-08): the unit now comes from the CHAIN, not from
            // this operator. "[A]" is gone: the caller told the engine
            // what A was, the algebra carried it through, and what prints
            // is the real quantity — V, V/s, V*s, V^2, 1 — or the refusal
            // when the chain stopped being a quantity at all.
            string units = unit != null ? unit.Symbol() : MsoMathUnit.Incoherent.Symbol();
            string summary = "Span " + vppY.ToString("G6", CultureInfo.InvariantCulture) + " " + units
                + " \u00b7 RMS " + rmsY.ToString("G6", CultureInfo.InvariantCulture) + " " + units
                + " \u00b7 Mean " + meanY.ToString("G6", CultureInfo.InvariantCulture) + " " + units
                + " \u00b7 |Y|>1e-4: " + activePct.ToString("0.0", CultureInfo.InvariantCulture) + "%"
                + (estFreq > 0.0
                    ? (" \u00b7 estimated f=" + FormatFreq(estFreq))
                    : (" \u00b7 edges=" + edges.ToString(CultureInfo.InvariantCulture)))
                + " \u00b7 numeric r=" + (correlationAvailable ? corr.ToString("0.00", CultureInfo.InvariantCulture) : "n/a")
                + (unit != null && !unit.Coherent
                    ? ("; THE OPERANDS ARE NOT THE SAME KIND OF QUANTITY \u2014 "
                        + "this sum/difference has no unit, and the span, RMS and "
                        + "mean above are arithmetic on mismatched dimensions.")
                    : "; units tracked through the chain; calibration and "
                        + "probe scaling are still the operator's to assert.");

            return new MsoMathImpact
            {
                MinVolts = minY,
                MaxVolts = maxY,
                VppVolts = vppY,
                VrmsVolts = rmsY,
                MeanVolts = meanY,
                SourceAVppVolts = vppA,
                SourceAVrmsVolts = rmsA,
                SourceAMeanVolts = meanA,
                DeltaVppVolts = dVpp,
                DeltaVppPercent = dVppPct,
                DeltaVrmsDb = dRmsDb,
                DeltaMeanVolts = dMean,
                ActivePercent = activePct,
                EdgeCount = edges,
                EstimatedFreqHz = estFreq,
                CorrelationWithA = corr,
                SummaryText = summary
            };
        }

        private static string FormatFreq(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";
        }

        /// <summary>Find a clean non-overlapping vertical division offset on the unified [-5 .. +5] div MSO grid.</summary>
        public static double SuggestCleanYPosDiv(double[] occupiedYPosDivs)
        {
            double[] candidates = new double[] { -1.8, -2.55, -3.3, -4.05, 3.8, -4.6, 4.4, 0.2, -0.8, 1.8 };
            if (occupiedYPosDivs == null || occupiedYPosDivs.Length == 0) return candidates[0];
            for (int c = 0; c < candidates.Length; c++)
            {
                double cand = candidates[c];
                bool clear = true;
                for (int i = 0; i < occupiedYPosDivs.Length; i++)
                {
                    if (Math.Abs(occupiedYPosDivs[i] - cand) < 0.62)
                    {
                        clear = false;
                        break;
                    }
                }
                if (clear) return cand;
            }
            double lowest = occupiedYPosDivs[0];
            for (int i = 1; i < occupiedYPosDivs.Length; i++)
            {
                if (occupiedYPosDivs[i] < lowest) lowest = occupiedYPosDivs[i];
            }
            return Math.Max(-4.8, lowest - 0.72);
        }
    }
}
