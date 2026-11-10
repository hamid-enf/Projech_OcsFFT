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
            /// <summary>Worst timing error of the nearest-sample mapping, in
            /// target samples (0 when native).</summary>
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
            double ratio = (double)sourceLength / targetLength;
            // The mapped source index is floor(i * ratio): the sample used
            // can sit up to one source sample behind the requested instant.
            p.WorstShiftSamples = ratio;
            p.Note = what + " was nearest-sample resampled "
                + sourceLength.ToString("N0", CultureInfo.InvariantCulture) + " \u2192 "
                + targetLength.ToString("N0", CultureInfo.InvariantCulture)
                + " (no interpolation, no anti-alias filter; up to "
                + ratio.ToString("0.###", CultureInfo.InvariantCulture)
                + " source sample of timing error per point), and the skew between the"
                + " acquisition domains is unknown unless a shared trigger and clock were proved.";
            return p;
        }

        /// <summary>Project a digital lane bit out of packed bus words onto an analog-compatible
        /// voltage array [0 .. logicHighVolts] aligned to targetLength.</summary>
        public static double[] DigitalLaneToVolts(uint[] digitalWords, int lane, int targetLength, double logicHighVolts)
        {
            if (targetLength <= 0) return new double[0];
            // R666 (MS-02): a missing lane is NOT a lane held low. Returning
            // an array of zeros handed the math engine a fabricated logic
            // level that it cannot tell from a measured one; the caller's
            // own "input unavailable" path is the honest answer.
            if (digitalWords == null || digitalWords.Length == 0 || lane < 0 || lane >= 32)
            {
                return null;
            }
            var res = new double[targetLength];
            double vHigh = (double.IsNaN(logicHighVolts) || double.IsInfinity(logicHighVolts) || logicHighVolts <= 0.0)
                ? DefaultLogicHighVolts : logicHighVolts;
            uint mask = 1u << lane;
            int srcLen = digitalWords.Length;
            if (srcLen == targetLength)
            {
                for (int i = 0; i < targetLength; i++)
                {
                    res[i] = (digitalWords[i] & mask) != 0u ? vHigh : 0.0;
                }
            }
            else
            {
                double scale = (double)srcLen / targetLength;
                for (int i = 0; i < targetLength; i++)
                {
                    int idx = (int)(i * scale);
                    if (idx < 0) idx = 0;
                    if (idx >= srcLen) idx = srcLen - 1;
                    res[i] = (digitalWords[idx] & mask) != 0u ? vHigh : 0.0;
                }
            }
            return res;
        }

        /// <summary>Resample/pad an analog array onto targetLength using nearest-sample mapping.</summary>
        public static double[] AlignAnalogLength(double[] source, int targetLength)
        {
            if (targetLength <= 0) return new double[0];
            // R666 (MS-02): a missing source is NOT a measured zero volts.
            if (source == null || source.Length == 0) return null;
            if (source.Length == targetLength)
            {
                var copy = new double[targetLength];
                Array.Copy(source, copy, targetLength);
                return copy;
            }
            var res = new double[targetLength];
            int srcLen = source.Length;
            double scale = (double)srcLen / targetLength;
            for (int i = 0; i < targetLength; i++)
            {
                int idx = (int)(i * scale);
                if (idx < 0) idx = 0;
                if (idx >= srcLen) idx = srcLen - 1;
                // Preserve a gap/invalid value for the consumer to reject or
                // represent. It is not a measured zero after resampling.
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
            // These operations and their impact statistics use one sample
            // grid. Missing/non-finite operands and mismatched lengths do not
            // establish a physical zero, an endpoint extension, or alignment.
            if (op < MsoMathOp.Add || op > MsoMathOp.IntegralSeconds)
                return Unavailable("Unknown MSO math operation.");
            if (a == null || a.Length == 0)
                return Unavailable("Source A has no samples.");
            int n = a.Length;
            if (UsesSecondOperand(op) && (b == null || b.Length != n))
                return Unavailable("Source B is missing or has a different sample count; alignment is unknown.");
            if (!IsFinite(sampleRateHz) || !(sampleRateHz > 0.0))
                return Unavailable("The sample rate is not positive and finite.");
            for (int i = 0; i < n; i++)
            {
                if (!IsFinite(a[i]))
                    return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                if (UsesSecondOperand(op) && !IsFinite(b[i]))
                    return Unavailable("Source B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
            }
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
                        double va = SafeVal(a, i);
                        double vb = SafeVal(b, i);
                        y[i] = va + vb;
                    }
                    break;

                case MsoMathOp.Subtract:
                    for (int i = 0; i < n; i++)
                    {
                        double va = SafeVal(a, i);
                        double vb = SafeVal(b, i);
                        y[i] = va - vb;
                    }
                    break;

                case MsoMathOp.Multiply:
                    for (int i = 0; i < n; i++)
                    {
                        double va = SafeVal(a, i);
                        double vb = SafeVal(b, i);
                        y[i] = va * vb;
                    }
                    break;

                case MsoMathOp.Divide:
                    for (int i = 0; i < n; i++)
                    {
                        double va = SafeVal(a, i);
                        double vb = SafeVal(b, i);
                        if (vb == 0.0)
                            return Unavailable("Division by zero at sample " + i.ToString(CultureInfo.InvariantCulture) + "; no clipped value was substituted.");
                        y[i] = va / vb;
                    }
                    break;

                case MsoMathOp.GateHigh:
                    for (int i = 0; i < n; i++)
                    {
                        double va = SafeVal(a, i);
                        double vb = SafeVal(b, i);
                        y[i] = vb >= vTh ? va : 0.0;
                    }
                    break;

                case MsoMathOp.SampleHoldRise:
                {
                    double held = SafeVal(a, 0);
                    bool prevHigh = SafeVal(b, 0) >= vTh;
                    y[0] = held;
                    for (int i = 1; i < n; i++)
                    {
                        bool nowHigh = SafeVal(b, i) >= vTh;
                        if (nowHigh && !prevHigh)
                        {
                            held = SafeVal(a, i);
                        }
                        prevHigh = nowHigh;
                        y[i] = held;
                    }
                    break;
                }

                case MsoMathOp.DigitalAnd:
                    for (int i = 0; i < n; i++)
                    {
                        bool ha = SafeVal(a, i) >= vTh;
                        bool hb = SafeVal(b, i) >= vTh;
                        y[i] = (ha && hb) ? vHigh : 0.0;
                    }
                    break;

                case MsoMathOp.DigitalOr:
                    for (int i = 0; i < n; i++)
                    {
                        bool ha = SafeVal(a, i) >= vTh;
                        bool hb = SafeVal(b, i) >= vTh;
                        y[i] = (ha || hb) ? vHigh : 0.0;
                    }
                    break;

                case MsoMathOp.DigitalXor:
                    for (int i = 0; i < n; i++)
                    {
                        bool ha = SafeVal(a, i) >= vTh;
                        bool hb = SafeVal(b, i) >= vTh;
                        y[i] = (ha ^ hb) ? vHigh : 0.0;
                    }
                    break;

                case MsoMathOp.Derivative:
                {
                    if (n == 1)
                    {
                        y[0] = 0.0;
                    }
                    else
                    {
                        // Normalized derivative scaled to peak slew so it plots in sensible Volts
                        double maxAbsDiff = 0.0;
                        for (int i = 1; i < n; i++)
                        {
                            double d = SafeVal(a, i) - SafeVal(a, i - 1);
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
                    for (int i = 0; i < n; i++) meanA += SafeVal(a, i);
                    meanA /= n;
                    double acc = 0.0;
                    double maxAbsAcc = 0.0;
                    double dt = 1.0 / fs;
                    for (int i = 0; i < n; i++)
                    {
                        acc += (SafeVal(a, i) - meanA) * dt;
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
                    // Backward difference at each right endpoint. The first
                    // sample uses the first observed interval; no interval is
                    // available for a singleton. Units are [A]/second.
                    if (n < 2) return Unavailable("A derivative needs at least two samples.");
                    for (int i = 1; i < n; i++)
                    {
                        double diff = a[i] - a[i - 1];
                        y[i] = IsFinite(diff) ? diff * fs : a[i] * fs - a[i - 1] * fs;
                    }
                    y[0] = y[1];
                    break;
                }

                case MsoMathOp.IntegralSeconds:
                {
                    // Full (not DC-removed) trapezoidal integral, with zero
                    // at the first sample. Units are [A]*second; no unknown
                    // pre-capture history or synchronization is invented.
                    double acc = 0.0;
                    y[0] = 0.0;
                    for (int i = 1; i < n; i++)
                    {
                        double diff = a[i] - a[i - 1];
                        double avg = IsFinite(diff) ? a[i - 1] + diff * 0.5
                            : a[i - 1] * 0.5 + a[i] * 0.5;
                        acc += avg / fs;
                        y[i] = acc;
                    }
                    break;
                }
            }

            for (int i = 0; i < n; i++)
                if (!IsFinite(y[i]))
                    return Unavailable("The math result is non-finite at sample " + i.ToString(CultureInfo.InvariantCulture) + ".");
            MsoMathImpact impact = BuildImpact(y, a, fs, op);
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
                Impact = impact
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

        private static MsoMathImpact BuildImpact(double[] y, double[] a, double fs, MsoMathOp op)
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

            // The operands may themselves be math channels. Their units and
            // synchronization are not tracked here, so comparing volts/dB
            // against A would assert dimensional facts we do not know.
            string units;
            switch (op)
            {
                case MsoMathOp.Multiply: units = "[A]*[B]"; break;
                case MsoMathOp.Divide: units = "[A]/[B]"; break;
                case MsoMathOp.DerivativePerSecond: units = "[A]/s"; break;
                case MsoMathOp.IntegralSeconds: units = "[A]*s"; break;
                case MsoMathOp.Derivative:
                case MsoMathOp.IntegralAc: units = "display-scaled [A]"; break;
                default: units = "unverified units"; break;
            }
            string summary = "Span " + vppY.ToString("G6", CultureInfo.InvariantCulture) + " " + units
                + " \u00b7 RMS " + rmsY.ToString("G6", CultureInfo.InvariantCulture) + " " + units
                + " \u00b7 Mean " + meanY.ToString("G6", CultureInfo.InvariantCulture) + " " + units
                + " \u00b7 |Y|>1e-4: " + activePct.ToString("0.0", CultureInfo.InvariantCulture) + "%"
                + (estFreq > 0.0
                    ? (" \u00b7 estimated f=" + FormatFreq(estFreq))
                    : (" \u00b7 edges=" + edges.ToString(CultureInfo.InvariantCulture)))
                + " \u00b7 numeric r=" + (correlationAvailable ? corr.ToString("0.00", CultureInfo.InvariantCulture) : "n/a")
                + "; input units/provenance unverified.";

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
