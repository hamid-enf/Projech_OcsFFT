// =====================================================================
// ENF OcsFFT — Core / Signals / ControlSystemLabEngine.cs
// ---------------------------------------------------------------------
// Continuous & Discrete (ZOH) Control Systems Laboratory:
//   - Transfer Function G(s) = N(s)/D(s) & Controller C(s)/C(z)
//   - Open-Loop & Closed-Loop Bode + Gain Margin / Phase Margin / Ms
//   - Nyquist Trajectory + Unit Circle + (-1, 0) Critical Distance
//   - Root Locus via Durand-Kerner Complex Polynomial Solver
//   - Continuous vs Digital (ZOH, Ts) Step Response + StepMetrics
//   - Ziegler-Nichols Open-Loop Reaction Curve Auto-Tuning
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Robotics;

namespace Enf.OcsFFT.Core.Signals
{
    public enum ControlPlantPreset
    {
        FirstOrderRc = 0,
        SecondOrderRlc = 1,
        DcServoPosition = 2,
        DcMotorSpeed = 3,
        ThermalLagProcess = 4,
        UnstableMagneticLev = 5,
        CustomPolynomial = 6
    }

    public enum ControlLoopKind
    {
        Proportional = 0,
        Pi = 1,
        Pd = 2,
        Pid = 3,
        LeadLag = 4
    }

    public sealed class ControlLabConfig
    {
        public ControlPlantPreset PlantPreset = ControlPlantPreset.SecondOrderRlc;
        public ControlLoopKind ControllerKind = ControlLoopKind.Pid;

        // Custom polynomial coefficients in descending powers of s:
        // e.g. [1] and [1, 2, 10] => 1 / (s^2 + 2s + 10)
        public double[] CustomNumDesc = new double[] { 1.0 };
        public double[] CustomDenDesc = new double[] { 1.0, 2.0, 10.0 };

        // Parametric physical knobs for standard presets
        public double PlantGainK = 1.0;
        public double NaturalFreqRadS = 12.0;
        public double DampingRatio = 0.25;
        public double TimeConstantSec = 0.1;

        // Controller gains
        public double Kp = 2.5;
        public double Ki = 8.0;
        public double Kd = 0.15;
        public double DerivativeFilterN = 15.0;

        // Lead-Lag compensator parameters: C(s) = Kp * (1 + tauLead*s) / (1 + tauLag*s)
        public double LeadTauSec = 0.12;
        public double LagTauSec = 0.02;

        // Digital ZOH sampling period & simulation horizon
        public double DigitalSamplePeriodSec = 0.01; // 100 Hz digital loop
        public double SimDurationSec = 2.5;
        public double ActuatorLimit = 10.0;
        public double RootLocusMaxK = 40.0;
    }

    public sealed class ControlLabResult
    {
        public double[] PlantNumDesc = new double[0];
        public double[] PlantDenDesc = new double[0];
        public double[] FreqRadPerSec = new double[0];
        public double[] FreqHz = new double[0];
        public double[] OpenLoopMagDb = new double[0];
        public double[] OpenLoopPhaseDeg = new double[0];
        public double[] ClosedLoopMagDb = new double[0];
        public double[] ClosedLoopPhaseDeg = new double[0];
        public double[] NyquistRe = new double[0];
        public double[] NyquistIm = new double[0];
        public double[] UnitCircleRe = new double[0];
        public double[] UnitCircleIm = new double[0];

        public double[] RootLocusRe = new double[0]; // NaN-separated branches for NativeFftChart / NativeChartSurface
        public double[] RootLocusIm = new double[0];
        public double[] OpenLoopPolesRe = new double[0];
        public double[] OpenLoopPolesIm = new double[0];
        public double[] OpenLoopZerosRe = new double[0];
        public double[] OpenLoopZerosIm = new double[0];
        public double[] ClosedLoopPolesRe = new double[0];
        public double[] ClosedLoopPolesIm = new double[0];

        public double[] TimeSeconds = new double[0];
        public double[] ReferenceStep = new double[0];
        public double[] OpenLoopStepY = new double[0];
        public double[] ContinuousClosedY = new double[0];
        public double[] DigitalZohClosedY = new double[0];
        public double[] ControlEffortU = new double[0];

