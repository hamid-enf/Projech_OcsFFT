// =====================================================================
// ENF OcsFFT — Core / Signals / AnalogActiveLabEngine.cs
// ---------------------------------------------------------------------
// Active analog electronics, nonlinear I-V characterization,
// Swept-Sine Lock-In Network Analyzer (Nyquist / Nichols), and
// PWM-to-Analog (PWM-DAC) hardware planner & simulator.
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Signals
{
    public enum ActiveCircuitTopology
    {
        InvertingAmp = 0,
        NonInvertingAmp = 1,
        SallenKeyLowPass = 2,
        SallenKeyHighPass = 3,
        ActiveIntegrator = 4,
        ActiveDifferentiator = 5,
        SchmittTrigger = 6,
        CascadedTwoStageRc = 7
    }

    public sealed class ActiveCircuitConfig
    {
        public ActiveCircuitTopology Topology = ActiveCircuitTopology.SallenKeyLowPass;
        public double R1Ohms = 1000.0;
        public double R2Ohms = 10000.0;
        public double C1Farads = 100e-9;
        public double C2Farads = 100e-9;
        public double GbwpHz = 1e6;          // e.g. LM358 ~1 MHz, TL072 ~3 MHz, OPA1612 ~40 MHz
        public double SlewRateVPerUs = 0.5;  // V/us
        public double VSupplyPos = 3.3;
        public double VSupplyNeg = -3.3;
        public double HysteresisVolts = 0.25;
        public double SampleRateHz = 100000.0;
    }

    public sealed class ActiveCircuitResult
    {
        public double[] TimeSeconds = new double[0];
        public double[] InputVolts = new double[0];
        public double[] IdealOutputVolts = new double[0];
        public double[] RealOpAmpOutputVolts = new double[0];
        public double[] FreqHz = new double[0];
        public double[] IdealMagDb = new double[0];
        public double[] RealMagDb = new double[0];
        public double[] IdealPhaseDeg = new double[0];
        public double[] RealPhaseDeg = new double[0];
        public double DcGainVPerV;
        public double DcGainDb;
        public double IdealCutoffHz;
        public double RealCutoffHz;
        public double QualityFactor;
        public double ThdPercent;
        public bool SlewRateLimited;
        public bool RailClipped;
        public string Summary = string.Empty;
    }

    public enum NonlinearDeviceKind
    {
        SiliconDiode1N4148 = 0,
        SchottkyBat54 = 1,
        RedLed = 2,
        Zener3V3 = 3,
        Zener5V1 = 4
    }

    public sealed class NonlinearIvResult
    {
        public double[] SweepVinVolts = new double[0];
        public double[] DiodeVolts = new double[0];
        public double[] CurrentMa = new double[0];
        public double[] DynamicResistanceOhms = new double[0];
        public double ForwardVoltageAt1Ma = double.NaN;
        public double IdealityFactorN = double.NaN;
        public double SaturationCurrentAmps = double.NaN;
        public double FitRSquared = double.NaN;
        public double DynamicRdAtOpOhms = double.NaN;
        public double? ZenerKneeVolts;
        public string SourceLabel = "Synthetic Shockley + Zener Model";
        public string Summary = string.Empty;
    }

    public sealed class SweptSinePoint
    {
        public double FreqHz;
        public double MagLinear;
        public double MagDb;
        public double PhaseDeg;
        public double RealH;
        public double ImagH;
        public double CoherenceSnrDb;
    }

    public sealed class NetworkPolarResult
    {
        public double[] FreqHz = new double[0];
        public double[] MagDb = new double[0];
        public double[] PhaseDeg = new double[0];
        public double[] NyquistRe = new double[0];
        public double[] NyquistIm = new double[0];
        public double[] UnitCircleRe = new double[0];
        public double[] UnitCircleIm = new double[0];
    }

    public sealed class PwmDacResult
    {
        public double RequestedPwmFreqHz;
        public double ActualPwmFreqHz;
        public double DutyCycle;
        public int TimerPrescaler;
        public int TimerArr;
        public int TimerCompare;
        public double DcOutputVolts;
        public double RippleVppMv;
        public double SettlingTimeMs;
        public double[] TimeSeconds = new double[0];
        public double[] PwmSignalVolts = new double[0];
        public double[] FilteredOutputVolts = new double[0];
        public double[] IdealDcVolts = new double[0];
        public string Summary = string.Empty;
    }

    public enum TransistorKind
    {
        NpnBjt2N2222 = 0,
        NpnBjt2N3904 = 1,
        Nmos2N7000 = 2,
        NmosPowerLogic = 3
    }

    public sealed class TransistorCurveTraceResult
    {
        public TransistorKind Kind;
        public bool IsMosfet;
        public double VccVolts;
        public double RLoadOhms;
        public double[] VceOrVdsVolts = new double[0];
        public double[] StepValues = new double[0]; // uA for BJT, V for MOSFET
        public double[][] CurvesMa = new double[0][];
        public double[] LoadLineMa = new double[0];
        public double QPointV;
        public double QPointIMa;
        public double GainMetric;   // Beta_F or gm (mS)
        public double OutputMetric; // Early V_A (V) or Rds(on) (Ohm)
        public double[] TransferAxis = new double[0];
        public double[] TransferCurrentMa = new double[0];
        public string Summary = string.Empty;
    }

    public sealed class ImpedanceAnalyzerResult
    {
        public double[] FreqHz = new double[0];
        public double[] MagOhms = new double[0];
        public double[] PhaseDeg = new double[0];
        public double[] MeasuredFreqHz = new double[0];
        public double[] MeasuredMagOhms = new double[0];
        public double[] MeasuredPhaseDeg = new double[0];
        public double EsrOhms = double.NaN;
        public double SrfHz = double.NaN;
        public double EstimatedC = double.NaN;
        public double EstimatedL = double.NaN;
        public double QAtMid = double.NaN;
        public RlcFitResult RlcFit;
        public string Summary = string.Empty;
    }

    public static class AnalogActiveLabEngine
    {
        public static ActiveCircuitResult SimulateActiveCircuit(
            ActiveCircuitConfig cfg,
            double[] inputVolts,
            double toneFreqHzForThd = 1000.0)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            if (inputVolts == null || inputVolts.Length == 0)
                throw new ArgumentException("Input waveform must not be empty.", "inputVolts");

            int n = inputVolts.Length;
            double fs = Math.Max(1000.0, cfg.SampleRateHz);
            double dt = 1.0 / fs;
            double r1 = Math.Max(1.0, cfg.R1Ohms);
            double r2 = Math.Max(1.0, cfg.R2Ohms);
            double c1 = Math.Max(1e-13, cfg.C1Farads);
            double c2 = Math.Max(1e-13, cfg.C2Farads);
            double gbwp = Math.Max(1000.0, cfg.GbwpHz);
            double maxSlewVPerSec = Math.Max(1000.0, cfg.SlewRateVPerUs * 1e6);
            double vPos = cfg.VSupplyPos;
            double vNeg = Math.Min(cfg.VSupplyNeg, vPos - 0.5);

            var t = new double[n];
            var ideal = new double[n];
            var real = new double[n];

            // Sub-step factor for clean ODE integration even near GBWP
            const int subSteps = 8;
            double h = dt / subSteps;

            double dcGain = 1.0;
            double cutoffHz = 1.0 / (2.0 * Math.PI * Math.Sqrt(r1 * r2 * c1 * c2));
            double qFactor = 0.5;

            switch (cfg.Topology)
            {
                case ActiveCircuitTopology.InvertingAmp:
                    dcGain = -r2 / r1;
                    cutoffHz = gbwp / Math.Max(1.0, 1.0 + Math.Abs(dcGain));
                    break;
                case ActiveCircuitTopology.NonInvertingAmp:
                    dcGain = 1.0 + r2 / r1;
                    cutoffHz = gbwp / Math.Max(1.0, Math.Abs(dcGain));
                    break;
                case ActiveCircuitTopology.SallenKeyLowPass:
                    dcGain = 1.0;
                    cutoffHz = 1.0 / (2.0 * Math.PI * Math.Sqrt(r1 * r2 * c1 * c2));
                    qFactor = Math.Sqrt(r1 * r2 * c1 * c2) / (c2 * (r1 + r2));
                    break;
                case ActiveCircuitTopology.SallenKeyHighPass:
                    dcGain = 1.0;
                    cutoffHz = 1.0 / (2.0 * Math.PI * Math.Sqrt(r1 * r2 * c1 * c2));
                    qFactor = Math.Sqrt(r1 * r2 * c1 * c2) / (r1 * (c1 + c2));
                    break;
                case ActiveCircuitTopology.ActiveIntegrator:
                    dcGain = -r2 / r1;
                    cutoffHz = 1.0 / (2.0 * Math.PI * r2 * c1);
                    break;
                case ActiveCircuitTopology.ActiveDifferentiator:
                    dcGain = -r2 / r1;
                    cutoffHz = 1.0 / (2.0 * Math.PI * r1 * c1);
                    break;
                case ActiveCircuitTopology.SchmittTrigger:
                    dcGain = 1.0;
                    cutoffHz = gbwp;
                    break;
                case ActiveCircuitTopology.CascadedTwoStageRc:
                    dcGain = 1.0;
                    cutoffHz = 1.0 / (2.0 * Math.PI * Math.Sqrt(r1 * r2 * c1 * c2));
                    break;
            }

            // ODE states for Ideal & Real Op-Amp
            double x1 = 0.0, x2 = 0.0;
            double vRealBw = 0.0, vRealSlew = 0.0;
            double schmittState = vPos;
            double realSchmittState = vPos;
            bool slewLimited = false;
            bool railClipped = false;

            double omegaBw = 2.0 * Math.PI * Math.Max(50.0, gbwp / Math.Max(1.0, Math.Abs(dcGain) + (cfg.Topology == ActiveCircuitTopology.InvertingAmp ? 1.0 : 0.0)));

            for (int i = 0; i < n; i++)
            {
                t[i] = i * dt;
                double vin0 = i > 0 ? inputVolts[i - 1] : inputVolts[0];
                double vin1 = inputVolts[i];

                for (int s = 0; s < subSteps; s++)
                {
                    double frac = (s + 1.0) / subSteps;
                    double vin = vin0 + (vin1 - vin0) * frac;

                    double vTargetIdeal = 0.0;
                    switch (cfg.Topology)
                    {
                        case ActiveCircuitTopology.InvertingAmp:
                            vTargetIdeal = -(r2 / r1) * vin;
                            break;

                        case ActiveCircuitTopology.NonInvertingAmp:
                            vTargetIdeal = (1.0 + r2 / r1) * vin;
                            break;

                        case ActiveCircuitTopology.SallenKeyLowPass:
                        {
                            // C1 bootstrapped to Vout (x2): x1 = V(nodeA) - Vout, x2 = Vout
                            double va = x1 + x2;
                            double dX2 = x1 / (r2 * c2);
                            double dX1 = ((vin - va) / r1 - x1 / r2) / c1;
                            x1 += h * dX1;
                            x2 += h * dX2;
                            vTargetIdeal = x2;
                            break;
                        }

                        case ActiveCircuitTopology.SallenKeyHighPass:
                        {
                            double w0Sq = 1.0 / (r1 * r2 * c1 * c2);
                            double alpha = (c1 + c2) / (r2 * c1 * c2);
                            double vOut = vin - alpha * x1 - w0Sq * x2;
                            x2 += h * x1;
                            x1 += h * vOut;
                            vTargetIdeal = vOut;
                            break;
                        }

                        case ActiveCircuitTopology.ActiveIntegrator:
                        {
                            // Lossy inverting integrator: dVout/dt = -Vin/(R1*C1) - Vout/(R2*C1)
                            double dV = -vin / (r1 * c1) - x1 / (r2 * c1);
                            x1 += h * dV;
                            vTargetIdeal = x1;
                            break;
                        }

                        case ActiveCircuitTopology.ActiveDifferentiator:
                        {
                            // Practical differentiator: input series R1+C1, feedback R2
                            // State vc1: dVc1/dt = (vin - vc1) / (r1 * c1); Vout = -r2 * c1 * dVc1/dt
                            double iCap = (vin - x1) / r1;
                            x1 += h * (iCap / c1);
                            vTargetIdeal = -r2 * iCap;
                            break;
                        }

                        case ActiveCircuitTopology.SchmittTrigger:
                        {
                            double halfHyst = Math.Max(0.01, cfg.HysteresisVolts * 0.5);
                            if (schmittState > 0 && vin < -halfHyst) schmittState = vNeg;
                            else if (schmittState < 0 && vin > halfHyst) schmittState = vPos;
                            vTargetIdeal = schmittState;
                            break;
                        }

                        case ActiveCircuitTopology.CascadedTwoStageRc:
                        {
                            // Stage 1: R1, C1 loaded by Stage 2: R2, C2
                            double dV1 = ((vin - x1) / r1 - (x1 - x2) / r2) / c1;
                            double dV2 = ((x1 - x2) / r2) / c2;
                            x1 += h * dV1;
                            x2 += h * dV2;
                            vTargetIdeal = x2;
                            break;
                        }
                    }

                    ideal[i] = vTargetIdeal;

                    // Real Op-Amp stage: 1) same core target (for Schmitt use hysteresis), 2) GBWP 1-pole roll-off, 3) Slew Rate, 4) Rail Clipping
                    double targetForReal = vTargetIdeal;
                    if (cfg.Topology == ActiveCircuitTopology.SchmittTrigger)
                    {
                        double halfHyst = Math.Max(0.01, cfg.HysteresisVolts * 0.5);
                        if (realSchmittState > 0 && vin < -halfHyst) realSchmittState = vNeg;
                        else if (realSchmittState < 0 && vin > halfHyst) realSchmittState = vPos;
                        targetForReal = realSchmittState;
                    }
                    else if (cfg.Topology == ActiveCircuitTopology.CascadedTwoStageRc)
                    {
                        real[i] = vTargetIdeal;
                        continue;
                    }

                    // Apply closed-loop GBWP bandwidth pole
                    double alphaBw = 1.0 - Math.Exp(-omegaBw * h);
                    vRealBw += alphaBw * (targetForReal - vRealBw);

                    // Apply Slew Rate limit
                    double maxStep = maxSlewVPerSec * h;
                    double delta = vRealBw - vRealSlew;
                    if (Math.Abs(delta) > maxStep)
                    {
                        vRealSlew += Math.Sign(delta) * maxStep;
                        slewLimited = true;
                    }
                    else
                    {
                        vRealSlew = vRealBw;
                    }

                    // Apply Supply Rail saturation
                    if (vRealSlew > vPos)
                    {
                        vRealSlew = vPos;
                        railClipped = true;
                    }
                    else if (vRealSlew < vNeg)
                    {
                        vRealSlew = vNeg;
                        railClipped = true;
                    }

                    real[i] = vRealSlew;
                }
            }

            // Frequency response sweep (log grid)
            const int fPts = 220;
            double fMin = 10.0;
            double fMax = Math.Max(10000.0, fs * 0.48);
            var freqHz = new double[fPts];
            var idealMagDb = new double[fPts];
            var realMagDb = new double[fPts];
            var idealPhaseDeg = new double[fPts];
            var realPhaseDeg = new double[fPts];

            double realCutoff = cutoffHz;
            bool foundCutoff = false;
            double refPassDb = 20.0 * Math.Log10(Math.Max(1e-6, Math.Abs(dcGain)));

            for (int k = 0; k < fPts; k++)
            {
                double f = fMin * Math.Pow(fMax / fMin, (double)k / (fPts - 1));
                freqHz[k] = f;
                Complex s = new Complex(0.0, 2.0 * Math.PI * f);
                Complex hIdeal = ComputeIdealActiveTf(cfg.Topology, r1, r2, c1, c2, s);
                Complex opAmpRoll = Complex.One / (Complex.One + s / omegaBw);
                Complex hReal = (cfg.Topology == ActiveCircuitTopology.CascadedTwoStageRc) ? hIdeal : hIdeal * opAmpRoll;

                idealMagDb[k] = 20.0 * Math.Log10(Math.Max(1e-8, hIdeal.Magnitude));
                realMagDb[k] = 20.0 * Math.Log10(Math.Max(1e-8, hReal.Magnitude));
                idealPhaseDeg[k] = hIdeal.Phase * 180.0 / Math.PI;
                realPhaseDeg[k] = hReal.Phase * 180.0 / Math.PI;

                if (k == 0 && (cfg.Topology == ActiveCircuitTopology.SallenKeyHighPass || cfg.Topology == ActiveCircuitTopology.ActiveDifferentiator))
                    refPassDb = 0.0;

                if (!foundCutoff && k > 2 && cfg.Topology != ActiveCircuitTopology.SallenKeyHighPass && realMagDb[k] <= refPassDb - 3.0)
                {
                    realCutoff = f;
                    foundCutoff = true;
                }
            }

            double thdPct = ComputeThdPercent(real, fs, toneFreqHzForThd);
            double dcDb = 20.0 * Math.Log10(Math.Max(1e-6, Math.Abs(dcGain)));

            return new ActiveCircuitResult
            {
                TimeSeconds = t,
                InputVolts = (double[])inputVolts.Clone(),
                IdealOutputVolts = ideal,
                RealOpAmpOutputVolts = real,
                FreqHz = freqHz,
                IdealMagDb = idealMagDb,
                RealMagDb = realMagDb,
                IdealPhaseDeg = idealPhaseDeg,
                RealPhaseDeg = realPhaseDeg,
                DcGainVPerV = dcGain,
                DcGainDb = dcDb,
                IdealCutoffHz = cutoffHz,
                RealCutoffHz = realCutoff,
                QualityFactor = qFactor,
                ThdPercent = thdPct,
                SlewRateLimited = slewLimited,
                RailClipped = railClipped,
                Summary = string.Format(
                    "Topology={0} | Av={1:F2} V/V ({2:F1} dB) | Ideal fc={3:F1} Hz | Real fc={4:F1} Hz | Q={5:F2} | THD={6:F2}% | SlewLimit={7} | RailClip={8}",
                    cfg.Topology, dcGain, dcDb, cutoffHz, realCutoff, qFactor, thdPct,
                    slewLimited ? "YES" : "No", railClipped ? "YES" : "No")
            };
        }

        private static Complex ComputeIdealActiveTf(
            ActiveCircuitTopology topo, double r1, double r2, double c1, double c2, Complex s)
        {
            switch (topo)
            {
                case ActiveCircuitTopology.InvertingAmp:
                    return new Complex(-r2 / r1, 0.0);
                case ActiveCircuitTopology.NonInvertingAmp:
                    return new Complex(1.0 + r2 / r1, 0.0);
                case ActiveCircuitTopology.SallenKeyLowPass:
                    return Complex.One / (s * s * (r1 * r2 * c1 * c2) + s * (c2 * (r1 + r2)) + Complex.One);
                case ActiveCircuitTopology.SallenKeyHighPass:
                    return (s * s * (r1 * r2 * c1 * c2)) / (s * s * (r1 * r2 * c1 * c2) + s * (r1 * (c1 + c2)) + Complex.One);
                case ActiveCircuitTopology.ActiveIntegrator:
                    return -(r2 / r1) / (Complex.One + s * (r2 * c1));
                case ActiveCircuitTopology.ActiveDifferentiator:
                    return (-s * r2 * c1) / (Complex.One + s * r1 * c1);
                case ActiveCircuitTopology.CascadedTwoStageRc:
                {
                    Complex den = s * s * (r1 * r2 * c1 * c2) + s * (r1 * c1 + r2 * c2 + r1 * c2) + Complex.One;
                    return Complex.One / den;
                }
                default:
                    return Complex.One;
            }
        }

        private static double ComputeThdPercent(double[] signal, double fs, double f0)
        {
            if (signal == null || signal.Length < 64 || f0 <= 0.0 || f0 >= fs * 0.45)
                return 0.0;
            int n = signal.Length;
            int start = n / 4; // skip initial transient
            int len = n - start;
            if (len < 32) { start = 0; len = n; }

            double mean = 0.0;
            for (int i = start; i < n; i++) mean += signal[i];
            mean /= len;

            double pFund = SingleTonePower(signal, start, len, fs, f0, mean);
            if (pFund <= 1e-18) return 0.0;

            double pHarm = 0.0;
            for (int h = 2; h <= 7; h++)
            {
                double fh = h * f0;
                if (fh >= fs * 0.48) break;
                pHarm += SingleTonePower(signal, start, len, fs, fh, mean);
            }
            return 100.0 * Math.Sqrt(pHarm / pFund);
        }

        private static double SingleTonePower(double[] x, int start, int len, double fs, double freq, double mean)
        {
            double re = 0.0, im = 0.0;
            double w = 2.0 * Math.PI * freq / fs;
            for (int k = 0; k < len; k++)
            {
                double v = (x[start + k] - mean) * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * k / (len - 1)));
                re += v * Math.Cos(w * k);
                im -= v * Math.Sin(w * k);
            }
            return re * re + im * im;
        }

        public static NonlinearIvResult SimulateAndAnalyzeDiodeIv(
            NonlinearDeviceKind device,
            double rSeriesOhms,
            double vMinVolts,
            double vMaxVolts,
            int points = 240,
            double tempC = 25.0)
        {
            double rSer = Math.Max(1.0, rSeriesOhms);
            int n = Math.Max(40, points);

            double isAmps = 2.5e-9;
            double nFactor = 1.85;
            double rsBulk = 0.6;
            double vZener = double.PositiveInfinity;

            switch (device)
            {
                case NonlinearDeviceKind.SiliconDiode1N4148:
                    isAmps = 2.5e-9; nFactor = 1.85; rsBulk = 0.6; vZener = 75.0;
                    break;
                case NonlinearDeviceKind.SchottkyBat54:
                    isAmps = 1.0e-7; nFactor = 1.08; rsBulk = 2.2; vZener = 30.0;
                    break;
                case NonlinearDeviceKind.RedLed:
                    isAmps = 1.0e-18; nFactor = 2.1; rsBulk = 5.0; vZener = 5.0;
                    break;
                case NonlinearDeviceKind.Zener3V3:
                    isAmps = 2.0e-9; nFactor = 1.75; rsBulk = 3.5; vZener = 3.3;
                    break;
                case NonlinearDeviceKind.Zener5V1:
                    isAmps = 2.0e-9; nFactor = 1.75; rsBulk = 2.0; vZener = 5.1;
                    break;
            }

            double vt = 1.380649e-23 * (tempC + 273.15) / 1.602176634e-19;
            var vin = new double[n];
            var vdOut = new double[n];

            double rTotal = rSer + rsBulk;
            for (int k = 0; k < n; k++)
            {
                double vs = vMinVolts + (vMaxVolts - vMinVolts) * k / (n - 1);
                vin[k] = vs;

                // Solve f(vd) = vd + rTotal * I(vd) - vs = 0 with Newton-Raphson
                double vd = vs > 0.6 ? 0.65 : (vs < -vZener ? -vZener : vs * 0.5);
                for (int it = 0; it < 40; it++)
                {
                    double argFwd = Math.Min(45.0, vd / (nFactor * vt));
                    double iFwd = isAmps * (Math.Exp(argFwd) - 1.0);
                    double gFwd = (isAmps / (nFactor * vt)) * Math.Exp(argFwd);

                    double iRev = 0.0, gRev = 0.0;
                    if (!double.IsInfinity(vZener))
                    {
                        double argRev = Math.Min(45.0, (-vd - vZener) / (1.5 * vt));
                        iRev = -isAmps * 1e3 * Math.Exp(argRev);
                        gRev = (isAmps * 1e3 / (1.5 * vt)) * Math.Exp(argRev);
                    }

                    double id = iFwd + iRev;
                    double gd = gFwd + gRev;
                    double f = vd + rTotal * id - vs;
                    double df = 1.0 + rTotal * gd;
                    double step = f / df;
                    if (Math.Abs(step) > 0.25) step = 0.25 * Math.Sign(step);
                    vd -= step;
                    if (Math.Abs(step) < 1e-9) break;
                }

                double iCalc = (vs - vd) / rSer;
                vdOut[k] = vd;
            }

            return AnalyzeMeasuredDiodeIv(vin, vdOut, rSer, "Synthetic " + device);
        }

        public static NonlinearIvResult AnalyzeMeasuredDiodeIv(
            double[] vInput, double[] vDiode, double rSeriesOhms, string sourceLabel)
        {
            DiodeIVCurve iv = DiodeMetrics.ExtractIV(vInput, vDiode, rSeriesOhms, 1.0);
            ShockleyFitResult fit = DiodeMetrics.FitShockley(iv.V, iv.I);
            double vf = DiodeMetrics.ForwardVoltage(iv.V, iv.I, 1e-3);
            double rd = DiodeMetrics.DynamicResistance(iv.V, iv.I, double.IsNaN(vf) ? 0.7 : vf);
            double? vz = DiodeMetrics.ZenerVoltage(iv.V, iv.I, 0.02);

            var iMa = new double[iv.I.Length];
            var rdCurve = new double[iv.I.Length];
            for (int k = 0; k < iv.I.Length; k++)
            {
                iMa[k] = iv.I[k] * 1e3;
                if (k > 0)
                {
                    double dI = iv.I[k] - iv.I[k - 1];
                    double dV = iv.V[k] - iv.V[k - 1];
                    rdCurve[k] = Math.Abs(dI) > 1e-9 ? Math.Min(1e6, Math.Abs(dV / dI)) : 1e6;
                }
                else rdCurve[k] = 1e6;
            }

            return new NonlinearIvResult
            {
                SweepVinVolts = (double[])vInput.Clone(),
                DiodeVolts = iv.V,
                CurrentMa = iMa,
                DynamicResistanceOhms = rdCurve,
                ForwardVoltageAt1Ma = vf,
                IdealityFactorN = fit.IsValid ? fit.IdealityFactor : double.NaN,
                SaturationCurrentAmps = fit.IsValid ? fit.SaturationCurrentAmps : double.NaN,
                FitRSquared = fit.RSquared,
                DynamicRdAtOpOhms = rd,
                ZenerKneeVolts = vz,
                SourceLabel = sourceLabel ?? "Measured",
                Summary = string.Format(
                    "{0} | Vf@1mA={1} | n={2} | Is={3} | rd={4} | Vz={5} | R^2={6:F4}",
                    sourceLabel,
                    double.IsNaN(vf) ? "N/A" : vf.ToString("F3") + " V",
                    fit.IsValid ? fit.IdealityFactor.ToString("F2") : "N/A",
                    fit.IsValid ? fit.SaturationCurrentAmps.ToString("E2") + " A" : "N/A",
                    double.IsNaN(rd) ? "N/A" : rd.ToString("F1") + " Ohm",
                    vz.HasValue ? vz.Value.ToString("F2") + " V" : "None",
                    double.IsNaN(fit.RSquared) ? 0.0 : fit.RSquared)
            };
        }

        public static SweptSinePoint AnalyzeSweptSineLockIn(
            double[] vin, double[] vout, double sampleRateHz, double freqHz)
        {
            if (vin == null || vout == null || vin.Length == 0 || vout.Length == 0)
                throw new ArgumentException("CH1 and CH2 captures are required.");

            int n = Math.Min(vin.Length, vout.Length);
            // Skip first 20% for steady-state settling, then use integer cycles if possible
            int start = Math.Min(n / 5, Math.Max(0, n - 64));
            int avail = n - start;
            double samplesPerCycle = sampleRateHz / Math.Max(1.0, freqHz);
            int cycles = Math.Max(1, (int)Math.Floor(avail / samplesPerCycle));
            int len = Math.Min(avail, Math.Max(16, (int)Math.Round(cycles * samplesPerCycle)));

            double mean1 = 0.0, mean2 = 0.0;
            for (int i = 0; i < len; i++)
            {
                mean1 += vin[start + i];
                mean2 += vout[start + i];
            }
            mean1 /= len;
            mean2 /= len;

            double re1 = 0.0, im1 = 0.0, re2 = 0.0, im2 = 0.0;
            double pTot2 = 0.0;
            double w = 2.0 * Math.PI * freqHz / sampleRateHz;
            for (int i = 0; i < len; i++)
            {
                double x1 = vin[start + i] - mean1;
                double x2 = vout[start + i] - mean2;
                double c = Math.Cos(w * i);
                double s = Math.Sin(w * i);
                re1 += x1 * c;
                im1 -= x1 * s;
                re2 += x2 * c;
                im2 -= x2 * s;
                pTot2 += x2 * x2;
            }

            Complex c1 = new Complex(re1 * 2.0 / len, im1 * 2.0 / len);
            Complex c2 = new Complex(re2 * 2.0 / len, im2 * 2.0 / len);
            // No driven reference is not a -140 dB DUT. Propagate an
            // undefined result so plotting and fitting cannot treat it as a point.
            bool hasReference = c1.Magnitude > 1e-12;
            Complex h = hasReference ? c2 / c1 : new Complex(double.NaN, double.NaN);
            double mag = h.Magnitude;
            double magDb = hasReference && mag > 0 ? 20.0 * Math.Log10(mag) : double.NaN;
            double phaseDeg = hasReference ? h.Phase * 180.0 / Math.PI : double.NaN;

            double pTone2 = 0.5 * (c2.Magnitude * c2.Magnitude) * len;
            double pNoise2 = Math.Max(1e-15, pTot2 - pTone2);
            double snrDb = hasReference && pTone2 > 0.0
                ? 10.0 * Math.Log10(pTone2 / pNoise2) : double.NaN;

            return new SweptSinePoint
            {
                FreqHz = freqHz,
                MagLinear = mag,
                MagDb = magDb,
                PhaseDeg = phaseDeg,
                RealH = h.Real,
                ImagH = h.Imaginary,
                CoherenceSnrDb = snrDb
            };
        }

        public static NetworkPolarResult ComputeNyquistNichols(
            CircuitSpec spec, double fMinHz, double fMaxHz, int points = 240)
        {
            int n = Math.Max(32, points);
            fMinHz = Math.Max(1.0, fMinHz);
            fMaxHz = Math.Max(fMinHz * 2.0, fMaxHz);

            var freq = new double[n];
            var magDb = new double[n];
            var phaseDeg = new double[n];
            var re = new double[n];
            var im = new double[n];

            for (int i = 0; i < n; i++)
            {
                double f = fMinHz * Math.Pow(fMaxHz / fMinHz, (double)i / (n - 1));
                Complex s = new Complex(0.0, 2.0 * Math.PI * f);
                Complex h = CircuitLabEngine.TransferFunction(spec, s);
                freq[i] = f;
                magDb[i] = 20.0 * Math.Log10(Math.Max(1e-8, h.Magnitude));
                phaseDeg[i] = h.Phase * 180.0 / Math.PI;
                re[i] = h.Real;
                im[i] = h.Imaginary;
            }

            const int circleN = 181;
            var uRe = new double[circleN];
            var uIm = new double[circleN];
            for (int i = 0; i < circleN; i++)
            {
                double a = 2.0 * Math.PI * i / (circleN - 1);
                uRe[i] = Math.Cos(a);
                uIm[i] = Math.Sin(a);
            }

            return new NetworkPolarResult
            {
                FreqHz = freq,
                MagDb = magDb,
                PhaseDeg = phaseDeg,
                NyquistRe = re,
                NyquistIm = im,
                UnitCircleRe = uRe,
                UnitCircleIm = uIm
            };
        }

        public static PwmDacResult PlanAndSimulatePwmDac(
            double timerClockHz,
            double requestedPwmFreqHz,
            double dutyCycle,
            double vHighVolts,
            double rOhms,
            double cFarads,
            int cyclesToSim = 40)
        {
            double clk = Math.Max(1e6, timerClockHz);
            double fReq = Math.Max(100.0, Math.Min(clk * 0.25, requestedPwmFreqHz));
            double duty = Math.Max(0.01, Math.Min(0.99, dutyCycle));
            double vHigh = Math.Max(0.1, vHighVolts);
            double r = Math.Max(10.0, rOhms);
            double c = Math.Max(1e-12, cFarads);

            // Compute STM32 PSC and ARR cleanly
            double totalTicks = clk / fReq;
            int psc = Math.Max(0, (int)Math.Floor(totalTicks / 65535.0));
            int arr = Math.Max(15, Math.Min(65535, (int)Math.Round(totalTicks / (psc + 1)) - 1));
            double fActual = clk / ((psc + 1.0) * (arr + 1.0));
            int ccr = Math.Max(0, Math.Min(arr + 1, (int)Math.Round(duty * (arr + 1))));
            double actualDuty = (double)ccr / (arr + 1);

            double period = 1.0 / fActual;
            double tau = r * c;
            int nCycles = Math.Max(10, Math.Min(200, cyclesToSim));
            const int ptsPerCycle = 64;
            int n = nCycles * ptsPerCycle;
            double dt = period / ptsPerCycle;

            var t = new double[n];
            var pwm = new double[n];
            var vOut = new double[n];
            var vIdeal = new double[n];
            double dcExpected = vHigh * actualDuty;

            double vc = 0.0;
            double steadyMin = double.MaxValue, steadyMax = double.MinValue;
            int steadyStart = (int)(n * 0.75);

            for (int i = 0; i < n; i++)
            {
                t[i] = i * dt;
                int phaseIdx = i % ptsPerCycle;
                double vIn = (phaseIdx < actualDuty * ptsPerCycle) ? vHigh : 0.0;
                pwm[i] = vIn;
                vc += (vIn - vc) * (1.0 - Math.Exp(-dt / tau));
                vOut[i] = vc;
                vIdeal[i] = dcExpected;
                if (i >= steadyStart)
                {
                    if (vc < steadyMin) steadyMin = vc;
                    if (vc > steadyMax) steadyMax = vc;
                }
            }

            double rippleMv = (steadyMax - steadyMin) * 1000.0;
            double settlingMs = 4.6 * tau * 1000.0; // ~1% settling

            return new PwmDacResult
            {
                RequestedPwmFreqHz = fReq,
                ActualPwmFreqHz = fActual,
                DutyCycle = actualDuty,
                TimerPrescaler = psc,
                TimerArr = arr,
                TimerCompare = ccr,
                DcOutputVolts = dcExpected,
                RippleVppMv = rippleMv,
                SettlingTimeMs = settlingMs,
                TimeSeconds = t,
                PwmSignalVolts = pwm,
                FilteredOutputVolts = vOut,
                IdealDcVolts = vIdeal,
                Summary = string.Format(
                    "PWM={0:F1} Hz (PSC={1}, ARR={2}, CCR={3}) | Duty={4:F1}% -> Vdc={5:F3} V | Ripple={6:F2} mVpp | 1% Settle={7:F2} ms",
                    fActual, psc, arr, ccr, actualDuty * 100.0, dcExpected, rippleMv, settlingMs)
            };
        }

        public static TransistorCurveTraceResult SimulateTransistorCurves(
            TransistorKind kind,
            double vccVolts = 10.0,
            double rLoadOhms = 470.0,
            double stepMin = 0.0,
            double stepMax = 0.0,
            int points = 120)
        {
            double vcc = Math.Max(1.0, Math.Min(60.0, vccVolts));
            double rl = Math.Max(1.0, rLoadOhms);
            int n = Math.Max(40, points);
            bool isMos = kind == TransistorKind.Nmos2N7000 || kind == TransistorKind.NmosPowerLogic;

            // Default step ranges if <= 0
            double sMin = stepMin;
            double sMax = stepMax;
            if (isMos)
            {
                if (sMin <= 0.0) sMin = (kind == TransistorKind.Nmos2N7000) ? 2.2 : 1.8;
                if (sMax <= sMin) sMax = (kind == TransistorKind.Nmos2N7000) ? 4.2 : 3.4;
            }
            else
            {
                if (sMin <= 0.0) sMin = 10.0; // uA
                if (sMax <= sMin) sMax = 50.0; // uA
            }

            const int numCurves = 5;
            var steps = new double[numCurves];
            for (int c = 0; c < numCurves; c++)
                steps[c] = sMin + (sMax - sMin) * c / (numCurves - 1);

            var vAxis = new double[n];
            var loadLineMa = new double[n];
            var curves = new double[numCurves][];
            for (int c = 0; c < numCurves; c++) curves[c] = new double[n];

            // Model parameters
            double beta = (kind == TransistorKind.NpnBjt2N2222) ? 160.0 : 210.0;
            double vEarly = (kind == TransistorKind.NpnBjt2N2222) ? 85.0 : 100.0;
            double vKnee = 0.22;

            double vTh = (kind == TransistorKind.Nmos2N7000) ? 1.8 : 1.4;
            double kn = (kind == TransistorKind.Nmos2N7000) ? 0.018 : 0.065; // A/V^2
            double lambda = (kind == TransistorKind.Nmos2N7000) ? 0.025 : 0.015;

            for (int i = 0; i < n; i++)
            {
                double v = vcc * i / (n - 1);
                vAxis[i] = v;
                loadLineMa[i] = Math.Max(0.0, (vcc - v) / rl * 1e3);

                for (int c = 0; c < numCurves; c++)
                {
                    double iMa;
                    if (!isMos)
                    {
                        double ibAmps = steps[c] * 1e-6;
                        double icSat = beta * ibAmps * Math.Tanh(v / vKnee) * (1.0 + v / vEarly);
                        iMa = icSat * 1e3;
                    }
                    else
                    {
                        double vgs = steps[c];
                        double vov = vgs - vTh;
                        if (vov <= 0.0)
                        {
                            iMa = 1e-3 * Math.Exp(Math.Max(-20.0, vov / 0.08));
                        }
                        else if (v < vov)
                        {
                            iMa = kn * (vov * v - 0.5 * v * v) * (1.0 + lambda * v) * 1e3;
                        }
                        else
                        {
                            iMa = 0.5 * kn * vov * vov * (1.0 + lambda * v) * 1e3;
                        }
                    }
                    curves[c][i] = iMa;
                }
            }

            // Find Q-point on middle curve (index 2) intersecting load line
            int midIdx = 2;
            double qV = vcc * 0.5;
            double qIMa = curves[midIdx][n / 2];
            for (int i = 0; i < n - 1; i++)
            {
                double d0 = curves[midIdx][i] - loadLineMa[i];
                double d1 = curves[midIdx][i + 1] - loadLineMa[i + 1];
                if ((d0 <= 0.0 && d1 >= 0.0) || (d0 >= 0.0 && d1 <= 0.0))
                {
                    double frac = Math.Abs(d1 - d0) > 1e-12 ? (-d0 / (d1 - d0)) : 0.5;
                    qV = vAxis[i] + frac * (vAxis[i + 1] - vAxis[i]);
                    qIMa = loadLineMa[i] + frac * (loadLineMa[i + 1] - loadLineMa[i]);
                    break;
                }
            }

            // Transfer curve (Ic vs Ib or Id vs Vgs at V = Vcc/2)
            const int tN = 80;
            var tAxis = new double[tN];
            var tCurr = new double[tN];
            double vMid = vcc * 0.5;
            for (int i = 0; i < tN; i++)
            {
                double s = sMin * 0.5 + (sMax * 1.1 - sMin * 0.5) * i / (tN - 1);
                tAxis[i] = s;
                if (!isMos)
                {
                    tCurr[i] = beta * (s * 1e-6) * Math.Tanh(vMid / vKnee) * (1.0 + vMid / vEarly) * 1e3;
                }
                else
                {
                    double vov = s - vTh;
                    tCurr[i] = vov > 0.0 ? (0.5 * kn * vov * vov * (1.0 + lambda * vMid) * 1e3) : 0.0;
                }
            }

            double gainMetric = beta;
            double outMetric = vEarly;
            if (isMos)
            {
                double vovMid = Math.Max(0.05, steps[midIdx] - vTh);
                gainMetric = kn * vovMid * 1e3; // gm in mS
                outMetric = 1.0 / Math.Max(1e-4, kn * vovMid); // Rds(on) in Ohms
            }

            string summary = isMos
                ? string.Format("{0} | Vth={1:F2} V, Kn={2:F3} A/V^2 | Q-Point=({3:F2} V, {4:F2} mA) | gm={5:F1} mS | Rds(on)~{6:F2} Ohm",
                    kind, vTh, kn, qV, qIMa, gainMetric, outMetric)
                : string.Format("{0} | Beta_F={1:F0}, V_A={2:F0} V | Q-Point @ Ib={3:F0} uA: ({4:F2} V, {5:F2} mA) | RL={6:F0} Ohm",
                    kind, beta, vEarly, steps[midIdx], qV, qIMa, rl);

            return new TransistorCurveTraceResult
            {
                Kind = kind,
                IsMosfet = isMos,
                VccVolts = vcc,
                RLoadOhms = rl,
                VceOrVdsVolts = vAxis,
                StepValues = steps,
                CurvesMa = curves,
                LoadLineMa = loadLineMa,
                QPointV = qV,
                QPointIMa = qIMa,
                GainMetric = gainMetric,
                OutputMetric = outMetric,
                TransferAxis = tAxis,
                TransferCurrentMa = tCurr,
                Summary = summary
            };
        }

        public static ImpedanceAnalyzerResult ComputeComplexImpedance(
            CircuitSpec spec,
            double fMinHz,
            double fMaxHz,
            int points = 240,
            double[] measuredVin = null,
            double[] measuredVout = null,
            double measuredFsHz = 0.0)
        {
            if (spec == null) throw new ArgumentNullException("spec");
            int n = Math.Max(32, points);
            fMinHz = Math.Max(1.0, fMinHz);
            fMaxHz = Math.Max(fMinHz * 2.0, fMaxHz);

            var freq = new double[n];
            var omega = new double[n];
            var zArr = new Complex[n];
            var magOhms = new double[n];
            var phaseDeg = new double[n];

            double r = Math.Max(1e-3, spec.ROhms);
            double l = Math.Max(1e-12, spec.LHenries);
            double c = Math.Max(1e-15, spec.CFarads);

            for (int i = 0; i < n; i++)
            {
                double f = fMinHz * Math.Pow(fMaxHz / fMinHz, (double)i / (n - 1));
                double w = 2.0 * Math.PI * f;
                freq[i] = f;
                omega[i] = w;

                Complex z;
                switch (spec.Topology)
                {
                    case CircuitTopology.RcSeries:
                        z = new Complex(r, -1.0 / (w * c));
                        break;
                    case CircuitTopology.RlSeries:
                        z = new Complex(r, w * l);
                        break;
                    case CircuitTopology.RlcParallel:
                    {
                        Complex y = new Complex(0.0, w * c - 1.0 / (w * l));
                        z = y.Magnitude > 1e-12 ? (new Complex(r, 0.0) + Complex.One / y) : new Complex(1e9, 0.0);
                        break;
                    }
                    default: // RlcSeries
                        z = new Complex(r, w * l - 1.0 / (w * c));
                        break;
                }
                zArr[i] = z;
                magOhms[i] = z.Magnitude;
                phaseDeg[i] = z.Phase * 180.0 / Math.PI;
            }

            double esr = ImpedanceMetrics.FindEsr(zArr, omega);
            double srf = ImpedanceMetrics.FindSrfHz(zArr, omega);
            double cEst = ImpedanceMetrics.FindCapacitance(zArr, omega);
            double lEst = ImpedanceMetrics.FindInductance(zArr, omega);
            double qMid = ImpedanceMetrics.FindQAtIndex(zArr[n / 2]);
            RlcFitResult fit = null;
            try
            {
                if (spec.Topology == CircuitTopology.RlcSeries)
                    fit = ImpedanceMetrics.FitRlcSeries(zArr, omega);
            }
            catch { }

            double[] mFreq = new double[0];
            double[] mMag = new double[0];
            double[] mPh = new double[0];
            if (measuredVin != null && measuredVout != null && measuredFsHz > 0.0
                && Math.Min(measuredVin.Length, measuredVout.Length) >= 128)
            {
                try
                {
                    MeasuredBodeResult mb = CircuitLabEngine.ComputeMeasuredBode(measuredVin, measuredVout, measuredFsHz, 1024);
                    if (mb.FrequenciesHz.Length > 0)
                    {
                        int mn = mb.FrequenciesHz.Length;
                        var v1 = new Complex[mn];
                        var v2 = new Complex[mn];
                        for (int i = 0; i < mn; i++)
                        {
                            double hMag = Math.Pow(10.0, mb.MagnitudeDb[i] / 20.0);
                            double hRad = mb.PhaseDeg[i] * Math.PI / 180.0;
                            v1[i] = Complex.One;
                            v2[i] = new Complex(hMag * Math.Cos(hRad), hMag * Math.Sin(hRad));
                        }
                        Complex[] zMeas = ImpedanceMetrics.ComputeZHighSideRef(v1, v2, r);
                        mFreq = mb.FrequenciesHz;
                        mMag = new double[mn];
                        mPh = new double[mn];
                        for (int i = 0; i < mn; i++)
                        {
                            mMag[i] = double.IsNaN(zMeas[i].Magnitude) ? 0.0 : Math.Min(1e6, zMeas[i].Magnitude);
                            mPh[i] = double.IsNaN(zMeas[i].Phase) ? 0.0 : zMeas[i].Phase * 180.0 / Math.PI;
                        }
                    }
                }
                catch { }
            }

            string summary = string.Format(CultureInfo.InvariantCulture,
                "Impedance {0} | ESR={1:F3} Ohm | SRF={2} | C_est={3} | L_est={4} | Q@mid={5}",
                spec.Topology,
                esr,
                double.IsNaN(srf) ? "N/A" : srf.ToString("F1", CultureInfo.InvariantCulture) + " Hz",
                double.IsNaN(cEst) ? "N/A" : (cEst * 1e9).ToString("F2", CultureInfo.InvariantCulture) + " nF",
                double.IsNaN(lEst) ? "N/A" : (lEst * 1e3).ToString("F2", CultureInfo.InvariantCulture) + " mH",
                double.IsNaN(qMid) ? "N/A" : qMid.ToString("F2", CultureInfo.InvariantCulture));

            return new ImpedanceAnalyzerResult
            {
                FreqHz = freq,
                MagOhms = magOhms,
                PhaseDeg = phaseDeg,
                MeasuredFreqHz = mFreq,
                MeasuredMagOhms = mMag,
                MeasuredPhaseDeg = mPh,
                EsrOhms = esr,
                SrfHz = srf,
                EstimatedC = cEst,
                EstimatedL = lEst,
                QAtMid = qMid,
                RlcFit = fit,
                Summary = summary
            };
        }
    }
}
