// =====================================================================
// ENF OcsFFT — Core / Signals / ModernControlAndCircuitsEngine.cs
// ---------------------------------------------------------------------
// International-Standard (IEEE / ABET / MIT / ETH) Multi-Tier Labs:
//   1. Circuit Fault Injection + Diode Bridge Rectifier Ripple Lab
//   2. State-Space Control: Controllability/Observability, Continuous LQR
//      (CARE), Luenberger Observer, Inverted Pendulum / Ball&Beam / Motor
//   3. Sliding-Mode Control (SMC) & Constrained Linear MPC
//   4. 1st/2nd-Order Sigma-Delta ADC (Noise Shaping) & SAR ADC Trace
//   5. FPGA LUT/FF/DSP48E2/BRAM36K Estimator & Vivado Tcl Script Gen
//   6. Ph.D. DSP: Compressed Sensing (OMP) & Bispectrum / Bicoherence
//   7. Audio Research: Allen-Berkley Image-Source RIR, MVDR Mic Array &
//      Double-Talk Acoustic Echo Canceller (AEC)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    public enum CircuitFaultKind
    {
        None = 0,
        OpenCapacitor = 1,
        ShortedCapacitor = 2,
        OpenInductor = 3,
        DriftedResistorPlus50Pct = 4,
        DriftedCapacitorMinus40Pct = 5
    }

    public enum RectifierTopologyKind
    {
        HalfWave = 0,
        FullWaveBridge = 1
    }

    public sealed class DiodeRectifierResult
    {
        public double[] TimeSec = new double[0];
        public double[] SourceAcV = new double[0];
        public double[] RectifiedLoadV = new double[0];
        public double DcMeanV;
        public double RippleVpp;
        public double RippleFactorPct;
        public double ConductionAngleDeg;
        public string Summary = "";
    }

    public enum PhysicalPlantKind
    {
        InvertedPendulumCart = 0,
        DcMotorVelocityPos = 1,
        BallAndBeam = 2,
        TwoTankLevel = 3
    }

    public sealed class ModernControlResult
    {
        public double[] TimeSec = new double[0];
        public double[] StateX1 = new double[0];
        public double[] StateX2 = new double[0];
        public double[] ObserverEstX1 = new double[0];
        public double[] ControlEffortU = new double[0];
        public double[] LqrGainsK = new double[0];
        public int ControllabilityRank;
        public int ObservabilityRank;
        public double SettlingTimeSec;
        public string SettlingStatus = "Settled";
        public double CareResidualNorm;
        public double PeakControlU;
        public string Summary = "";
    }

    public sealed class NonlinearMpcResult
    {
        public double[] TimeSec = new double[0];
        public double[] Reference = new double[0];
        public double[] SmcOutputY = new double[0];
        public double[] SmcControlU = new double[0];
        public double[] MpcOutputY = new double[0];
        public double[] MpcControlU = new double[0];
        public double SmcIae;
        public double MpcIae;
        public string Summary = "";
    }

    public sealed class SigmaDeltaAdcResult
    {
        public double[] BitStream = new double[0];
        public double[] FreqHz = new double[0];
        public double[] PsdDb = new double[0];
        public double[] DecimatedOut = new double[0];
        public double SnrDb;
        public double EnobBits;
        public double NoiseShapingSlopeDbPerOct;
        public string Summary = "";
    }

    public sealed class SarAdcTraceResult
    {
        public double[] StepIndex = new double[0];
        public double[] DacTrialVolts = new double[0];
        public int[] Bits = new int[0];
        public double QuantizedVolts;
        public double ErrorVolts;
        public string BinaryCode = "";
        public string Summary = "";
    }

    public sealed class FpgaResourceEstimate
    {
        public int LutCount;
        public int FfCount;
        public int Dsp48Count;
        public int Bram36Count;
        public double EstMaxClockMhz;
        public string VivadoTclScript = "";
        public string Summary = "";
    }

    public sealed class CompressedSensingResult
    {
        public double[] TimeAxis = new double[0];
        public double[] TrueSignal = new double[0];
        public double[] OmpRecovered = new double[0];
        public double[] L2MinNorm = new double[0];
        public double[] SampleMaskIdx = new double[0];
        public double OmpSnrDb;
        public double L2SnrDb;
        public string Summary = "";
    }

    public sealed class BispectrumResult
    {
        public double[] FreqHz = new double[0];
        public double[] BispectrumDiagDb = new double[0];
        public double[] BicoherenceDiag = new double[0];
        public double PeakBicoherence;
        public double PeakCoupledFreqHz;
        public string Summary = "";
    }

    public sealed class ImageSourceRoomResult
    {
        public double[] ImpulseResponse = new double[0];
        public RoomAcousticsResult Acoustics;
        public string Summary = "";
    }

    public sealed class MicBeamformerResult
    {
        public double[] AnglesDeg = new double[0];
        public double[] DasPatternDb = new double[0];
        public double[] MvdrPatternDb = new double[0];
        public double NullDepthDb;
        public string Summary = "";
    }

    public sealed class AecDoubleTalkResult
    {
        public double[] TimeSec = new double[0];
        public double[] FarEndMic = new double[0];
        public double[] ResidualError = new double[0];
        public double[] ErleDb = new double[0];
        public bool[] DoubleTalkFlag = new bool[0];
        public double MeanErleSingleTalkDb;
        public string Summary = "";
    }

    public static class ModernControlAndCircuitsEngine
    {
        // ==============================================================
        // 1. CIRCUIT FAULT INJECTION & DIODE RECTIFIER LAB
        // ==============================================================
        public static CircuitSimulationResult SimulateCircuitWithFault(CircuitSpec nominal, CircuitFaultKind fault)
        {
            if (nominal == null) throw new ArgumentNullException("nominal");
            double r = nominal.ROhms;
            double l = nominal.LHenries;
            double c = nominal.CFarads;

            switch (fault)
            {
                case CircuitFaultKind.OpenCapacitor:
                    c = 1e-15; // negligible capacitance
                    break;
                case CircuitFaultKind.ShortedCapacitor:
                    c = 1e3;   // giant cap = AC short to ground
                    break;
                case CircuitFaultKind.OpenInductor:
                    l = 1e2;   // high choke reactance
                    break;
                case CircuitFaultKind.DriftedResistorPlus50Pct:
                    r *= 1.50;
                    break;
                case CircuitFaultKind.DriftedCapacitorMinus40Pct:
                    c *= 0.60;
                    break;
            }
            CircuitSpec fSpec = CircuitLabEngine.Describe(nominal.Topology, nominal.OutputNode, r, l, c);
            double fs = Math.Max(1000.0, nominal.RecommendedSampleRateHz);
            double[] step = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Step, fs, 512, 5.0, 0.0, nominal.RecommendedSquareHz, fSpec);
            return CircuitLabEngine.Simulate(nominal.Topology, nominal.OutputNode, r, l, c, step, fs);
        }

        public static DiodeRectifierResult SimulateDiodeRectifier(
            RectifierTopologyKind topo,
            double vPeakAc = 12.0,
            double lineFreqHz = 50.0,
            double loadROhms = 220.0,
            double filterCapF = 470e-6,
            double diodeDropV = 0.7)
        {
            double f = Math.Max(1.0, lineFreqHz);
            double rLoad = Math.Max(5.0, loadROhms);
            double cFilt = Math.Max(1e-9, filterCapF);
            int n = 720;
            double dur = 3.0 / f; // 3 full cycles
            double dt = dur / (n - 1);

            var tArr = new double[n];
            var vAc = new double[n];
            var vOut = new double[n];

            double vCap = 0.0;
            double vfTotal = topo == RectifierTopologyKind.FullWaveBridge ? (2.0 * diodeDropV) : diodeDropV;
            int conductingPts = 0;

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                tArr[i] = t;
                double vs = vPeakAc * Math.Sin(2.0 * Math.PI * f * t);
                vAc[i] = vs;

                double drive = topo == RectifierTopologyKind.FullWaveBridge ? Math.Abs(vs) : vs;
                if (drive - vfTotal > vCap)
                {
                    vCap = drive - vfTotal;
                    if (i >= n / 3) conductingPts++;
                }
                else
                {
                    // RC exponential discharge during diode off period
                    vCap *= Math.Exp(-dt / (rLoad * cFilt));
                }
                vOut[i] = vCap;
            }

            // Steady-state metrics over last 2 cycles
            int s0 = n / 3;
            double vMin = double.PositiveInfinity, vMax = double.NegativeInfinity, vSum = 0.0;
            for (int i = s0; i < n; i++)
            {
                if (vOut[i] < vMin) vMin = vOut[i];
                if (vOut[i] > vMax) vMax = vOut[i];
                vSum += vOut[i];
            }
            double dcMean = vSum / Math.Max(1, n - s0);
            double vpp = Math.Max(0.0, vMax - vMin);
            double ripplePct = dcMean > 1e-6 ? 100.0 * (vpp / (2.0 * Math.Sqrt(2.0) * dcMean)) : 0.0;
            double condDeg = (360.0 * conductingPts) / Math.Max(1, n - s0) / (topo == RectifierTopologyKind.FullWaveBridge ? 2.0 : 1.0);

            return new DiodeRectifierResult
            {
                TimeSec = tArr,
                SourceAcV = vAc,
                RectifiedLoadV = vOut,
                DcMeanV = dcMean,
                RippleVpp = vpp,
                RippleFactorPct = ripplePct,
                ConductionAngleDeg = condDeg,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "{0} Rectifier (Vp={1:F1}V, f={2:F0}Hz, R={3:F0}Ω, C={4:F0}µF): Vdc={5:F2}V | Vpp={6:F2}V | Ripple={7:F2}% | CondAngle={8:F1}°",
                    topo, vPeakAc, f, rLoad, cFilt * 1e6, dcMean, vpp, ripplePct, condDeg)
            };
        }

        // ==============================================================
        // 2. MODERN STATE-SPACE CONTROL, LQR (CARE) & LUENBERGER OBSERVER
        // ==============================================================
        public static ModernControlResult SimulateStateSpaceLqr(
            PhysicalPlantKind plant,
            double qWeight = 15.0,
            double rWeight = 0.25,
            double initPerturb = 0.25)
        {
            // Build 2-state or 4-state linearized state-space (A, B, C)
            int dim;
            double[,] a;
            double[] b;
            double[] c;
            double[] x0;

            if (plant == PhysicalPlantKind.InvertedPendulumCart)
            {
                // Linearized cart-pole (M=1.0kg, m=0.2kg, L=0.5m, g=9.81)
                // States: [x, x_dot, theta, theta_dot]
                dim = 4;
                a = new double[,]
                {
                    { 0.0, 1.0,  0.0,    0.0 },
                    { 0.0, -0.1, -1.962, 0.0 },
                    { 0.0, 0.0,  0.0,    1.0 },
                    { 0.0, 0.2,  23.54,  0.0 }
                };
                b = new[] { 0.0, 1.0, 0.0, -2.0 };
                c = new[] { 0.0, 0.0, 1.0, 0.0 }; // observe angle theta
                x0 = new[] { 0.0, 0.0, initPerturb, 0.0 };
            }
            else if (plant == PhysicalPlantKind.BallAndBeam)
            {
                // States: [r, r_dot, alpha, alpha_dot]
                dim = 4;
                a = new double[,]
                {
                    { 0.0, 1.0, 0.0, 0.0 },
                    { 0.0, 0.0, 7.007, 0.0 },
                    { 0.0, 0.0, 0.0, 1.0 },
                    { 0.0, 0.0, -4.0, -3.5 }
                };
                b = new[] { 0.0, 0.0, 0.0, 12.0 };
                c = new[] { 1.0, 0.0, 0.0, 0.0 };
                x0 = new[] { initPerturb, 0.0, 0.0, 0.0 };
            }
            else if (plant == PhysicalPlantKind.TwoTankLevel)
            {
                dim = 2;
                a = new double[,] { { -0.45, 0.0 }, { 0.45, -0.35 } };
                b = new[] { 1.2, 0.0 };
                c = new[] { 0.0, 1.0 };
                x0 = new[] { initPerturb, -0.5 * initPerturb };
            }
            else // DcMotorVelocityPos
            {
                dim = 2;
                a = new double[,] { { 0.0, 1.0 }, { 0.0, -4.2 } };
                b = new[] { 0.0, 18.0 };
                c = new[] { 1.0, 0.0 };
                x0 = new[] { initPerturb, 0.0 };
            }

            int ctrlRank = ComputeControllabilityRank(a, b, dim);
            int obsRank = ComputeObservabilityRank(a, c, dim);

            // Solve CARE A^T P + P A - P B R^-1 B^T P + Q = 0 via continuous backward DRE integration
            double[,] qMat = new double[dim, dim];
            for (int i = 0; i < dim; i++) qMat[i, i] = (i == 0 || i == 2) ? Math.Max(0.5, qWeight) : Math.Max(0.2, qWeight * 0.15);
            double rScalar = Math.Max(1e-3, rWeight);
            double[,] pMat = SolveCareByIntegration(a, b, qMat, rScalar, dim);

            // Compute normalized CARE Frobenius residual ||A^T P + P A - P B R^-1 B^T P + Q||_F / ||Q||_F
            double resSq = 0.0, qSq = 0.0;
            for (int r = 0; r < dim; r++)
            {
                for (int cIdx = 0; cIdx < dim; cIdx++)
                {
                    double atp = 0.0, pa = 0.0;
                    for (int m = 0; m < dim; m++)
                    {
                        atp += a[m, r] * pMat[m, cIdx];
                        pa += pMat[r, m] * a[m, cIdx];
                    }
                    double pbrbtp = 0.0;
                    double pbR = 0.0, btpC = 0.0;
                    for (int m = 0; m < dim; m++)
                    {
                        pbR += pMat[r, m] * b[m];
                        btpC += b[m] * pMat[m, cIdx];
                    }
                    pbrbtp = pbR * btpC / rScalar;
                    double rij = atp + pa - pbrbtp + qMat[r, cIdx];
                    resSq += rij * rij;
                    qSq += qMat[r, cIdx] * qMat[r, cIdx];
                }
            }
            double careResNorm = Math.Sqrt(resSq / Math.Max(1e-12, qSq));

            // K = R^-1 B^T P
            var kGain = new double[dim];
            for (int col = 0; col < dim; col++)
            {
                double s = 0.0;
                for (int r = 0; r < dim; r++) s += b[r] * pMat[r, col];
                kGain[col] = s / rScalar;
            }

            // Luenberger Observer Gain L via dual CARE (A, C^T, Q_obs=25*I, R_obs=0.1)
            var aT = Transpose(a, dim);
            double[,] qObs = new double[dim, dim];
            for (int i = 0; i < dim; i++) qObs[i, i] = 25.0;
            double[,] pObs = SolveCareByIntegration(aT, c, qObs, 0.1, dim);
            var lGain = new double[dim];
            for (int r = 0; r < dim; r++)
            {
                double s = 0.0;
                for (int col = 0; col < dim; col++) s += pObs[r, col] * c[col];
                lGain[r] = s / 0.1;
            }

            // Closed-loop simulation with observer
            const int nSim = 400;
            double dt = 0.015;
            var tVec = new double[nSim];
            var x1Arr = new double[nSim];
            var x2Arr = new double[nSim];
            var xHatArr = new double[nSim];
            var uArr = new double[nSim];

            var x = (double[])x0.Clone();
            var xHat = new double[dim]; // observer starts at 0 (mismatched IC!)
            double peakU = 0.0;
            double settleT = nSim * dt;

            for (int i = 0; i < nSim; i++)
            {
                tVec[i] = i * dt;
                int mainIdx = plant == PhysicalPlantKind.InvertedPendulumCart ? 2 : 0;
                x1Arr[i] = x[mainIdx];
                x2Arr[i] = x[Math.Min(dim - 1, mainIdx + 1)];
                xHatArr[i] = xHat[mainIdx];

                double u = 0.0;
                for (int j = 0; j < dim; j++) u -= kGain[j] * xHat[j];
                u = Math.Max(-40.0, Math.Min(40.0, u));
                uArr[i] = u;
                if (Math.Abs(u) > peakU) peakU = Math.Abs(u);

                // Measurement y = C x
                double yMeas = 0.0, yHat = 0.0;
                for (int j = 0; j < dim; j++) { yMeas += c[j] * x[j]; yHat += c[j] * xHat[j]; }
                double innov = yMeas - yHat;

                // Euler sub-stepped plant + observer update
                const int sub = 5;
                double h = dt / sub;
                for (int s = 0; s < sub; s++)
                {
                    var dx = new double[dim];
                    var dxH = new double[dim];
                    for (int r = 0; r < dim; r++)
                    {
                        double ax = 0.0, axh = 0.0;
                        for (int col = 0; col < dim; col++)
                        {
                            ax += a[r, col] * x[col];
                            axh += a[r, col] * xHat[col];
                        }
                        dx[r] = ax + b[r] * u;
                        dxH[r] = axh + b[r] * u + lGain[r] * innov;
                    }
                    for (int r = 0; r < dim; r++)
                    {
                        x[r] += h * dx[r];
                        xHat[r] += h * dxH[r];
                    }
                }
            }

            double thresh = Math.Max(0.005, 0.03 * Math.Abs(initPerturb));
            bool anyNonFinite = false;
            int lastAbove = -1;
            for (int i = 0; i < nSim; i++)
            {
                if (double.IsNaN(x1Arr[i]) || double.IsInfinity(x1Arr[i]) || double.IsNaN(uArr[i]) || double.IsInfinity(uArr[i]))
                {
                    anyNonFinite = true;
                    break;
                }
                if (Math.Abs(x1Arr[i]) > thresh) lastAbove = i;
            }

            string settleStatus;
            if (anyNonFinite)
            {
                settleT = double.NaN;
                settleStatus = "InvalidNonFinite";
            }
            else if (lastAbove < 0)
            {
                settleT = 0.0;
                settleStatus = "AlreadySettled";
            }
            else if (lastAbove >= nSim - 1)
            {
                settleT = double.NaN;
                settleStatus = "NotSettledWithinHorizon";
            }
            else
            {
                settleT = tVec[lastAbove + 1];
                settleStatus = "Settled";
            }

            return new ModernControlResult
            {
                TimeSec = tVec,
                StateX1 = x1Arr,
                StateX2 = x2Arr,
                ObserverEstX1 = xHatArr,
                ControlEffortU = uArr,
                LqrGainsK = kGain,
                ControllabilityRank = ctrlRank,
                ObservabilityRank = obsRank,
                SettlingTimeSec = settleT,
                SettlingStatus = settleStatus,
                CareResidualNorm = careResNorm,
                PeakControlU = peakU,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "State-Space LQR ({0}): Rank(C)={1}/{3}, Rank(O)={2}/{3} | CARE Res={4:E2} | Settle={5} | Peak u={6:F2} | K0={7:F2}",
                    plant, ctrlRank, obsRank, dim, careResNorm,
                    double.IsNaN(settleT) ? settleStatus : string.Format(CultureInfo.InvariantCulture, "{0:F2}s ({1})", settleT, settleStatus),
                    peakU, kGain[0])
            };
        }

        // ==============================================================
        // 3. SLIDING-MODE CONTROL (SMC) VS CONSTRAINED LINEAR MPC
        // ==============================================================
        public static NonlinearMpcResult SimulateSmcVsMpc(double uLimit = 8.0, double disturbanceAmp = 1.2)
        {
            // Plant: y'' + 1.2 y' + 2.0 y = 4.0 (u + d)
            const int n = 300;
            double dt = 0.02;
            var tVec = new double[n];
            var refArr = new double[n];
            var ySmc = new double[n];
            var uSmc = new double[n];
            var yMpc = new double[n];
            var uMpc = new double[n];

            double x1s = 0.0, x2s = 0.0;
            double x1m = 0.0, x2m = 0.0;
            double iaeSmc = 0.0, iaeMpc = 0.0;

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                tVec[i] = t;
                double r = t < 3.0 ? 1.0 : 0.4;
                refArr[i] = r;
                double dist = (t >= 1.8 && t <= 3.6) ? disturbanceAmp : 0.0;

                // Sliding Mode Control: s = e_dot + lambda*e, u = u_eq + K_sw * tanh(s / phi)
                double eSmc = r - x1s;
                double sSurf = -x2s + 4.5 * eSmc;
                double uEq = (2.0 * x1s + 1.2 * x2s + 4.5 * (-x2s)) / 4.0;
                double us = Math.Max(-uLimit, Math.Min(uLimit, uEq + 3.2 * Math.Tanh(sSurf / 0.12)));
                ySmc[i] = x1s; uSmc[i] = us;
                iaeSmc += Math.Abs(eSmc) * dt;

                // Receding-Horizon Constrained Linear MPC (N_p = 10 horizon via analytical discrete prediction + projected gradient)
                double um = SolveScalarHorizonMpc(x1m, x2m, r, dt, 10, uLimit);
                yMpc[i] = x1m; uMpc[i] = um;
                iaeMpc += Math.Abs(r - x1m) * dt;

                // Integrate both plants with disturbance
                double accS = 4.0 * (us + dist) - 1.2 * x2s - 2.0 * x1s;
                x2s += accS * dt; x1s += x2s * dt;

                double accM = 4.0 * (um + dist) - 1.2 * x2m - 2.0 * x1m;
                x2m += accM * dt; x1m += x2m * dt;
            }

            return new NonlinearMpcResult
            {
                TimeSec = tVec,
                Reference = refArr,
                SmcOutputY = ySmc,
                SmcControlU = uSmc,
                MpcOutputY = yMpc,
                MpcControlU = uMpc,
                SmcIae = iaeSmc,
                MpcIae = iaeMpc,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Nonlinear SMC vs Constrained MPC (|u|<={0:F1}, dist={1:F1}): SMC IAE={2:F3} | MPC IAE={3:F3}",
                    uLimit, disturbanceAmp, iaeSmc, iaeMpc)
            };
        }

        // ==============================================================
        // 4. IEEE 1241 SIGMA-DELTA ADC & SAR ADC BIT-TRACE
        // ==============================================================
        public static SigmaDeltaAdcResult SimulateSigmaDeltaAdc(int order = 2, int osr = 64, double inputAmp = 0.45)
        {
            int ord = order <= 1 ? 1 : 2;
            int osrClamped = Math.Max(8, Math.Min(256, osr));
            const int n = 4096;
            double fs = 48000.0 * osrClamped;
            double fin = (13.0 / n) * fs; // coherent bin 13

            var bits = new double[n];
            double int1 = 0.0, int2 = 0.0, yPrev = 0.0;
            for (int i = 0; i < n; i++)
            {
                double u = inputAmp * Math.Sin(2.0 * Math.PI * fin * i / fs);
                if (ord == 1)
                {
                    int1 += (u - yPrev);
                    yPrev = int1 >= 0.0 ? 1.0 : -1.0;
                }
                else
                {
                    int1 += (u - yPrev);
                    int2 += (int1 - yPrev);
                    yPrev = int2 >= 0.0 ? 1.0 : -1.0;
                }
                bits[i] = yPrev;
            }

            // Hann-windowed FFT to evaluate in-band [0, fs/(2*osr)] SNR & ENOB per IEEE 1241
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (n - 1)));
                re[i] = bits[i] * w;
            }
            FftEngine.Forward(re, im);

            int half = n / 2 + 1;
            var freqHz = new double[half];
            var psdDb = new double[half];
            int bandMaxBin = Math.Max(18, half / osrClamped);
            double sigP = 0.0, noiseP = 0.0;
            for (int k = 0; k < half; k++)
            {
                freqHz[k] = k * fs / n;
                double p = (re[k] * re[k] + im[k] * im[k]) / (n * (double)n);
                psdDb[k] = 10.0 * Math.Log10(Math.Max(1e-18, p));
                if (k >= 3 && k <= bandMaxBin)
                {
                    if (Math.Abs(k - 13) <= 2) sigP += p;
                    else noiseP += p;
                }
            }

            double snrDb = noiseP > 1e-24 ? 10.0 * Math.Log10(Math.Max(1e-24, sigP) / noiseP) : 90.0;
            double enob = Math.Max(1.0, (snrDb - 1.76) / 6.02);

            // Simple CIC-like boxcar decimation trace for UI
            int decLen = Math.Max(32, n / Math.Min(64, osrClamped));
            int blk = n / decLen;
            var dec = new double[decLen];
            for (int b = 0; b < decLen; b++)
            {
                double s = 0.0;
                for (int k = 0; k < blk; k++) s += bits[b * blk + k];
                dec[b] = s / blk;
            }

            return new SigmaDeltaAdcResult
            {
                BitStream = bits,
                FreqHz = freqHz,
                PsdDb = psdDb,
                DecimatedOut = dec,
                SnrDb = snrDb,
                EnobBits = enob,
                NoiseShapingSlopeDbPerOct = ord == 1 ? 9.0 : 15.0,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Sigma-Delta Modulator (Order={0}, OSR={1}): In-Band SNR={2:F1} dB | IEEE 1241 ENOB={3:F2} bits | Slope=+{4:F0} dB/oct",
                    ord, osrClamped, snrDb, enob, ord == 1 ? 9.0 : 15.0)
            };
        }

        public static SarAdcTraceResult SimulateSarAdcTrace(double vinVolts, double vrefVolts = 3.3, int bits = 10)
        {
            int nBits = Math.Max(4, Math.Min(16, bits));
            double vRef = Math.Max(0.5, vrefVolts);
            double vClamped = Math.Max(0.0, Math.Min(vRef, vinVolts));

            var steps = new double[nBits + 1];
            var trials = new double[nBits + 1];
            var bitArr = new int[nBits];

            double dacAcc = 0.0;
            double weight = vRef * 0.5;
            steps[0] = 0;
            trials[0] = weight;
            var codeStr = new char[nBits];

            for (int b = 0; b < nBits; b++)
            {
                double trial = dacAcc + weight;
                trials[b] = trial;
                steps[b] = b;
                if (vClamped >= trial)
                {
                    bitArr[b] = 1;
                    dacAcc = trial;
                    codeStr[b] = '1';
                }
                else
                {
                    bitArr[b] = 0;
                    codeStr[b] = '0';
                }
                weight *= 0.5;
            }
            steps[nBits] = nBits;
            trials[nBits] = dacAcc;
            string code = new string(codeStr);

            return new SarAdcTraceResult
            {
                StepIndex = steps,
                DacTrialVolts = trials,
                Bits = bitArr,
                QuantizedVolts = dacAcc,
                ErrorVolts = vClamped - dacAcc,
                BinaryCode = code,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "{0}-bit SAR ADC (Vref={1:F2}V, Vin={2:F4}V): Code=0b{3} | Vq={4:F4}V | Err={5:F2} mV",
                    nBits, vRef, vClamped, code, dacAcc, (vClamped - dacAcc) * 1000.0)
            };
        }

        // ==============================================================
        // 5. FPGA RESOURCE ESTIMATOR & VIVADO TCL SCRIPT GENERATOR
        // ==============================================================
        public static FpgaResourceEstimate EstimateFpgaIpResources(int firTaps, int dataBits, int coeffBits, int xfftN = 1024)
        {
            int taps = Math.Max(4, firTaps);
            int wD = Math.Max(8, dataBits);
            int wC = Math.Max(8, coeffBits);
            int nFft = Math.Max(16, xfftN);
            int stages = (int)Math.Round(Math.Log(nFft, 2.0));

            int firDsp = (taps + 1) / 2; // symmetric FIR systolic folding
            int xfftDsp = Math.Max(3, stages * 3);
            int totalDsp = firDsp + xfftDsp;
            int lut = taps * (wD + 4) + stages * 260;
            int ff = taps * (wD + wC + 2) + stages * 340;
            int bram = Math.Max(1, (nFft * 2 * wD + 36863) / 36864);
            double fMax = Math.Max(120.0, 450.0 - 0.8 * stages - 1.5 * Math.Max(0, wD - 18));

            string tcl = string.Format(CultureInfo.InvariantCulture,
                "# Vivado Auto-Generated DSP IP Tcl (OcsFFT)\n" +
                "create_project -force ocsfft_ip_proj ./vivado_proj -part xc7a100tcsg324-1\n" +
                "create_ip -name fir_compiler -vendor xilinx.com -library ip -module_name ocs_fir_0\n" +
                "set_property -dict [list CONFIG.Coefficient_Width {{{0}}} CONFIG.Data_Width {{{1}}} CONFIG.Number_Of_Taps {{{2}}}] [get_ips ocs_fir_0]\n" +
                "create_ip -name xfft -vendor xilinx.com -library ip -module_name ocs_xfft_0\n" +
                "set_property -dict [list CONFIG.transform_length {{{3}}} CONFIG.data_width {{{1}}} CONFIG.scaling_options {{scaled}}] [get_ips ocs_xfft_0]\n",
                wC, wD, taps, nFft);

            return new FpgaResourceEstimate
            {
                LutCount = lut,
                FfCount = ff,
                Dsp48Count = totalDsp,
                Bram36Count = bram,
                EstMaxClockMhz = fMax,
                VivadoTclScript = tcl,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "FPGA Est (7-Series/UltraScale): LUT={0}, FF={1}, DSP48E2={2}, BRAM36K={3}, Fmax~{4:F0} MHz",
                    lut, ff, totalDsp, bram, fMax)
            };
        }

        // ==============================================================
        // 6. PHD IEEE DSP: COMPRESSED SENSING (OMP) & BISPECTRUM
        // ==============================================================
        public static CompressedSensingResult RunCompressedSensingOmp(int nLen = 128, int mSamples = 44, int sparsityK = 3)
        {
            int n = Math.Max(32, Math.Min(256, nLen));
            int m = Math.Max(12, Math.Min(n - 2, mSamples));
            int kSp = Math.Max(1, Math.Min(8, sparsityK));

            // Construct K-sparse DCT/Fourier tone signal
            var trueSig = new double[n];
            int[] trueBins = { 5, 19, 37, 48, 11, 29, 43, 53 };
            double[] trueAmps = { 1.0, -0.75, 0.55, 0.42, 0.65, -0.5, 0.35, -0.3 };
            for (int j = 0; j < kSp; j++)
            {
                int b = trueBins[j] % (n / 2);
                for (int t = 0; t < n; t++)
                    trueSig[t] += trueAmps[j] * Math.Cos(Math.PI * (t + 0.5) * b / n);
            }

            // Deterministic pseudo-random sub-Nyquist sampling indices
            var rng = new Random(707);
            var idxList = new List<int>();
            var used = new bool[n];
            while (idxList.Count < m)
            {
                int cand = rng.Next(n);
                if (!used[cand]) { used[cand] = true; idxList.Add(cand); }
            }
            idxList.Sort();

            // Measurement vector y = Phi * x (subsampled rows of orthonormal DCT-II dictionary)
            var y = new double[m];
            var mIdx = new double[m];
            for (int i = 0; i < m; i++)
            {
                y[i] = trueSig[idxList[i]];
                mIdx[i] = idxList[i];
            }

            // Build M x N sensing matrix A where A[i, col] = DCT_basis(idxList[i], col)
            int nAtoms = n / 2;
            var dict = new double[m, nAtoms];
            for (int i = 0; i < m; i++)
                for (int c = 0; c < nAtoms; c++)
                    dict[i, c] = Math.Cos(Math.PI * (idxList[i] + 0.5) * c / n);

            // Orthogonal Matching Pursuit (OMP) up to kSp atoms
            var residual = (double[])y.Clone();
            var support = new List<int>();
            var chosen = new bool[nAtoms];
            double[] sparseCoeffs = new double[nAtoms];

            for (int step = 0; step < kSp; step++)
            {
                int bestAtom = -1;
                double bestCorr = -1.0;
                for (int c = 0; c < nAtoms; c++)
                {
                    if (chosen[c]) continue;
                    double dot = 0.0, norm = 0.0;
                    for (int i = 0; i < m; i++) { dot += dict[i, c] * residual[i]; norm += dict[i, c] * dict[i, c]; }
                    double score = Math.Abs(dot) / Math.Sqrt(Math.Max(1e-12, norm));
                    if (score > bestCorr) { bestCorr = score; bestAtom = c; }
                }
                if (bestAtom < 0) break;
                chosen[bestAtom] = true;
                support.Add(bestAtom);

                // Least squares on active support
                double[] alpha = SolveSmallLeastSquares(dict, y, support);
                for (int i = 0; i < m; i++)
                {
                    double pred = 0.0;
                    for (int s = 0; s < support.Count; s++) pred += dict[i, support[s]] * alpha[s];
                    residual[i] = y[i] - pred;
                }
                for (int s = 0; s < support.Count; s++) sparseCoeffs[support[s]] = alpha[s];
            }

            var ompRec = new double[n];
            var l2Rec = new double[n];
            var tAxis = new double[n];
            double sigP = 0.0, ompErrP = 0.0, l2ErrP = 0.0;
            for (int t = 0; t < n; t++)
            {
                tAxis[t] = t;
                double v = 0.0;
                for (int c = 0; c < nAtoms; c++)
                    if (Math.Abs(sparseCoeffs[c]) > 1e-12)
                        v += sparseCoeffs[c] * Math.Cos(Math.PI * (t + 0.5) * c / n);
                ompRec[t] = v;
                // Zero-filled / L2 back-projection scaled by N/M
                l2Rec[t] = used[t] ? trueSig[t] : 0.0;

                sigP += trueSig[t] * trueSig[t];
                ompErrP += (trueSig[t] - ompRec[t]) * (trueSig[t] - ompRec[t]);
                l2ErrP += (trueSig[t] - l2Rec[t]) * (trueSig[t] - l2Rec[t]);
            }

            double ompSnr = ompErrP > 1e-18 ? 10.0 * Math.Log10(sigP / ompErrP) : 80.0;
            double l2Snr = l2ErrP > 1e-18 ? 10.0 * Math.Log10(sigP / l2ErrP) : 80.0;

            return new CompressedSensingResult
            {
                TimeAxis = tAxis,
                TrueSignal = trueSig,
                OmpRecovered = ompRec,
                L2MinNorm = l2Rec,
                SampleMaskIdx = mIdx,
                OmpSnrDb = ompSnr,
                L2SnrDb = l2Snr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Compressed Sensing (N={0}, M={1} [{2:F0}% samples], K={3}): OMP SNR={4:F1} dB vs Zero-Fill L2={5:F1} dB",
                    n, m, 100.0 * m / n, kSp, ompSnr, l2Snr)
            };
        }

        public static BispectrumResult ComputeBispectrumDiagonal(double sampleRateHz = 4096.0, double f1Hz = 320.0, double f2Hz = 512.0, bool phaseCoupled = true)
        {
            double fs = Math.Max(512.0, sampleRateHz);
            const int segLen = 256;
            const int nSeg = 24;
            var rng = new Random(199);

            int half = segLen / 2;
            int diagLen = half / 2; // bispectrum diagonal B(f, f) requires 2f <= fs/2
            var bSumRe = new double[diagLen];
            var bSumIm = new double[diagLen];
            var p1Sum = new double[diagLen];
            var p2Sum = new double[diagLen];

            for (int seg = 0; seg < nSeg; seg++)
            {
                double ph1 = rng.NextDouble() * 2.0 * Math.PI;
                double ph2 = rng.NextDouble() * 2.0 * Math.PI;
                double ph3 = phaseCoupled ? (2.0 * ph1) : (rng.NextDouble() * 2.0 * Math.PI);

                var re = new double[segLen];
                var im = new double[segLen];
                for (int i = 0; i < segLen; i++)
                {
                    double t = i / fs;
                    double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (segLen - 1)));
                    double x = Math.Cos(2.0 * Math.PI * f1Hz * t + ph1)
                             + 0.7 * Math.Cos(2.0 * Math.PI * f2Hz * t + ph2)
                             + 0.6 * Math.Cos(2.0 * Math.PI * (2.0 * f1Hz) * t + ph3)
                             + 0.15 * LabCurriculumEngine.NextGaussian(rng);
                    re[i] = x * w;
                }
                FftEngine.Forward(re, im);

                for (int k = 1; k < diagLen; k++)
                {
                    // B(k, k) = X(k) * X(k) * conj(X(2k))
                    Complex xk = new Complex(re[k], im[k]);
                    Complex x2k = new Complex(re[2 * k], im[2 * k]);
                    Complex b = xk * xk * Complex.Conjugate(x2k);
                    bSumRe[k] += b.Real;
                    bSumIm[k] += b.Imaginary;
                    p1Sum[k] += Math.Pow(xk.Magnitude, 4.0);
                    p2Sum[k] += x2k.Magnitude * x2k.Magnitude;
                }
            }

            var freq = new double[diagLen];
            var bispDb = new double[diagLen];
            var bicoh = new double[diagLen];
            double peakBic = 0.0, peakHz = 0.0;
            for (int k = 0; k < diagLen; k++)
            {
                freq[k] = k * fs / segLen;
                double mag = Math.Sqrt(bSumRe[k] * bSumRe[k] + bSumIm[k] * bSumIm[k]) / nSeg;
                bispDb[k] = 20.0 * Math.Log10(Math.Max(1e-12, mag));
                // b² = |Σ Xk² conj(X2k)|² / (Σ |Xk|⁴ · Σ |X2k|²).
                // Both numerator and denominator scale as amplitude^6.
                double denom = p1Sum[k] * p2Sum[k];
                double b2 = denom > 1e-24
                    ? (bSumRe[k] * bSumRe[k] + bSumIm[k] * bSumIm[k]) / denom
                    : double.NaN;
                bicoh[k] = double.IsNaN(b2) ? double.NaN : Math.Min(1.0, Math.Max(0.0, b2));
                if (k >= 2 && bicoh[k] > peakBic) { peakBic = bicoh[k]; peakHz = freq[k]; }
            }

            return new BispectrumResult
            {
                FreqHz = freq,
                BispectrumDiagDb = bispDb,
                BicoherenceDiag = bicoh,
                PeakBicoherence = peakBic,
                PeakCoupledFreqHz = peakHz,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Bispectrum Diagonal (f1={0:F0}Hz, {1}): Peak Bicoherence={2:F3} @ {3:F0} Hz (2f1 coupling)",
                    f1Hz, phaseCoupled ? "COUPLED" : "INDEPENDENT", peakBic, peakHz)
            };
        }

        // ==============================================================
        // 7. AUDIO: ALLEN-BERKLEY IMAGE SOURCE, MVDR MIC ARRAY & AEC
        // ==============================================================
        public static ImageSourceRoomResult SimulateImageSourceRoom(
            double roomLx = 5.5,
            double roomLy = 4.2,
            double roomLz = 3.0,
            double wallAbsorption = 0.25,
            double sampleRateHz = 16000.0)
        {
            double fs = Math.Max(8000.0, sampleRateHz);
            double lx = Math.Max(2.0, roomLx), ly = Math.Max(2.0, roomLy), lz = Math.Max(2.0, roomLz);
            double refl = Math.Sqrt(Math.Max(0.05, Math.Min(0.98, 1.0 - wallAbsorption)));

            double sx = lx * 0.30, sy = ly * 0.35, sz = lz * 0.45;
            double rx = lx * 0.72, ry = ly * 0.68, rz = lz * 0.45;

            int irLen = (int)(0.5 * fs);
            var ir = new double[irLen];
            const double cSound = 343.0;
            const int order = 4;

            for (int nx = -order; nx <= order; nx++)
                for (int ny = -order; ny <= order; ny++)
                    for (int nz = -order; nz <= order; nz++)
                        for (int qx = 0; qx <= 1; qx++)
                            for (int qy = 0; qy <= 1; qy++)
                                for (int qz = 0; qz <= 1; qz++)
                                {
                                    double px = (1 - 2 * qx) * sx + 2 * nx * lx;
                                    double py = (1 - 2 * qy) * sy + 2 * ny * ly;
                                    double pz = (1 - 2 * qz) * sz + 2 * nz * lz;
                                    double d = Math.Sqrt((px - rx) * (px - rx) + (py - ry) * (py - ry) + (pz - rz) * (pz - rz));
                                    int smp = (int)Math.Round((d / cSound) * fs);
                                    if (smp >= 0 && smp < irLen)
                                    {
                                        int bounces = Math.Abs(2 * nx - qx) + Math.Abs(2 * ny - qy) + Math.Abs(2 * nz - qz);
                                        double amp = Math.Pow(refl, bounces) / Math.Max(0.25, d);
                                        ir[smp] += amp;
                                    }
                                }

            double peak = 0.0;
            for (int i = 0; i < irLen; i++) if (Math.Abs(ir[i]) > peak) peak = Math.Abs(ir[i]);
            if (peak > 1e-12) for (int i = 0; i < irLen; i++) ir[i] /= peak;

            RoomAcousticsResult ac = RoomAcoustics.Analyze(ir, fs);
            return new ImageSourceRoomResult
            {
                ImpulseResponse = ir,
                Acoustics = ac,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Allen-Berkley Image-Source ({0:F1}x{1:F1}x{2:F1}m, alpha={3:F2}): EDT={4:F3}s | T20={5:F3}s | RT60={6:F3}s | C50={7:F1}dB",
                    lx, ly, lz, wallAbsorption, ac.EdtSeconds, ac.T20Seconds, ac.Rt60Seconds, ac.C50Db)
            };
        }

        public static MicBeamformerResult SimulateMicArrayBeamformer(int numMics = 8, double spacingM = 0.04, double freqHz = 2400.0, double steerDeg = 15.0, double jammerDeg = -35.0)
        {
            int m = Math.Max(2, Math.Min(16, numMics));
            const double cSound = 343.0;
            double kWave = 2.0 * Math.PI * freqHz / cSound;

            // Build spatial correlation R = sigma_n^2 I + S_sig * a(theta_s) a^H + S_jam * a(theta_j) a^H
            var aSig = BuildSteering(m, kWave * spacingM, steerDeg);
            var aJam = BuildSteering(m, kWave * spacingM, jammerDeg);
            var rRe = new double[m, m];
            var rIm = new double[m, m];
            for (int r = 0; r < m; r++)
            {
                for (int c = 0; c < m; c++)
                {
                    Complex val = 100.0 * aJam[r] * Complex.Conjugate(aJam[c]) + 1.0 * aSig[r] * Complex.Conjugate(aSig[c]);
                    if (r == c) val += 0.05;
                    rRe[r, c] = val.Real;
                    rIm[r, c] = val.Imaginary;
                }
            }

            // Capon / MVDR weights w = R^-1 a_s / (a_s^H R^-1 a_s)
            Complex[] rInvA = SolveComplexLinear(rRe, rIm, aSig, m);
            Complex denom = Complex.Zero;
            for (int i = 0; i < m; i++) denom += Complex.Conjugate(aSig[i]) * rInvA[i];
            var wMvdr = new Complex[m];
            for (int i = 0; i < m; i++) wMvdr[i] = rInvA[i] / (denom.Magnitude > 1e-12 ? denom : Complex.One);

            const int nAng = 181;
            var angs = new double[nAng];
            var dasDb = new double[nAng];
            var mvdrDb = new double[nAng];
            double nullDepth = 0.0;

            for (int i = 0; i < nAng; i++)
            {
                double th = -90.0 + i;
                angs[i] = th;
                Complex[] aTh = BuildSteering(m, kWave * spacingM, th);
                Complex respDas = Complex.Zero, respMvdr = Complex.Zero;
                for (int k = 0; k < m; k++)
                {
                    respDas += Complex.Conjugate(aSig[k]) * aTh[k] / m;
                    respMvdr += Complex.Conjugate(wMvdr[k]) * aTh[k];
                }
                dasDb[i] = Math.Max(-50.0, 20.0 * Math.Log10(Math.Max(1e-4, respDas.Magnitude)));
                mvdrDb[i] = Math.Max(-50.0, 20.0 * Math.Log10(Math.Max(1e-4, respMvdr.Magnitude)));
                if (Math.Abs(th - jammerDeg) < 0.6) nullDepth = mvdrDb[i];
            }

            double nullDepthDb = Math.Max(0.0, -nullDepth);
            return new MicBeamformerResult
            {
                AnglesDeg = angs,
                DasPatternDb = dasDb,
                MvdrPatternDb = mvdrDb,
                NullDepthDb = nullDepthDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "{0}-Mic Array ({1:F0} Hz, Steer={2:F0}°, Jammer={3:F0}°): MVDR Jammer Null Depth = {4:F1} dB",
                    m, freqHz, steerDeg, jammerDeg, nullDepthDb)
            };
        }

        public static AecDoubleTalkResult SimulateAcousticEchoCanceller(double sampleRateHz = 16000.0)
        {
            double fs = Math.Max(8000.0, sampleRateHz);
            const int n = 4000;
            const int lTaps = 32;
            var rng = new Random(808);

            // Simulated room echo path h_room
            var hRoom = new double[lTaps];
            for (int k = 0; k < lTaps; k++)
                hRoom[k] = 0.55 * Math.Exp(-0.14 * k) * Math.Cos(0.45 * k);

            var tVec = new double[n];
            var farEnd = new double[n];
            var errArr = new double[n];
            var erleDb = new double[n];
            var dtdFlag = new bool[n];

            var w = new double[lTaps];
            var xBuf = new double[lTaps];
            double pMic = 1e-4, pErr = 1e-4;
            double erleSingleSum = 0.0;
            int singleCnt = 0;

            for (int i = 0; i < n; i++)
            {
                tVec[i] = i / fs;
                double x = 0.5 * Math.Sin(2.0 * Math.PI * 310.0 * tVec[i]) + 0.35 * LabCurriculumEngine.NextGaussian(rng);
                farEnd[i] = x;

                for (int k = lTaps - 1; k > 0; k--) xBuf[k] = xBuf[k - 1];
                xBuf[0] = x;

                double echo = 0.0;
                for (int k = 0; k < lTaps; k++) echo += hRoom[k] * xBuf[k];

                // Near-end double-talk burst between samples 2400..3000
                double nearSpeech = (i >= 2400 && i <= 3000) ? (0.85 * Math.Sin(2.0 * Math.PI * 620.0 * tVec[i])) : 0.0;
                double mic = echo + nearSpeech + 0.005 * LabCurriculumEngine.NextGaussian(rng);

                double yHat = 0.0;
                for (int k = 0; k < lTaps; k++) yHat += w[k] * xBuf[k];
                double e = mic - yHat;

                // Geigel Double-Talk Detector: freeze adaptation when |mic| > 0.75 * max(|x_buf|)
                double maxX = 0.0;
                for (int k = 0; k < lTaps; k++) if (Math.Abs(xBuf[k]) > maxX) maxX = Math.Abs(xBuf[k]);
                bool dtd = Math.Abs(mic) > 0.85 * Math.Max(0.05, maxX);
                dtdFlag[i] = dtd;

                if (!dtd)
                {
                    double xNorm2 = 1e-4;
                    for (int k = 0; k < lTaps; k++) xNorm2 += xBuf[k] * xBuf[k];
                    double step = 0.45 * e / xNorm2;
                    for (int k = 0; k < lTaps; k++) w[k] += step * xBuf[k];
                }

                pMic = 0.98 * pMic + 0.02 * (mic * mic);
                pErr = 0.98 * pErr + 0.02 * (e * e);
                double curErle = 10.0 * Math.Log10(Math.Max(1e-12, pMic) / Math.Max(1e-12, pErr));
                errArr[i] = e;
                erleDb[i] = curErle;
                if (i > 1200 && i < 2350) { erleSingleSum += curErle; singleCnt++; }
            }

            return new AecDoubleTalkResult
            {
                TimeSec = tVec,
                FarEndMic = farEnd,
                ResidualError = errArr,
                ErleDb = erleDb,
                DoubleTalkFlag = dtdFlag,
                MeanErleSingleTalkDb = erleSingleSum / Math.Max(1, singleCnt),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "NLMS + Geigel DTD Acoustic Echo Canceller: Single-Talk ERLE = {0:F1} dB (Weights frozen during Double-Talk)",
                    erleSingleSum / Math.Max(1, singleCnt))
            };
        }

        // ---- Private Linear Algebra Helpers ----
        private static double[,] SolveCareByIntegration(double[,] a, double[] b, double[,] q, double rScalar, int dim)
        {
            var p = new double[dim, dim];
            for (int i = 0; i < dim; i++) p[i, i] = 1.0;
            const double dt = 0.004;
            for (int step = 0; step < 1500; step++)
            {
                // P_dot = A^T P + P A - (1/R) P B B^T P + Q
                var pb = new double[dim];
                for (int r = 0; r < dim; r++)
                    for (int c = 0; c < dim; c++) pb[r] += p[r, c] * b[c];

                var next = new double[dim, dim];
                for (int r = 0; r < dim; r++)
                {
                    for (int c = 0; c < dim; c++)
                    {
                        double atp = 0.0, pa = 0.0;
                        for (int k = 0; k < dim; k++)
                        {
                            atp += a[k, r] * p[k, c];
                            pa += p[r, k] * a[k, c];
                        }
                        double dp = atp + pa - (pb[r] * pb[c]) / rScalar + q[r, c];
                        next[r, c] = p[r, c] + dt * dp;
                    }
                }
                for (int r = 0; r < dim; r++)
                    for (int c = r; c < dim; c++)
                    {
                        double sym = 0.5 * (next[r, c] + next[c, r]);
                        p[r, c] = sym;
                        p[c, r] = sym;
                    }
            }
            return p;
        }

        private static int ComputeControllabilityRank(double[,] a, double[] b, int dim)
        {
            var mat = new double[dim, dim];
            var cur = (double[])b.Clone();
            for (int col = 0; col < dim; col++)
            {
                for (int r = 0; r < dim; r++) mat[r, col] = cur[r];
                var nxt = new double[dim];
                for (int r = 0; r < dim; r++)
                    for (int k = 0; k < dim; k++) nxt[r] += a[r, k] * cur[k];
                cur = nxt;
            }
            return ComputeNumericRank(mat, dim);
        }

        private static int ComputeObservabilityRank(double[,] a, double[] c, int dim)
        {
            var mat = new double[dim, dim];
            var cur = (double[])c.Clone();
            for (int row = 0; row < dim; row++)
            {
                for (int col = 0; col < dim; col++) mat[row, col] = cur[col];
                var nxt = new double[dim];
                for (int col = 0; col < dim; col++)
                    for (int k = 0; k < dim; k++) nxt[col] += cur[k] * a[k, col];
                cur = nxt;
            }
            return ComputeNumericRank(mat, dim);
        }

        private static int ComputeNumericRank(double[,] m, int n)
        {
            var a = (double[,])m.Clone();
            int rank = 0;
            for (int col = 0; col < n; col++)
            {
                int piv = rank;
                double best = 0.0;
                for (int r = rank; r < n; r++)
                    if (Math.Abs(a[r, col]) > best) { best = Math.Abs(a[r, col]); piv = r; }
                if (best < 1e-6) continue;
                for (int c = col; c < n; c++) { double t = a[rank, c]; a[rank, c] = a[piv, c]; a[piv, c] = t; }
                for (int r = rank + 1; r < n; r++)
                {
                    double f = a[r, col] / a[rank, col];
                    for (int c = col; c < n; c++) a[r, c] -= f * a[rank, c];
                }
                rank++;
            }
            return rank;
        }

        private static double[,] Transpose(double[,] m, int n)
        {
            var t = new double[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++) t[c, r] = m[r, c];
            return t;
        }

        private static double SolveScalarHorizonMpc(double x1, double x2, double target, double dt, int horizon, double uLimit)
        {
            // Projected gradient descent on 10-step quadratic cost sum (r - y_k)^2 + 0.02 u_k^2
            var uSeq = new double[horizon];
            const double alpha = 0.12;
            for (int it = 0; it < 12; it++)
            {
                var p1 = new double[horizon];
                var p2 = new double[horizon];
                double cx1 = x1, cx2 = x2;
                for (int k = 0; k < horizon; k++)
                {
                    double acc = 4.0 * uSeq[k] - 1.2 * cx2 - 2.0 * cx1;
                    cx2 += acc * dt; cx1 += cx2 * dt;
                    p1[k] = cx1; p2[k] = cx2;
                }
                double lam1 = 0.0, lam2 = 0.0;
                for (int k = horizon - 1; k >= 0; k--)
                {
                    double dJdy = -2.0 * (target - p1[k]);
                    double gU = 0.04 * uSeq[k] + 4.0 * dt * lam2;
                    uSeq[k] = Math.Max(-uLimit, Math.Min(uLimit, uSeq[k] - alpha * gU));
                    double nLam2 = lam2 * (1.0 - 1.2 * dt) + lam1 * dt;
                    double nLam1 = lam1 + dJdy - 2.0 * dt * lam2;
                    lam1 = nLam1; lam2 = nLam2;
                }
            }
            return uSeq[0];
        }

        private static double[] SolveSmallLeastSquares(double[,] dict, double[] y, List<int> cols)
        {
            int m = y.Length;
            int k = cols.Count;
            var g = new double[k, k + 1];
            for (int r = 0; r < k; r++)
            {
                for (int c = 0; c < k; c++)
                {
                    double acc = 0.0;
                    for (int i = 0; i < m; i++) acc += dict[i, cols[r]] * dict[i, cols[c]];
                    g[r, c] = acc + (r == c ? 1e-9 : 0.0);
                }
                double rhs = 0.0;
                for (int i = 0; i < m; i++) rhs += dict[i, cols[r]] * y[i];
                g[r, k] = rhs;
            }
            for (int col = 0; col < k; col++)
            {
                int piv = col;
                for (int r = col + 1; r < k; r++)
                    if (Math.Abs(g[r, col]) > Math.Abs(g[piv, col])) piv = r;
                for (int c = col; c <= k; c++) { double t = g[col, c]; g[col, c] = g[piv, c]; g[piv, c] = t; }
                double diag = Math.Abs(g[col, col]) < 1e-12 ? 1e-12 : g[col, col];
                for (int r = col + 1; r < k; r++)
                {
                    double f = g[r, col] / diag;
                    for (int c = col; c <= k; c++) g[r, c] -= f * g[col, c];
                }
            }
            var x = new double[k];
            for (int r = k - 1; r >= 0; r--)
            {
                double s = g[r, k];
                for (int c = r + 1; c < k; c++) s -= g[r, c] * x[c];
                x[r] = s / (Math.Abs(g[r, r]) < 1e-12 ? 1e-12 : g[r, r]);
            }
            return x;
        }

        private static Complex[] BuildSteering(int m, double kd, double deg)
        {
            double s = Math.Sin(deg * Math.PI / 180.0);
            var a = new Complex[m];
            for (int i = 0; i < m; i++)
            {
                double ph = kd * i * s;
                a[i] = new Complex(Math.Cos(ph), Math.Sin(ph));
            }
            return a;
        }

        private static Complex[] SolveComplexLinear(double[,] rRe, double[,] rIm, Complex[] rhs, int n)
        {
            var m = new Complex[n, n + 1];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++) m[r, c] = new Complex(rRe[r, c], rIm[r, c]);
                m[r, n] = rhs[r];
            }
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                for (int r = col + 1; r < n; r++)
                    if (m[r, col].Magnitude > m[piv, col].Magnitude) piv = r;
                for (int c = col; c <= n; c++) { Complex t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t; }
                Complex diag = m[col, col].Magnitude < 1e-12 ? new Complex(1e-12, 0.0) : m[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    Complex f = m[r, col] / diag;
                    for (int c = col; c <= n; c++) m[r, c] -= f * m[col, c];
                }
            }
            var x = new Complex[n];
            for (int r = n - 1; r >= 0; r--)
            {
                Complex s = m[r, n];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / (m[r, r].Magnitude < 1e-12 ? new Complex(1e-12, 0.0) : m[r, r]);
            }
            return x;
        }
    }
}