        public double GainMarginDb = double.PositiveInfinity;
        public double PhaseMarginDeg = double.NaN;
        public double GainCrossoverRadS = double.NaN;
        public double PhaseCrossoverRadS = double.NaN;
        public double PeakSensitivityMs = 1.0;
        public bool ClosedLoopStable = true;
        public bool DigitalClosedLoopStable = true;

        public StepResponse ContinuousMetrics = new StepResponse();
        public StepResponse DigitalMetrics = new StepResponse();
        public PidGains SuggestedZnGains = new PidGains();
        public string Summary = string.Empty;
    }

    public static class ControlSystemLabEngine
    {
        public static void ResolvePlantPolynomials(
            ControlLabConfig cfg, out double[] numDesc, out double[] denDesc)
        {
            double k = Math.Max(1e-6, cfg.PlantGainK);
            double wn = Math.Max(0.1, cfg.NaturalFreqRadS);
            double zeta = Math.Max(0.01, cfg.DampingRatio);
            double tau = Math.Max(1e-4, cfg.TimeConstantSec);

            switch (cfg.PlantPreset)
            {
                case ControlPlantPreset.FirstOrderRc:
                    numDesc = new[] { k };
                    denDesc = new[] { tau, 1.0 };
                    break;
                case ControlPlantPreset.SecondOrderRlc:
                    numDesc = new[] { k * wn * wn };
                    denDesc = new[] { 1.0, 2.0 * zeta * wn, wn * wn };
                    break;
                case ControlPlantPreset.DcServoPosition:
                    // G(s) = K / (s*(tau*s + 1))
                    numDesc = new[] { k };
                    denDesc = new[] { tau, 1.0, 0.0 };
                    break;
                case ControlPlantPreset.DcMotorSpeed:
                    // Two real poles: K / ((tau*s + 1)*(0.2*tau*s + 1))
                    numDesc = new[] { k };
                    denDesc = new[] { 0.2 * tau * tau, 1.2 * tau, 1.0 };
                    break;
                case ControlPlantPreset.ThermalLagProcess:
                    // 3rd order process: K / (tau*s + 1)^3
                    numDesc = new[] { k };
                    denDesc = new[] { tau * tau * tau, 3.0 * tau * tau, 3.0 * tau, 1.0 };
                    break;
                case ControlPlantPreset.UnstableMagneticLev:
                    // G(s) = K * wn^2 / (s^2 - wn^2)
                    numDesc = new[] { k * wn * wn };
                    denDesc = new[] { 1.0, 0.0, -wn * wn };
                    break;
                default:
                    numDesc = NormalizePoly(cfg.CustomNumDesc, new[] { 1.0 });
                    denDesc = NormalizePoly(cfg.CustomDenDesc, new[] { 1.0, 1.0 });
                    break;
            }
        }

        public static ControlLabResult AnalyzeAndSimulate(ControlLabConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");

            double[] pNum, pDen;
            ResolvePlantPolynomials(cfg, out pNum, out pDen);

            double[] cNum, cDen;
            BuildControllerPolynomial(cfg, out cNum, out cDen);

            // Open-loop L(s) = C(s) * G(s)
            double[] olNum = MultiplyPoly(cNum, pNum);
            double[] olDen = MultiplyPoly(cDen, pDen);

            // Frequency sweep
            const int fPts = 280;
            double wMin = 0.05;
            double wMax = 1000.0;
            var wArr = new double[fPts];
            var fHz = new double[fPts];
            var olMagDb = new double[fPts];
            var olPhase = new double[fPts];
            var clMagDb = new double[fPts];
            var clPhase = new double[fPts];
            var nyqRe = new double[fPts];
            var nyqIm = new double[fPts];

            double prevPhase = 0.0;
            double unwrapped = 0.0;
            double minDistToCrit = double.MaxValue;

            double gmDb = double.PositiveInfinity;
            double pmDeg = double.NaN;
            double wGc = double.NaN;
            double wPc = double.NaN;

            for (int i = 0; i < fPts; i++)
            {
                double w = wMin * Math.Pow(wMax / wMin, (double)i / (fPts - 1));
                wArr[i] = w;
                fHz[i] = w / (2.0 * Math.PI);
                Complex s = new Complex(0.0, w);
                Complex l = EvalPoly(olNum, s) / EvalPoly(olDen, s);
                Complex tCl = l / (Complex.One + l);

                double mag = l.Magnitude;
                olMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-9, mag));
                double ph = l.Phase * 180.0 / Math.PI;
                if (i == 0)
                {
                    if (ph > 45.0) ph -= 360.0;
                    unwrapped = ph;
                }
                else
                {
                    double diff = ph - prevPhase;
                    while (diff > 180.0) diff -= 360.0;
                    while (diff < -180.0) diff += 360.0;
                    unwrapped += diff;
                }
                prevPhase = ph;
                olPhase[i] = unwrapped;

