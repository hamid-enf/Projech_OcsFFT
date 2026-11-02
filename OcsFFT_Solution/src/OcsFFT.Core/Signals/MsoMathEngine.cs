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
        Derivative = 9,
        IntegralAc = 10
    }

    /// <summary>Quantitative comparison between a computed Math trace and its primary operand A.</summary>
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
                case MsoMathOp.Derivative: return "dA/dt (norm)";
                case MsoMathOp.IntegralAc: return "\u222b(A\u2212DC)dt";
                default: return "A + B";
            }
        }

        public static bool UsesSecondOperand(MsoMathOp op)
        {
            return op != MsoMathOp.Derivative && op != MsoMathOp.IntegralAc;
        }

        /// <summary>Project a digital lane bit out of packed bus words onto an analog-compatible
        /// voltage array [0 .. logicHighVolts] aligned to targetLength.</summary>
        public static double[] DigitalLaneToVolts(uint[] digitalWords, int lane, int targetLength, double logicHighVolts)
        {
            if (targetLength <= 0) return new double[0];
            var res = new double[targetLength];
            if (digitalWords == null || digitalWords.Length == 0 || lane < 0 || lane >= 32)
            {
                return res;
            }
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
            if (source == null || source.Length == 0) return new double[targetLength];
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
            if (op < MsoMathOp.Add || op > MsoMathOp.IntegralAc)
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
            }

            for (int i = 0; i < n; i++)
                if (!IsFinite(y[i]))
                    return Unavailable("The math result is non-finite at sample " + i.ToString(CultureInfo.InvariantCulture) + ".");
            MsoMathImpact impact = BuildImpact(y, a, fs);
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

        private static MsoMathImpact BuildImpact(double[] y, double[] a, double fs)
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
            double corr = (varY > 1e-18 && varA > 1e-18)
                ? (cov / Math.Sqrt(varY * varA))
                : 0.0;

            double dVpp = vppY - vppA;
            double dVppPct = vppA > 1e-9 ? (100.0 * dVpp / vppA) : 0.0;
            double dRmsDb = (rmsA > 1e-9 && rmsY > 1e-9)
                ? (20.0 * Math.Log10(rmsY / rmsA))
                : 0.0;
            double dMean = meanY - meanA;
            double activePct = 100.0 * activeCount / n;

            string signVpp = dVpp >= 0.0 ? "+" : "";
            string signDb = dRmsDb >= 0.0 ? "+" : "";
            string signDc = dMean >= 0.0 ? "+" : "";
            string summary = "Vpp " + vppY.ToString("0.###", CultureInfo.InvariantCulture) + " V ("
                + signVpp + dVppPct.ToString("0.0", CultureInfo.InvariantCulture) + "% vs A)"
                + " \u00b7 Vrms " + rmsY.ToString("0.###", CultureInfo.InvariantCulture) + " V ("
                + signDb + dRmsDb.ToString("0.00", CultureInfo.InvariantCulture) + " dB)"
                + " \u00b7 \u0394DC " + signDc + dMean.ToString("0.###", CultureInfo.InvariantCulture) + " V"
                + " \u00b7 Active " + activePct.ToString("0.0", CultureInfo.InvariantCulture) + "%"
                + (estFreq > 0.0
                    ? (" \u00b7 f=" + FormatFreq(estFreq))
                    : (" \u00b7 edges=" + edges.ToString(CultureInfo.InvariantCulture)))
                + " \u00b7 r=" + corr.ToString("0.00", CultureInfo.InvariantCulture);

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