                clMagDb[i] = 20.0 * Math.Log10(Math.Max(1e-9, tCl.Magnitude));
                clPhase[i] = tCl.Phase * 180.0 / Math.PI;

                // Clip extreme Nyquist values near origin poles so chart stays readable
                double nyqMag = l.Magnitude;
                if (nyqMag > 15.0)
                {
                    Complex clamped = l * (15.0 / nyqMag);
                    nyqRe[i] = clamped.Real;
                    nyqIm[i] = clamped.Imaginary;
                }
                else
                {
                    nyqRe[i] = l.Real;
                    nyqIm[i] = l.Imaginary;
                }

                double dist = (l + Complex.One).Magnitude;
                if (dist < minDistToCrit) minDistToCrit = dist;

                if (i > 0)
                {
                    // Gain crossover: 0 dB crossing
                    if (double.IsNaN(wGc) && ((olMagDb[i - 1] >= 0.0 && olMagDb[i] <= 0.0) || (olMagDb[i - 1] <= 0.0 && olMagDb[i] >= 0.0)))
                    {
                        double frac = Math.Abs(olMagDb[i - 1] - olMagDb[i]) > 1e-9
                            ? (0.0 - olMagDb[i - 1]) / (olMagDb[i] - olMagDb[i - 1]) : 0.5;
                        wGc = wArr[i - 1] + frac * (wArr[i] - wArr[i - 1]);
                        double phCross = olPhase[i - 1] + frac * (olPhase[i] - olPhase[i - 1]);
                        pmDeg = 180.0 + phCross;
                    }
                    // Phase crossover: -180 deg crossing
                    if (double.IsNaN(wPc) && ((olPhase[i - 1] >= -180.0 && olPhase[i] <= -180.0) || (olPhase[i - 1] <= -180.0 && olPhase[i] >= -180.0)))
                    {
                        double frac = Math.Abs(olPhase[i - 1] - olPhase[i]) > 1e-9
                            ? (-180.0 - olPhase[i - 1]) / (olPhase[i] - olPhase[i - 1]) : 0.5;
                        wPc = wArr[i - 1] + frac * (wArr[i] - wArr[i - 1]);
                        double dbCross = olMagDb[i - 1] + frac * (olMagDb[i] - olMagDb[i - 1]);
                        gmDb = -dbCross;
                    }
                }
            }

            const int uN = 181;
            var uRe = new double[uN];
            var uIm = new double[uN];
            for (int i = 0; i < uN; i++)
            {
                double a = 2.0 * Math.PI * i / (uN - 1);
                uRe[i] = Math.Cos(a);
                uIm[i] = Math.Sin(a);
            }

            // Poles & Zeros + Root Locus of L(s) = olNum / olDen (varying K on top of normalized L)
            Complex[] olPoles = FindPolynomialRoots(olDen);
            Complex[] olZeros = FindPolynomialRoots(olNum);

            double[] clCharPoly = AddPoly(olDen, olNum);
            Complex[] clPoles = FindPolynomialRoots(clCharPoly);
            bool stable = true;
            for (int i = 0; i < clPoles.Length; i++)
            {
                if (clPoles[i].Real >= -1e-6) { stable = false; break; }
            }

            // Root Locus branches of Plant P(s) with proportional gain K in [0, RootLocusMaxK]
            double[] rlRe, rlIm;
            ComputeRootLocus(pNum, pDen, Math.Max(1.0, cfg.RootLocusMaxK), 90, out rlRe, out rlIm);

            // Time-domain Step simulation (Open-loop, Continuous Closed-Loop, Digital ZOH Closed-Loop)
            double dur = Math.Max(0.2, Math.Min(30.0, cfg.SimDurationSec));
            const int simN = 800;
            double dt = dur / (simN - 1);
            var tVec = new double[simN];
            var rVec = new double[simN];
            var yOpen = new double[simN];
            var yCont = new double[simN];
            var yDig = new double[simN];
            var uCont = new double[simN];

            double ts = Math.Max(dt, cfg.DigitalSamplePeriodSec);
            double uLim = Math.Max(0.5, cfg.ActuatorLimit);

            // State-space canonical simulations
            var plantOpen = new CanonicalTfState(pNum, pDen);
            var plantCont = new CanonicalTfState(pNum, pDen);
            var plantDig = new CanonicalTfState(pNum, pDen);

            var pidCont = new PidController
            {
                Kp = cfg.Kp,
                Ki = (cfg.ControllerKind == ControlLoopKind.Pi || cfg.ControllerKind == ControlLoopKind.Pid) ? cfg.Ki : 0.0,
                Kd = (cfg.ControllerKind == ControlLoopKind.Pd || cfg.ControllerKind == ControlLoopKind.Pid) ? cfg.Kd : 0.0,
                DerivativeFilterN = Math.Max(2.0, cfg.DerivativeFilterN),
                UMin = -uLim,
                UMax = uLim
            };
            var pidDig = new PidController
            {
                Kp = cfg.Kp,
                Ki = pidCont.Ki,
                Kd = pidCont.Kd,
                DerivativeFilterN = pidCont.DerivativeFilterN,
                UMin = -uLim,
                UMax = uLim
            };
            var leadLagCont = new CanonicalTfState(cNum, cDen);
            var leadLagDig = new CanonicalTfState(cNum, cDen);

            double nextSampleT = 0.0;
            double heldU = 0.0;
            double yContPrev = 0.0, yDigPrev = 0.0;

            double maxPoleMag = 10.0;
            for (int i = 0; i < olPoles.Length; i++)
                if (olPoles[i].Magnitude > maxPoleMag) maxPoleMag = olPoles[i].Magnitude;
            for (int i = 0; i < clPoles.Length; i++)
                if (clPoles[i].Magnitude > maxPoleMag) maxPoleMag = clPoles[i].Magnitude;
            int subSteps = Math.Max(4, Math.Min(64, (int)Math.Ceiling(maxPoleMag * dt * 16.0)));
            double h = dt / subSteps;

            for (int i = 0; i < simN; i++)
            {
                double tNow = i * dt;
                tVec[i] = tNow;
                rVec[i] = 1.0;

                // Digital ZOH update check (while loop ensures no sample tick is skipped if dt > ts)
                while (tNow + 1e-12 >= nextSampleT)
                {
                    if (cfg.ControllerKind == ControlLoopKind.LeadLag)
                    {
                        heldU = Clamp(leadLagDig.Step(1.0 - yDigPrev, ts), -uLim, uLim);
                    }
                    else
                    {
                        heldU = pidDig.Update(1.0, yDigPrev, ts);
                    }
                    nextSampleT += ts;
                }

                double uLast = 0.0;
                for (int s = 0; s < subSteps; s++)
                {
                    plantOpen.Step(1.0, h);

                    double uC;
                    if (cfg.ControllerKind == ControlLoopKind.LeadLag)
                        uC = Clamp(leadLagCont.Step(1.0 - yContPrev, h), -uLim, uLim);
                    else
                        uC = pidCont.Update(1.0, yContPrev, h);

                    yContPrev = plantCont.Step(uC, h);
                    yDigPrev = plantDig.Step(heldU, h);
                    uLast = uC;
                }

                yOpen[i] = Clamp(plantOpen.Output, -100.0, 100.0);
                yCont[i] = Clamp(yContPrev, -100.0, 100.0);
                yDig[i] = Clamp(yDigPrev, -100.0, 100.0);
                uCont[i] = uLast;
            }

            StepResponse mCont = StepMetrics.Analyze(yCont, dt, 1.0);
            StepResponse mDig = StepMetrics.Analyze(yDig, dt, 1.0);

            bool digStable = true;
            double tailMaxErr = 0.0;
            double midMaxErr = 0.0;
            for (int i = 0; i < simN; i++)
            {
                if (double.IsNaN(yDig[i]) || double.IsInfinity(yDig[i]) || Math.Abs(yDig[i]) >= 25.0)
                {
                    digStable = false;
                    break;
                }
                double e = Math.Abs(yDig[i] - 1.0);
                if (i >= simN / 2 && i < (3 * simN) / 4 && e > midMaxErr) midMaxErr = e;
                if (i >= (3 * simN) / 4 && e > tailMaxErr) tailMaxErr = e;
            }
            if (digStable && tailMaxErr > 0.5 && tailMaxErr > midMaxErr * 1.15)
                digStable = false;

            PidGains znGains = new PidGains { Kp = cfg.Kp, Ki = cfg.Ki, Kd = cfg.Kd };
            bool znValid = false;
            try
            {
                bool openLoopBounded = yOpen[simN - 1] > 1e-4 && Math.Abs(yOpen[simN - 1]) < 95.0;
                if (openLoopBounded)
                {
                    ZnParams zn = ZieglerNichols.FitReactionCurve(yOpen, dt, 1.0);
                    if (zn.T > 1e-6 && zn.L > 1e-3 && zn.StaticGainK > 1e-6 && (zn.T / zn.L) < 80.0)
                    {
                        znGains = ZieglerNichols.PidTuning(zn.L, zn.T, zn.StaticGainK);
                        znValid = true;
                    }
                }
            }
            catch { }

            double peakMs = minDistToCrit > 1e-4 ? (1.0 / minDistToCrit) : 999.0;

            return new ControlLabResult
            {
                PlantNumDesc = pNum,
                PlantDenDesc = pDen,
                FreqRadPerSec = wArr,
                FreqHz = fHz,
                OpenLoopMagDb = olMagDb,
                OpenLoopPhaseDeg = olPhase,
                ClosedLoopMagDb = clMagDb,
                ClosedLoopPhaseDeg = clPhase,
                NyquistRe = nyqRe,
                NyquistIm = nyqIm,
                UnitCircleRe = uRe,
                UnitCircleIm = uIm,
                RootLocusRe = rlRe,
                RootLocusIm = rlIm,
                OpenLoopPolesRe = GetRe(olPoles),
                OpenLoopPolesIm = GetIm(olPoles),
                OpenLoopZerosRe = GetRe(olZeros),
                OpenLoopZerosIm = GetIm(olZeros),
                ClosedLoopPolesRe = GetRe(clPoles),
                ClosedLoopPolesIm = GetIm(clPoles),
                TimeSeconds = tVec,
                ReferenceStep = rVec,
                OpenLoopStepY = yOpen,
                ContinuousClosedY = yCont,
                DigitalZohClosedY = yDig,
                ControlEffortU = uCont,
                GainMarginDb = gmDb,
                PhaseMarginDeg = pmDeg,
                GainCrossoverRadS = wGc,
                PhaseCrossoverRadS = wPc,
                PeakSensitivityMs = peakMs,
                ClosedLoopStable = stable,
                DigitalClosedLoopStable = digStable,
                ContinuousMetrics = mCont,
                DigitalMetrics = mDig,
                SuggestedZnGains = znGains,
                Summary = string.Format(
                    "Cont={0} Dig={1} | GM={2} | PM={3} | Ms={4:F2} | Cont OS={5:F1}% Ts2%={6:F3}s | Dig(Ts={7:F1}ms) OS={8:F1}% | {9}",
                    stable ? "YES" : "UNSTABLE",
                    digStable ? "STABLE" : "UNSTABLE",
                    double.IsInfinity(gmDb) ? "Inf dB" : gmDb.ToString("F1") + " dB",
                    double.IsNaN(pmDeg) ? "N/A" : pmDeg.ToString("F1") + " deg",
                    peakMs,
                    mCont.OvershootPct, mCont.SettlingTime2Pct,
                    ts * 1000.0, mDig.OvershootPct,
                    znValid
                        ? string.Format(CultureInfo.InvariantCulture, "ZN Suggest: Kp={0:F2}, Ki={1:F2}, Kd={2:F3}", znGains.Kp, znGains.Ki, znGains.Kd)
                        : "ZN Suggest: N/A (open-loop not S-curve)")
            };
        }

        private static void BuildControllerPolynomial(
            ControlLabConfig cfg, out double[] numDesc, out double[] denDesc)
        {
            double kp = cfg.Kp;
            double ki = cfg.Ki;
            double kd = cfg.Kd;
            double nFilt = Math.Max(2.0, cfg.DerivativeFilterN);
            // Matches PidController discrete filter alpha = 1 / (1 + nFilt * dt), i.e. H_d(s) = Kd*s / (1 + s/nFilt)
            double tf = 1.0 / nFilt;

            switch (cfg.ControllerKind)
            {
                case ControlLoopKind.Proportional:
                    numDesc = new[] { kp };
                    denDesc = new[] { 1.0 };
                    break;
                case ControlLoopKind.Pi:
                    numDesc = new[] { kp, ki };
                    denDesc = new[] { 1.0, 0.0 };
                    break;
                case ControlLoopKind.Pd:
                    // Kp + Kd*s / (1 + tf*s) = ((Kp*tf + Kd)*s + Kp) / (tf*s + 1)
                    numDesc = new[] { kp * tf + kd, kp };
                    denDesc = new[] { tf, 1.0 };
                    break;
                case ControlLoopKind.LeadLag:
                    numDesc = new[] { kp * Math.Max(1e-4, cfg.LeadTauSec), kp };
                    denDesc = new[] { Math.Max(1e-4, cfg.LagTauSec), 1.0 };
                    break;
                default: // PID with derivative filter
                    // (Kp + Ki/s + Kd*s/(tf*s+1)) = ((Kp*tf + Kd)*s^2 + (Kp + Ki*tf)*s + Ki) / (tf*s^2 + s)
                    numDesc = new[] { kp * tf + kd, kp + ki * tf, ki };
                    denDesc = new[] { tf, 1.0, 0.0 };
                    break;
            }
        }

        private static void ComputeRootLocus(
            double[] pNum, double[] pDen, double kMax, int steps, out double[] rlRe, out double[] rlIm)
        {
            int deg = pDen.Length - 1;
            if (deg <= 0)
            {
                rlRe = new double[0];
                rlIm = new double[0];
                return;
            }

            var branchesRe = new double[deg][];
            var branchesIm = new double[deg][];
            for (int b = 0; b < deg; b++)
            {
                branchesRe[b] = new double[steps];
                branchesIm[b] = new double[steps];
            }

            Complex[] prevRoots = null;
            for (int s = 0; s < steps; s++)
            {
                double k = (s == 0) ? 0.0 : kMax * Math.Pow((double)s / (steps - 1), 2.0);
                double[] scaledNum = new double[pNum.Length];
                for (int j = 0; j < pNum.Length; j++) scaledNum[j] = k * pNum[j];
                double[] charPoly = AddPoly(pDen, scaledNum);
                Complex[] roots = FindPolynomialRoots(charPoly);

                if (prevRoots != null && roots.Length == prevRoots.Length)
                    roots = MatchNearestRoots(prevRoots, roots);

                for (int b = 0; b < deg && b < roots.Length; b++)
                {
                    branchesRe[b][s] = roots[b].Real;
                    branchesIm[b][s] = roots[b].Imaginary;
                }
                prevRoots = roots;
            }

            var outRe = new List<double>(deg * (steps + 1));
            var outIm = new List<double>(deg * (steps + 1));
            for (int b = 0; b < deg; b++)
            {
                for (int s = 0; s < steps; s++)
                {
                    outRe.Add(branchesRe[b][s]);
                    outIm.Add(branchesIm[b][s]);
                }
                outRe.Add(double.NaN);
                outIm.Add(double.NaN);
            }
            rlRe = outRe.ToArray();
            rlIm = outIm.ToArray();
        }

        private static Complex[] MatchNearestRoots(Complex[] prev, Complex[] curr)
        {
            int n = curr.Length;
            var used = new bool[n];
            var ordered = new Complex[n];
            for (int i = 0; i < n; i++)
            {
                int bestIdx = 0;
                double bestD = double.MaxValue;
                for (int j = 0; j < n; j++)
                {
                    if (used[j]) continue;
                    double d = (prev[i] - curr[j]).Magnitude;
                    if (d < bestD) { bestD = d; bestIdx = j; }
                }
                used[bestIdx] = true;
                ordered[i] = curr[bestIdx];
            }
            return ordered;
        }

        public static Complex[] FindPolynomialRoots(double[] coeffsDesc)
        {
            if (coeffsDesc == null) return new Complex[0];
            int firstNonZero = 0;
            while (firstNonZero < coeffsDesc.Length && Math.Abs(coeffsDesc[firstNonZero]) < 1e-14)
                firstNonZero++;
            int n = coeffsDesc.Length - 1 - firstNonZero;
            if (n <= 0) return new Complex[0];

            double lead = coeffsDesc[firstNonZero];
            var a = new Complex[n + 1];
            for (int i = 0; i <= n; i++) a[i] = new Complex(coeffsDesc[firstNonZero + i] / lead, 0.0);

            if (n == 1) return new[] { -a[1] };

            var roots = new Complex[n];
            double radius = 1.0;
            for (int i = 1; i <= n; i++)
                radius = Math.Max(radius, Math.Pow(Math.Max(1e-6, a[i].Magnitude), 1.0 / i));
            radius = Math.Min(50.0, radius * 0.8 + 0.4);

            for (int i = 0; i < n; i++)
            {
                double angle = 2.0 * Math.PI * i / n + 0.137;
                roots[i] = new Complex(radius * Math.Cos(angle), radius * Math.Sin(angle));
            }

            // Durand-Kerner iteration
            for (int iter = 0; iter < 120; iter++)
            {
                double maxDelta = 0.0;
                for (int i = 0; i < n; i++)
                {
                    Complex pVal = EvalPoly(a, roots[i]);
                    Complex denom = Complex.One;
                    for (int j = 0; j < n; j++)
                    {
                        if (i == j) continue;
                        Complex diff = roots[i] - roots[j];
                        if (diff.Magnitude < 1e-12) diff = new Complex(1e-8, 1e-8);
                        denom *= diff;
                    }
                    Complex delta = pVal / denom;
                    roots[i] -= delta;
                    if (delta.Magnitude > maxDelta) maxDelta = delta.Magnitude;
                }
                if (maxDelta < 1e-10) break;
            }
            return roots;
        }

        private static Complex EvalPoly(double[] coeffsDesc, Complex s)
        {
            Complex acc = Complex.Zero;
            for (int i = 0; i < coeffsDesc.Length; i++)
                acc = acc * s + coeffsDesc[i];
            return acc;
        }

        private static Complex EvalPoly(Complex[] coeffsDesc, Complex s)
        {
            Complex acc = Complex.Zero;
            for (int i = 0; i < coeffsDesc.Length; i++)
                acc = acc * s + coeffsDesc[i];
            return acc;
        }

        private static double[] NormalizePoly(double[] input, double[] fallback)
        {
            if (input == null || input.Length == 0) return fallback;
            int idx = 0;
            while (idx < input.Length - 1 && Math.Abs(input[idx]) < 1e-14) idx++;
            var res = new double[input.Length - idx];
            Array.Copy(input, idx, res, 0, res.Length);
            return res;
        }

        private static double[] AddPoly(double[] aDesc, double[] bDesc)
        {
            int n = Math.Max(aDesc.Length, bDesc.Length);
            var res = new double[n];
            for (int i = 0; i < aDesc.Length; i++) res[n - aDesc.Length + i] += aDesc[i];
            for (int i = 0; i < bDesc.Length; i++) res[n - bDesc.Length + i] += bDesc[i];
            return res;
        }

        private static double[] MultiplyPoly(double[] aDesc, double[] bDesc)
        {
            var res = new double[aDesc.Length + bDesc.Length - 1];
            for (int i = 0; i < aDesc.Length; i++)
                for (int j = 0; j < bDesc.Length; j++)
                    res[i + j] += aDesc[i] * bDesc[j];
            return res;
        }

        private static double[] GetRe(Complex[] arr)
        {
            var r = new double[arr.Length];
            for (int i = 0; i < arr.Length; i++) r[i] = arr[i].Real;
            return r;
        }

        private static double[] GetIm(Complex[] arr)
        {
            var r = new double[arr.Length];
            for (int i = 0; i < arr.Length; i++) r[i] = arr[i].Imaginary;
            return r;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        /// <summary>
        /// Controllable canonical form ODE state-space realization for arbitrary proper G(s) = N(s)/D(s).
        /// </summary>
        private sealed class CanonicalTfState
        {
            private readonly int _order;
            private readonly double[] _aDesc; // normalized monic denominator (length _order + 1)
            private readonly double[] _bPad;  // numerator padded to length _order + 1
            private readonly double[] _x;     // states x[0]=z, x[1]=z', ..., x[_order-1]=z^(_order-1)
            private readonly double _d0;
            public double Output { get; private set; }

            public CanonicalTfState(double[] numDesc, double[] denDesc)
            {
                double[] d = NormalizePoly(denDesc, new[] { 1.0 });
                double[] n = NormalizePoly(numDesc, new[] { 0.0 });
                _order = d.Length - 1;
                double lead = Math.Abs(d[0]) > 1e-12 ? d[0] : 1.0;

                _aDesc = new double[_order + 1];
                for (int i = 0; i <= _order; i++) _aDesc[i] = d[i] / lead;

                _bPad = new double[_order + 1];
                int offset = (_order + 1) - Math.Min(_order + 1, n.Length);
                for (int i = 0; i < Math.Min(_order + 1, n.Length); i++)
                    _bPad[offset + i] = n[n.Length - Math.Min(_order + 1, n.Length) + i] / lead;

                _d0 = _bPad[0];
                _x = new double[Math.Max(1, _order)];
            }

            public double Step(double u, double dt)
            {
                if (_order <= 0)
                {
                    Output = _d0 * u;
                    return Output;
                }

                // RK4 integration
                var k1 = EvalDeriv(_x, u);
                var tmp = new double[_order];
                for (int i = 0; i < _order; i++) tmp[i] = _x[i] + 0.5 * dt * k1[i];
                var k2 = EvalDeriv(tmp, u);
                for (int i = 0; i < _order; i++) tmp[i] = _x[i] + 0.5 * dt * k2[i];
                var k3 = EvalDeriv(tmp, u);
                for (int i = 0; i < _order; i++) tmp[i] = _x[i] + dt * k3[i];
                var k4 = EvalDeriv(tmp, u);

                for (int i = 0; i < _order; i++)
                    _x[i] += (dt / 6.0) * (k1[i] + 2.0 * k2[i] + 2.0 * k3[i] + k4[i]);

                // y = sum_{i=0}^{order-1} (b_{order-i} - d0 * a_{order-i}) * x[i] + d0 * u
                double y = _d0 * u;
                for (int i = 0; i < _order; i++)
                {
                    int idx = _order - i;
                    y += (_bPad[idx] - _d0 * _aDesc[idx]) * _x[i];
                }
                Output = y;
                return y;
            }

            private double[] EvalDeriv(double[] x, double u)
            {
                var dx = new double[_order];
                for (int i = 0; i < _order - 1; i++)
                    dx[i] = x[i + 1];
                double top = u;
                for (int i = 0; i < _order; i++)
                {
                    int idx = _order - i;
                    top -= _aDesc[idx] * x[i];
                }
                dx[_order - 1] = top;
                return dx;
            }
        }
    }
}
