// =====================================================================
// ENF OcsFFT — Core / Rf / RfLabEngine.cs
// ---------------------------------------------------------------------
// Multi-tier RF Engineering & Research Engine spanning:
//   * Diploma / Associate:
//       - Transmission lines (Gamma, VSWR, RL, ML, Zin(l), Standing Wave |V(z)|/|I(z)|)
//       - Impedance Matching (L-Section LC, Single Shunt Stub, Quarter-Wave λ/4)
//   * BSc / MSc:
//       - 2-Port Rollett Stability (K, |Delta|, B1, MAG/MSG) riding Core.Rf.SParameterSet
//       - Link Budget (Friis, Two-Ray Ground, Log-Distance Shadowing, Rain Fade)
//       - Cascaded RF Front-End (Friis NF, Cascaded OIP3/IIP3, P1dB, SFDR, MDS, Two-Tone IM3)
//   * MSc / PhD:
//       - RF IQ Modulation + Channel Impairments (AWGN, CFO, Phase Noise, IQ Imbalance,
//         Saleh Nonlinear PA AM/AM-AM/PM, Rayleigh/Rician Fading) analyzed via
//         ModulationMath / PskApskMath / SpectrumMetrics / LimitLine
//       - Phased Array Beamforming (ULA Taper, Quantized Phase Shifters, HPBW, SLL, Directivity)
//       - MIMO Capacity (Nt x Nr Rayleigh SVD + Waterfilling vs Equal Power)
//   * PhD / Postdoc:
//       - Subspace Array DOA (MUSIC, Capon MVDR, Bartlett) via Hermitian Jacobi Eigensolver
//       - LFM Pulse-Compression Radar & 2D Range-Doppler Ambiguity Map
//       - Memory Polynomial Digital Pre-Distorter (DPD) for RF Power Amplifiers
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Rf
{
    public enum RfAcademicLevel
    {
        All = 0,
        DiplomaAssociate = 1,
        BSc = 2,
        MSc = 3,
        PhdPostdoc = 4
    }

    public enum RfPropagationModel
    {
        FriisFreeSpace = 0,
        TwoRayGround = 1,
        LogDistanceShadowing = 2
    }

    public enum ArrayTaperKind
    {
        Uniform = 0,
        Hann = 1,
        Hamming = 2,
        TaylorApprox = 3
    }

    // ------------------------------------------------------------------
    // 1. DIPLOMA / ASSOCIATE: TRANSMISSION LINE & SMITH CHART
    // ------------------------------------------------------------------
    public sealed class TransmissionLineResult
    {
        public Complex GammaLoad;
        public Complex GammaIn;
        public Complex ZIn;
        public double Vswr;
        public double ReturnLossDb;
        public double MismatchLossDb;
        public double ReflectedPowerPct;
        // Historic public name kept for callers: on a lossless line this is the
        // load-absorbed share, 1 - |Gamma|^2, not the power leaving port 2.
        public double TransmittedPowerPct;
        public double ElectricalLengthDeg;
        public double WavelengthMeters;
        public double MicrostripWidthMm;
        public double MicrostripEpsEff;
        public double SkinDepthUm;
        public double[] SmithTrackRe = new double[0];
        public double[] SmithTrackIm = new double[0];
        public double[] DistZ = new double[0];
        public double[] StandingV = new double[0];
        public double[] StandingI = new double[0];
        // The two arrays above carry |V| and |I| against distance; these names say so,
        // and CurrentWave is what the chart's second axis plots.
        public double[] VoltageWave = new double[0];
        public double[] CurrentWave = new double[0];
        public string Summary = "";
    }

    // ------------------------------------------------------------------
    // 2. DIPLOMA / BSc: IMPEDANCE MATCHING STUDIO
    // ------------------------------------------------------------------
    public sealed class ImpedanceMatchResult
    {
        public string TopologyName = "";
        public double DesignFreqHz;
        public double Z0Ohms;
        public double LoadROhms;
        public double LoadXOhms;
        public string Solution1Desc = "";
        public string Solution2Desc = "";
        public double[] SweepFreqHz = new double[0];
        public double[] S11Db = new double[0];
        public double[] S21Db = new double[0];
        public double[] SmithTrajectoryRe = new double[0];
        public double[] SmithTrajectoryIm = new double[0];
        public double Bandwidth10DbMhz;
        public string Summary = "";
    }

    // ------------------------------------------------------------------
    // 3. BSc / MSc: 2-PORT ROLLETT STABILITY & MAG/MSG
    // ------------------------------------------------------------------
    public sealed class TwoPortStabilityResult
    {
        public double[] FreqHz = new double[0];
        public double[] RollettK = new double[0];
        public double[] Mu1 = new double[0];
        public double[] Mu2 = new double[0];
        public double[] DeltaMag = new double[0];
        public double[] MaxGainDb = new double[0];
        public bool[] UnconditionallyStable = new bool[0];
        public string Summary = "";
    }

    // ------------------------------------------------------------------
    // 4. BSc / MSc: LINK BUDGET & CASCADED NONLINEAR FRONT-END
    // ------------------------------------------------------------------
    public sealed class RfStageSpec
    {
        public string Name = "Stage";
        public double GainDb;
        public double NoiseFigureDb;
        public double Oip3Dbm;
    }

    public sealed class LinkBudgetResult
    {
        public double PathLossDb;
        public double ReceivedPowerDbm;
        public double NoiseFloorDbm;
        public double SnrDb;
        public double CascadeGainDb;
        public double CascadeNfDb;
        public double CascadeOip3Dbm;
        public double CascadeIip3Dbm;
        public double CascadeP1DbOutDbm;
        public double MdsDbm;
        public double SfdrDb;
        public double[] DistKm = new double[0];
        public double[] RxDbmVsDist = new double[0];
        public double[] SnrVsDist = new double[0];
        public double[] PinSweepDbm = new double[0];
        public double[] PoutFundDbm = new double[0];
        public double[] PoutIm3Dbm = new double[0];
        /// <summary>Pin at which the linear IM3 extrapolation crosses the compression
        /// level; NaN when it does not cross inside the simulated sweep.</summary>
        public double Ip3CrossPinDbm = double.NaN;
        public string Summary = "";
    }

    // ------------------------------------------------------------------
    // 5. MSc / PhD: RF IQ MODULATION + PA + FADING + OBW/ACPR
    // ------------------------------------------------------------------
    public sealed class RfIqChainResult
    {
        public string ModLabel = "";
        public string SourceKind = "simulated"; // never infer symbol timing from ADC samples
        public double SampleRateHz; // baseband waveform clock, not symbol rate
        public bool SymbolMetricsValid; // known reference/timing only
        public double[] RxI = new double[0];
        public double[] RxQ = new double[0];
        public double[] IdealI = new double[0];
        public double[] IdealQ = new double[0];
        public double[] BasebandWaveI = new double[0];
        public double[] BasebandWaveQ = new double[0];
        public double[] SpecFreqHz = new double[0];
        public double[] SpecDbmHz = new double[0];
        public double[] CcdfXDb = new double[0];
        public double[] CcdfProb = new double[0];
        public double EvmPercent;
        public double EvmDb;
        public double MerDb;
        public double Ber;
        public double Obw99Hz;
        public double ChannelPowerDbm;
        public double AcprDbc;
        public double PaprDb;
        public double EstimatedCfoHz;
        /// <summary>True when the simulated CFO sits outside the estimator's
        /// unambiguous ±Rs/2 window, so the estimate is wrapped and meaningless.</summary>
        public bool CfoAliased;
        public string Summary = "";
    }

    // ------------------------------------------------------------------
    // 6. MSc / PhD: PHASED ARRAY BEAMFORMING & MIMO CAPACITY
    // ------------------------------------------------------------------
    public sealed class PhasedArrayResult
    {
        public double[] AnglesDeg = new double[0];
        public double[] PatternDb = new double[0];
        public double[] PolarX = new double[0];
        public double[] PolarY = new double[0];
        public double HpbwDeg;
        public double FirstSllDb;
        public double DirectivityDbi;
        public bool GratingLobePresent;
        public double[] SnrSweepDb = new double[0];
        public double[] MimoEqualCap = new double[0];
        public double[] MimoWaterfillCap = new double[0];
        public double[] SisoCap = new double[0];
        public string Summary = "";
    }

    // ------------------------------------------------------------------
    // 7. PhD / POSTDOC: MUSIC DOA, RADAR RANGE-DOPPLER & DPD
    // ------------------------------------------------------------------
    public sealed class DoaMusicResult
    {
        public double[] AnglesDeg = new double[0];
        public double[] MusicDb = new double[0];
        public double[] CaponDb = new double[0];
        public double[] BartlettDb = new double[0];
        public double[] EstimatedPeaksDeg = new double[0];
        public double[] Eigenvalues = new double[0];
        public string Summary = "";
    }

    public sealed class RadarRangeDopplerResult
    {
        public double[,] HeatmapDb = new double[0, 0];
        public double[] RangeAxisKm = new double[0];
        public double[] VelocityAxisMps = new double[0];
        public double[] ZeroDopplerProfileDb = new double[0];
        public double[] CfarThresholdDb = new double[0];
        public int DetectedTargetCount;
        public double RangeResolutionM;
        public double VelocityResolutionMps;
        public double ProcessingGainDb;
        public string Summary = "";
    }

    public sealed class PhaseNoiseLeesonResult
    {
        public double[] OffsetHz = new double[0];
        public double[] LogOffsetHz = new double[0];
        public double[] FreeRunningDbcHz = new double[0];
        public double[] PllClosedLoopDbcHz = new double[0];
        public double RmsJitterFreePs;
        public double RmsJitterPllPs;
        public double IntegratedPhaseErrorDeg;
        public string Summary = "";
    }

    public sealed class DpdLinearizationResult
    {
        public double[] FreqHz = new double[0];
        public double[] SpecBeforeDpdDb = new double[0];
        public double[] SpecAfterDpdDb = new double[0];
        public double[] PinEnv = new double[0];
        public double[] PoutBeforeEnv = new double[0];
        public double[] PoutAfterEnv = new double[0];
        public double AcprBeforeDbc;
        public double AcprAfterDbc;
        public double EvmBeforePct;
        public double EvmAfterPct;
        public string Summary = "";
    }

    public static class RfLabEngine
    {
        public const double SpeedOfLight = 299792458.0;

        // ==============================================================
        // 1. DIPLOMA / ASSOCIATE: TRANSMISSION LINE & SMITH CHART
        // ==============================================================
        public static TransmissionLineResult AnalyzeTransmissionLine(
            double z0, double rLoad, double xLoad, double freqHz,
            double lengthMeters, double velocityFactor, double alphaDbPerM)
        {
            if (!(z0 > 0.0 && !double.IsInfinity(z0))) z0 = 50.0;
            if (double.IsNaN(rLoad) || double.IsInfinity(rLoad)) rLoad = 50.0;
            if (double.IsNaN(xLoad) || double.IsInfinity(xLoad)) xLoad = 0.0;
            if (!(freqHz > 0.0 && !double.IsInfinity(freqHz))) freqHz = 1.0e9;
            if (!(velocityFactor > 0.01 && velocityFactor <= 1.0)) velocityFactor = 0.66;
            if (!(lengthMeters >= 0.0 && !double.IsInfinity(lengthMeters))) lengthMeters = 0.0;
            if (!(alphaDbPerM >= 0.0 && !double.IsInfinity(alphaDbPerM))) alphaDbPerM = 0.0;

            double lambda = (SpeedOfLight * velocityFactor) / freqHz;
            double beta = 2.0 * Math.PI / lambda;
            double alphaNp = alphaDbPerM / 8.685889638;

            var zL = new Complex(rLoad, xLoad);
            var z0C = new Complex(z0, 0.0);
            Complex gammaL = (zL - z0C) / (zL + z0C);
            bool activeLoad = gammaL.Magnitude > 1.0 + 1e-9 || rLoad < 0.0;

            Complex prop2 = Complex.Exp(new Complex(-2.0 * alphaNp * lengthMeters, -2.0 * beta * lengthMeters));
            Complex gammaIn = gammaL * prop2;
            Complex zIn = (Complex.One - gammaIn).Magnitude > 1e-12
                ? z0C * (Complex.One + gammaIn) / (Complex.One - gammaIn)
                : new Complex(1e9, 0.0);

            double gRaw = gammaL.Magnitude;
            double gMag = activeLoad ? gRaw : Math.Min(0.999999, gRaw);
            double vswr = activeLoad ? double.PositiveInfinity : (1.0 + gMag) / Math.Max(1e-9, 1.0 - gMag);
            double rlDb = gMag > 1e-12 ? -20.0 * Math.Log10(gMag) : double.PositiveInfinity;
            double mlDb = activeLoad ? double.NaN : ((1.0 - gMag * gMag) > 1e-12 ? -10.0 * Math.Log10(1.0 - gMag * gMag) : double.PositiveInfinity);

            int trackPts = 128;
            var trackRe = new double[trackPts];
            var trackIm = new double[trackPts];
            for (int i = 0; i < trackPts; i++)
            {
                double d = lengthMeters * i / (trackPts - 1);
                Complex g = gammaL * Complex.Exp(new Complex(-2.0 * alphaNp * d, -2.0 * beta * d));
                trackRe[i] = g.Real;
                trackIm[i] = g.Imaginary;
            }

            // RFA-10 (RF audit): the trace may not extend past the physical end of the
            // line — showing a 1.5λ wave on a 0.1λ line plots loss and standing-wave
            // structure that does not exist. Draw exactly the implemented line.
            double swSpan = lengthMeters;
            int swPts = 240;
            var distZ = new double[swPts];
            var vWave = new double[swPts];
            var iWave = new double[swPts];
            for (int i = 0; i < swPts; i++)
            {
                double d = swSpan * i / (swPts - 1);
                Complex g = gammaL * Complex.Exp(new Complex(-2.0 * alphaNp * d, -2.0 * beta * d));
                distZ[i] = d / lambda; // in wavelengths from load
                vWave[i] = (Complex.One + g).Magnitude;
                // |I(d)| = |1 - Gamma(d)| / Z0 (amperes per volt of incident wave). The
                // old expression divided by Z0 and then multiplied by 50, so the trace
                // silently assumed a 50-ohm system whatever Z0 the user entered.
                iWave[i] = (Complex.One - g).Magnitude / z0;
            }

            // |Gamma|^2 is the reflected share of the incident wave; the share that the
            // load absorbs is 1 - |Gamma|^2 on a lossless line. Label them separately:
            // the old readout called the difference "Transmitted", which reads as the
            // power forwarded past the load.
            double refPct = 100.0 * gMag * gMag;
            double absorbedPct = activeLoad ? double.NaN : (100.0 - refPct);
            double elecDeg = (lengthMeters / lambda) * 360.0;

            // Hammerstad-Jensen microstrip synthesis on standard FR-4 (er=4.4, h=1.6 mm)
            const double er = 4.4;
            const double hMm = 1.6;
            double aH = (z0 / 60.0) * Math.Sqrt((er + 1.0) * 0.5) + ((er - 1.0) / (er + 1.0)) * (0.23 + 0.11 / er);
            double wOverH;
            if (aH > 1.52)
            {
                wOverH = (8.0 * Math.Exp(aH)) / Math.Max(1e-6, Math.Exp(2.0 * aH) - 2.0);
            }
            else
            {
                double bH = (377.0 * Math.PI) / (2.0 * z0 * Math.Sqrt(er));
                wOverH = (2.0 / Math.PI) * (bH - 1.0 - Math.Log(Math.Max(1e-6, 2.0 * bH - 1.0))
                    + ((er - 1.0) / (2.0 * er)) * (Math.Log(Math.Max(1e-6, bH - 1.0)) + 0.39 - 0.61 / er));
            }
            wOverH = Math.Max(0.05, Math.Min(20.0, wOverH));
            double epsEff = (er + 1.0) * 0.5 + (er - 1.0) * 0.5 / Math.Sqrt(1.0 + 12.0 / wOverH);
            double ustripWidthMm = wOverH * hMm;
            // Copper skin depth (rho = 1.68e-8 ohm*m, mu0 = 4*pi*1e-7)
            double skinDepthUm = Math.Sqrt(1.68e-8 / (Math.PI * freqHz * 4.0 * Math.PI * 1e-7)) * 1e6;

            string rlTxt = double.IsPositiveInfinity(rlDb) ? "∞ (matched)" : rlDb.ToString("F2", CultureInfo.InvariantCulture);
            string mlTxt = double.IsNaN(mlDb) ? "n/a (active load)"
                : (double.IsPositiveInfinity(mlDb) ? "∞ (open)" : mlDb.ToString("F3", CultureInfo.InvariantCulture));
            string summary = string.Format(CultureInfo.InvariantCulture,
                "{0}λ = {1:F4} m | Electrical Len = {2:F1}° ({3:F3} λ)\r\n" +
                "Γ_load = {4:F4} ∠ {5:F1}° | VSWR = {6:F3}:1 | RL = {7} dB | Mismatch Loss = {8} dB\r\n" +
                "Reflected = {9:F2}% of incident | Load-absorbed = {10:F2}% (lossless line)\r\n" +
                "Z_in(l) = {11:F2} {12} j{13:F2} Ω\r\n" +
                "FR-4 Microstrip (1.6mm, εr=4.4): W = {14:F2} mm (ε_eff={15:F2}) | Cu Skin Depth δ = {16:F2} µm",
                activeLoad ? "[ACTIVE / NEGATIVE-R LOAD: |Γ|>1] " : "",
                lambda, elecDeg, lengthMeters / lambda,
                gammaL.Magnitude, gammaL.Phase * 180.0 / Math.PI,
                vswr, rlTxt, mlTxt, refPct, absorbedPct,
                zIn.Real, zIn.Imaginary >= 0 ? "+" : "-", Math.Abs(zIn.Imaginary),
                ustripWidthMm, epsEff, skinDepthUm);

            return new TransmissionLineResult
            {
                GammaLoad = gammaL,
                GammaIn = gammaIn,
                ZIn = zIn,
                Vswr = vswr,
                ReturnLossDb = rlDb,
                MismatchLossDb = mlDb,
                ReflectedPowerPct = refPct,
                TransmittedPowerPct = absorbedPct,
                ElectricalLengthDeg = elecDeg,
                WavelengthMeters = lambda,
                MicrostripWidthMm = ustripWidthMm,
                MicrostripEpsEff = epsEff,
                SkinDepthUm = skinDepthUm,
                SmithTrackRe = trackRe,
                SmithTrackIm = trackIm,
                DistZ = distZ,
                StandingV = vWave,
                StandingI = iWave,
                VoltageWave = vWave,
                CurrentWave = iWave,
                Summary = summary
            };
        }

        // ==============================================================
        // 2. DIPLOMA / BSc: IMPEDANCE MATCHING STUDIO
        // ==============================================================
        public static ImpedanceMatchResult DesignImpedanceMatch(
            int modeIndex, double z0, double rLoad, double xLoad, double freqHz)
        {
            // modeIndex: 0 = L-Section Lumped LC, 1 = Shunt Stub, 2 = Quarter-Wave λ/4
            if (!(z0 > 0.0)) z0 = 50.0;
            if (!(rLoad > 0.01)) rLoad = 1.0;
            if (!(freqHz > 0.0)) freqHz = 1.0e9;

            double w0 = 2.0 * Math.PI * freqHz;
            var res = new ImpedanceMatchResult
            {
                DesignFreqHz = freqHz,
                Z0Ohms = z0,
                LoadROhms = rLoad,
                LoadXOhms = xLoad
            };

            double xSerAtF0 = 0, bShAtF0 = 0, stubD = 0, stubL = 0, qwZt = 0, qwXComp = 0, qVal = 0;
            bool shuntAtLoad = false;

            if (modeIndex == 0)
            {
                res.TopologyName = "L-Section Lumped Match";
                double gL = rLoad / (rLoad * rLoad + xLoad * xLoad);
                double bL = -xLoad / (rLoad * rLoad + xLoad * xLoad);
                if (1.0 / Math.Max(1e-12, gL) >= z0)
                {
                    shuntAtLoad = true;
                    // Real(1 / (gL + j*(bL + B))) = z0 -> bTot = ±sqrt(gL/z0 - gL^2)
                    double q = Math.Sqrt(Math.Max(0.0, (1.0 / (gL * z0)) - 1.0));
                    qVal = q;
                    double bTot = gL * q;
                    double b1 = bTot - bL;
                    double x1 = bTot / (gL * gL + bTot * bTot); // = +q * z0
                    bShAtF0 = b1;
                    xSerAtF0 = x1;
                    res.Solution1Desc = string.Format(CultureInfo.InvariantCulture,
                        "Branch 1 (Shunt at load): {0} + {1} (Q={2:F2})",
                        FormatReactiveShunt(b1, w0), FormatReactiveSeries(x1, w0), q);
                    double b2 = -bTot - bL;
                    double x2 = -x1;
                    res.Solution2Desc = string.Format(CultureInfo.InvariantCulture,
                        "Branch 2 (Shunt at load): {0} + {1}",
                        FormatReactiveShunt(b2, w0), FormatReactiveSeries(x2, w0));
                }
                else
                {
                    shuntAtLoad = false;
                    // Re(zL + j*X) = rLoad <= z0 -> series X then shunt B
                    double q = Math.Sqrt(Math.Max(0.0, (z0 / rLoad) - 1.0));
                    qVal = q;
                    double x1 = q * rLoad - xLoad;
                    double b1 = q / z0;
                    xSerAtF0 = x1;
                    bShAtF0 = b1;
                    res.Solution1Desc = string.Format(CultureInfo.InvariantCulture,
                        "Branch 1 (Series at load): {0} + {1} (Q={2:F2})",
                        FormatReactiveSeries(x1, w0), FormatReactiveShunt(b1, w0), q);
                    double x2 = -q * rLoad - xLoad;
                    double b2 = -q / z0;
                    res.Solution2Desc = string.Format(CultureInfo.InvariantCulture,
                        "Branch 2 (Series at load): {0} + {1}",
                        FormatReactiveSeries(x2, w0), FormatReactiveShunt(b2, w0));
                }
            }
            else if (modeIndex == 1)
            {
                res.TopologyName = "Single Shunt Stub (Short / Open)";
                Complex zL = new Complex(rLoad, xLoad);
                Complex gL = (zL - z0) / (zL + z0);
                // Scan d/lambda in [0, 0.5) where Re(y_in(d)) == 1
                double bestD1 = 0.0, bestB1 = 0.0, bestErr = 1e9;
                for (int k = 0; k < 2000; k++)
                {
                    double dLam = 0.5 * k / 2000.0;
                    Complex g = gL * Complex.FromPolarCoordinates(1.0, -4.0 * Math.PI * dLam);
                    Complex yNorm = (Complex.One - g) / (Complex.One + g);
                    double err = Math.Abs(yNorm.Real - 1.0);
                    if (err < bestErr) { bestErr = err; bestD1 = dLam; bestB1 = yNorm.Imaginary; }
                }
                // Short stub susceptance bStub = -cot(2*pi*l) -> cancel +bestB1 requires cot(2*pi*l) = +bestB1
                double lShort = Math.Atan(1.0 / Math.Max(1e-6, Math.Abs(bestB1))) / (2.0 * Math.PI);
                if (bestB1 < 0.0) lShort = 0.5 - lShort;
                double lOpen = (lShort + 0.25) % 0.5;
                res.Solution1Desc = string.Format(CultureInfo.InvariantCulture,
                    "Shorted Shunt Stub: d = {0:F4} λ, l_stub = {1:F4} λ (y = 1 {2} j{3:F3})",
                    bestD1, lShort, bestB1 >= 0 ? "+" : "-", Math.Abs(bestB1));
                res.Solution2Desc = string.Format(CultureInfo.InvariantCulture,
                    "Open Shunt Stub:    d = {0:F4} λ, l_stub = {1:F4} λ",
                    bestD1, lOpen);
                qVal = Math.Abs(bestB1);
                stubD = bestD1;
                stubL = lShort;
            }
            else
            {
                res.TopologyName = "Quarter-Wave Transformer (λ/4)";
                // w0 already defined at method entry (2π·f0) — reuse outer w0
                double xComp = -xLoad; // cancel load reactance with series element
                double zT = Math.Sqrt(z0 * Math.Max(1.0, rLoad));
                res.Solution1Desc = string.Format(CultureInfo.InvariantCulture,
                    "{0} + λ/4 Section: Z_T = √(Z0·R) = {1:F2} Ω, length = 0.250 λ", FormatReactiveSeries(xComp, w0), zT);
                res.Solution2Desc = string.Format(CultureInfo.InvariantCulture,
                    "2-Section Binomial: Z1 = {0:F2} Ω, Z2 = {1:F2} Ω",
                    Math.Pow(z0, 0.75) * Math.Pow(Math.Max(1.0,rLoad), 0.25),
                    Math.Pow(z0, 0.25) * Math.Pow(Math.Max(1.0,rLoad), 0.75));
                qwZt = zT;
                // store compensation for sweep
                qVal = Math.Abs(rLoad - z0) / (2.0 * Math.Sqrt(z0 * Math.Max(1.0,rLoad)));
                // stash xComp in bShAtF0 temporarily to carry to sweep (reuse field)
                qwXComp = xComp;
            }

            // Frequency sweep 0.1*f0 .. 3.0*f0 (f0 sits at i where 0.1 + 2.9*i/(pts-1) == 1; pts = 401 → i ≈ 124)
            int pts = 401;
            res.SweepFreqHz = new double[pts];
            res.S11Db = new double[pts];
            res.S21Db = new double[pts];
            for (int i = 0; i < pts; i++)
            {
                double f = freqHz * (0.1 + 2.9 * i / (pts - 1));
                double fr = f / freqHz;
                res.SweepFreqHz[i] = f;
                Complex zLoadF = new Complex(rLoad, xLoad * (xLoad >= 0 ? fr : 1.0 / fr));
                Complex zIn;

                if (modeIndex == 0)
                {
                    double bF = bShAtF0 >= 0 ? bShAtF0 * fr : bShAtF0 / fr;
                    double xF = xSerAtF0 >= 0 ? xSerAtF0 * fr : xSerAtF0 / fr;
                    if (shuntAtLoad)
                    {
                        Complex yL = Complex.One / zLoadF + new Complex(0.0, bF);
                        zIn = Complex.One / yL + new Complex(0.0, xF);
                    }
                    else
                    {
                        Complex z1 = zLoadF + new Complex(0.0, xF);
                        Complex yIn = Complex.One / z1 + new Complex(0.0, bF);
                        zIn = Complex.One / yIn;
                    }
                }
                else if (modeIndex == 1)
                {
                    double thetaD = 2.0 * Math.PI * stubD * fr;
                    double thetaS = 2.0 * Math.PI * stubL * fr;
                    Complex gL = (zLoadF - z0) / (zLoadF + z0);
                    Complex gD = gL * Complex.FromPolarCoordinates(1.0, -2.0 * thetaD);
                    Complex yLine = (Complex.One - gD) / (z0 * (Complex.One + gD));
                    double tanS = Math.Tan(thetaS);
                    double bStub = Math.Abs(tanS) < 1e-6 ? 1e6 : -1.0 / (z0 * tanS);
                    Complex yTot = yLine + new Complex(0.0, bStub);
                    zIn = Complex.One / yTot;
                }
                else
                {
                    double zT = qwZt;
                    double xCompF = qwXComp >= 0 ? qwXComp * fr : qwXComp / fr;
                    Complex zComp = zLoadF + new Complex(0.0, xCompF);
                    double theta = 0.5 * Math.PI * fr;
                    double tanT = Math.Tan(theta);
                    if (Math.Abs(Math.Cos(theta)) < 1e-4) zIn = new Complex(zT * zT, 0.0) / zComp;
                    else zIn = zT * (zComp + new Complex(0.0, zT * tanT)) / (new Complex(zT, 0.0) + new Complex(0.0, tanT) * zComp);
                }

                Complex gamma = (zIn - z0) / (zIn + z0);
                double gMag = Math.Min(0.999999, gamma.Magnitude);
                double s11 = 20.0 * Math.Log10(Math.Max(1e-6, gMag));
                double s21 = 10.0 * Math.Log10(Math.Max(1e-8, 1.0 - gMag * gMag));
                res.S11Db[i] = s11;
                res.S21Db[i] = s21;
            }

            // Smith chart trajectory from load to origin along constant-r / constant-g matching arc
            int trajPts = 48;
            res.SmithTrajectoryRe = new double[trajPts];
            res.SmithTrajectoryIm = new double[trajPts];
            Complex zNorm = new Complex(Math.Max(1e-3, rLoad / z0), xLoad / z0);
            Complex yMid = new Complex(1.0, zNorm.Imaginary >= 0.0 ? -Math.Sqrt(Math.Max(0.0, 1.0 / Math.Max(0.05, zNorm.Real) - 1.0)) : Math.Sqrt(Math.Max(0.0, 1.0 / Math.Max(0.05, zNorm.Real) - 1.0)));
            Complex gMid = zNorm.Real >= 1.0
                ? (new Complex(1.0, 0.0) - yMid) / (new Complex(1.0, 0.0) + yMid)
                : (new Complex(1.0, -Math.Sqrt(Math.Max(0.0, 1.0 / Math.Max(0.05, zNorm.Real) - 1.0))) - Complex.One)
                  / (new Complex(1.0, -Math.Sqrt(Math.Max(0.0, 1.0 / Math.Max(0.05, zNorm.Real) - 1.0))) + Complex.One);
            Complex gStart = (new Complex(rLoad, xLoad) - z0) / (new Complex(rLoad, xLoad) + z0);
            int half = trajPts / 2;
            for (int i = 0; i < trajPts; i++)
            {
                if (i <= half)
                {
                    double u = (double)i / Math.Max(1, half);
                    Complex gPt = gStart + (gMid - gStart) * u;
                    res.SmithTrajectoryRe[i] = gPt.Real;
                    res.SmithTrajectoryIm[i] = gPt.Imaginary;
                }
                else
                {
                    double u = (double)(i - half) / Math.Max(1, trajPts - 1 - half);
                    Complex gPt = gMid * (1.0 - u);
                    res.SmithTrajectoryRe[i] = gPt.Real;
                    res.SmithTrajectoryIm[i] = gPt.Imaginary;
                }
            }

            // RFA-09 (RF audit): bandwidth is the width of contiguous runs below -10 dB,
            // not a raw point count — a single isolated point is not a band, and disjoint
            // matched regions are published as the widest band (with band count and total
            // alongside), never summed into one fictitious figure.
            double dfStep = (2.0 * freqHz) / (pts - 1);
            var runWidthsHz = new List<double>();
            int ri = 0;
            while (ri < pts)
            {
                if (res.S11Db[ri] > -10.0) { ri++; continue; }
                int a = ri;
                while (ri < pts && res.S11Db[ri] <= -10.0) ri++;
                int b = ri - 1;
                if (b > a) runWidthsHz.Add((b - a) * dfStep);
            }
            runWidthsHz.Sort();
            double bwTotalHz = 0.0;
            for (int bi = 0; bi < runWidthsHz.Count; bi++) bwTotalHz += runWidthsHz[bi];
            res.Bandwidth10DbMhz = (runWidthsHz.Count > 0 ? runWidthsHz[runWidthsHz.Count - 1] : 0.0) / 1e6;
            string bwNote = runWidthsHz.Count > 1
                ? string.Format(CultureInfo.InvariantCulture,
                    "widest of {0} bands, total {1:F2} MHz", runWidthsHz.Count, bwTotalHz / 1e6)
                : (runWidthsHz.Count == 1 ? "" : "no contiguous matched region");
            res.Summary = res.TopologyName + " @ " + FormatEng(freqHz, "Hz") + "\r\n"
                + res.Solution1Desc + "\r\n" + res.Solution2Desc + "\r\n"
                + string.Format(CultureInfo.InvariantCulture, "-10 dB Return-Loss BW ≈ {0:F2} MHz (Q ≈ {1:F2})", res.Bandwidth10DbMhz, qVal)
                + (bwNote.Length > 0 ? " — " + bwNote : "");
            return res;
        }

        // ==============================================================
        // 3. BSc / MSc: 2-PORT ROLLETT STABILITY & MAG/MSG
        // ==============================================================
        public static TwoPortStabilityResult AnalyzeTwoPortStability(SParameterSet s)
        {
            if (s == null || s.Ports < 2 || s.FreqHz == null || s.FreqHz.Length == 0)
                throw new ArgumentException("A 2-port SParameterSet is required.");

            int nf = s.FreqHz.Length;
            var res = new TwoPortStabilityResult
            {
                FreqHz = (double[])s.FreqHz.Clone(),
                RollettK = new double[nf],
                Mu1 = new double[nf],
                Mu2 = new double[nf],
                DeltaMag = new double[nf],
                MaxGainDb = new double[nf],
                UnconditionallyStable = new bool[nf]
            };

            int uncondCount = 0;
            double minK = double.PositiveInfinity;
            double minMu1 = double.PositiveInfinity;
            double peakMag = double.NegativeInfinity;

            for (int f = 0; f < nf; f++)
            {
                Complex s11 = s.S[f, 0, 0];
                Complex s12 = s.S[f, 0, 1];
                Complex s21 = s.S[f, 1, 0];
                Complex s22 = s.S[f, 1, 1];
                Complex delta = s11 * s22 - s12 * s21;
                double dMag = delta.Magnitude;
                double s11m = s11.Magnitude;
                double s22m = s22.Magnitude;
                double prod = (s12 * s21).Magnitude;

                double k = prod > 1e-12
                    ? (1.0 - s11m * s11m - s22m * s22m + dMag * dMag) / (2.0 * prod)
                    : 999.0;
                double mu1 = (1.0 - s11m * s11m) / Math.Max(1e-9, (s22 - delta * Complex.Conjugate(s11)).Magnitude + prod);
                double mu2 = (1.0 - s22m * s22m) / Math.Max(1e-9, (s11 - delta * Complex.Conjugate(s22)).Magnitude + prod);
                bool stable = (mu1 > 1.0 && mu2 > 1.0) || (k > 1.0 && dMag < 1.0);
                if (stable) uncondCount++;
                if (k < minK) minK = k;
                if (mu1 < minMu1) minMu1 = mu1;

                double s21m = s21.Magnitude;
                double s12m = s12.Magnitude;
                double gainLin;
                if (s12m < 1e-12)
                {
                    gainLin = s21m * s21m / Math.Max(1e-6, (1.0 - s11m * s11m) * (1.0 - s22m * s22m));
                }
                else if (k >= 1.0)
                {
                    gainLin = (s21m / s12m) * (k - Math.Sqrt(Math.Max(0.0, k * k - 1.0)));
                }
                else
                {
                    gainLin = s21m / s12m; // MSG when K < 1
                }
                double gainDb = 10.0 * Math.Log10(Math.Max(1e-9, gainLin));
                if (gainDb > peakMag) peakMag = gainDb;

                // RFA-11 (RF audit): the reported K / mu1 / mu2 are the computed values,
                // never a chart-axis clamp. A consumer that wants a display clamp must
                // clamp its own axis.
                res.RollettK[f] = k;
                res.Mu1[f] = mu1;
                res.Mu2[f] = mu2;
                res.DeltaMag[f] = dMag;
                res.MaxGainDb[f] = gainDb;
                res.UnconditionallyStable[f] = stable;
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "IEEE Stability: {0}/{1} bins unconditionally stable (μ1>1 & K>1) | Min K={2:F3}, Min μ1={3:F3} | Peak MAG/MSG={4:F2} dB",
                uncondCount, nf, minK, minMu1, peakMag);
            return res;
        }

        // ==============================================================
        // 4. BSc / MSc: LINK BUDGET & CASCADED NONLINEAR RF CHAIN
        // ==============================================================
        public static LinkBudgetResult AnalyzeLinkAndCascade(
            double ptxDbm, double gtxDbi, double grxDbi, double freqHz,
            double distanceKm, double bwHz, double tempK, double rainMarginDb,
            RfPropagationModel model, double antHeightTxM, double antHeightRxM, double pathExpN,
            RfStageSpec[] stages)
        {
            if (!(freqHz > 0.0)) freqHz = 2.4e9;
            if (!(distanceKm > 0.001)) distanceKm = 1.0;
            if (!(bwHz > 1.0)) bwHz = 1.0e6;
            if (!(tempK > 1.0)) tempK = 290.0;

            double lambda = SpeedOfLight / freqHz;
            double dM = distanceKm * 1000.0;
            double plDb = ComputePathLossDb(model, dM, lambda, antHeightTxM, antHeightRxM, pathExpN) + Math.Max(0.0, rainMarginDb);
            double prxDbm = ptxDbm + gtxDbi + grxDbi - plDb;

            // Cascaded Friis Noise Figure + Cascaded OIP3 (reciprocal-sum law: 1/OIP3_tot = sum 1/(tailGain * OIP3_i))
            double gTotLin = 1.0;
            double fTot = 1.0;
            double invOip3 = 0.0;
            if (stages != null && stages.Length > 0)
            {
                double cumGain = 1.0;
                for (int i = 0; i < stages.Length; i++)
                {
                    double gi = Math.Pow(10.0, stages[i].GainDb / 10.0);
                    double fi = Math.Pow(10.0, stages[i].NoiseFigureDb / 10.0);
                    if (i == 0) fTot = fi;
                    else fTot += (fi - 1.0) / Math.Max(1e-12, cumGain);
                    cumGain *= gi;
                }
                gTotLin = cumGain;

                double tailGain = 1.0;
                for (int i = stages.Length - 1; i >= 0; i--)
                {
                    double gi = Math.Pow(10.0, stages[i].GainDb / 10.0);
                    double oip3Mw = Math.Pow(10.0, stages[i].Oip3Dbm / 10.0);
                    invOip3 += 1.0 / Math.Max(1e-12, tailGain * oip3Mw);
                    tailGain *= gi;
                }
            }
            double cascGainDb = 10.0 * Math.Log10(Math.Max(1e-12, gTotLin));
            double cascNfDb = 10.0 * Math.Log10(Math.Max(1.0, fTot));
            double cascOip3Dbm = invOip3 > 1e-24 ? 10.0 * Math.Log10(1.0 / invOip3) : 60.0;
            double cascIip3Dbm = cascOip3Dbm - cascGainDb;
            double cascP1DbOut = cascOip3Dbm - 9.6;

            // Thermal noise floor kTB (dBm)
            double kB = 1.380649e-23;
            double noiseFloorDbm = 10.0 * Math.Log10(kB * tempK * bwHz * 1000.0);
            double mdsDbm = noiseFloorDbm + cascNfDb + 3.0; // SNR=3 dB MDS convention
            double sfdrDb = (2.0 / 3.0) * (cascIip3Dbm - (noiseFloorDbm + cascNfDb));
            double snrDb = prxDbm - (noiseFloorDbm + cascNfDb);

            // Distance sweep
            int dPts = 100;
            var distArr = new double[dPts];
            var rxArr = new double[dPts];
            var snrArr = new double[dPts];
            double dMax = Math.Max(distanceKm * 3.0, 2.0);
            for (int i = 0; i < dPts; i++)
            {
                double dk = Math.Max(0.05, dMax * (i + 1) / dPts);
                double pl = ComputePathLossDb(model, dk * 1000.0, lambda, antHeightTxM, antHeightRxM, pathExpN) + Math.Max(0.0, rainMarginDb);
                double rx = ptxDbm + gtxDbi + grxDbi - pl;
                distArr[i] = dk;
                rxArr[i] = rx;
                snrArr[i] = rx - (noiseFloorDbm + cascNfDb);
            }

            // Two-tone Pin vs Pout / IM3 sweep
            int pPts = 80;
            var pinArr = new double[pPts];
            var fundArr = new double[pPts];
            var im3Arr = new double[pPts];
            bool im3CrossingSeen = false;
            double ip3CrossPinDbm = double.NaN;
            for (int i = 0; i < pPts; i++)
            {
                double pin = -80.0 + 90.0 * i / (pPts - 1);
                double linOut = pin + cascGainDb;
                // Soft compression above P1dB
                double comp = linOut > cascP1DbOut - 4.0
                    ? Math.Log(1.0 + Math.Exp((linOut - cascP1DbOut) * 0.5)) * 1.4 : 0.0;
                double pout = linOut - comp;
                double im3 = 3.0 * (pin + cascGainDb) - 2.0 * cascOip3Dbm;
                pinArr[i] = pin;
                fundArr[i] = pout;
                // RFA-12 (RF audit): the cubic two-tone extrapolation is only valid while
                // IM3 stays below compression. Beyond the crossing the formula is not a
                // measurement; printing Math.Min(pout + 2, im3) invented a constant 2 dB
                // gap that nothing computed. Emit NaN (the chart breaks the line there)
                // and record the crossing once instead.
                if (im3 < pout)
                {
                    im3Arr[i] = im3;
                }
                else
                {
                    im3Arr[i] = double.NaN;
                    if (!im3CrossingSeen)
                    {
                        im3CrossingSeen = true;
                        ip3CrossPinDbm = pin;
                    }
                }
            }

            double fresnelR1 = 0.5 * Math.Sqrt(lambda * Math.Max(1.0, distanceKm * 1000.0));
            double linkMarginDb = prxDbm - mdsDbm;

            string summary = string.Format(CultureInfo.InvariantCulture,
                "Path Loss ({0}): {1:F2} dB | Prx = {2:F2} dBm | Thermal kTB = {3:F2} dBm\r\n" +
                "RX SNR = {4:F2} dB | Link Margin (vs MDS) = {12:F2} dB | 1st Fresnel R = {13:F2} m\r\n" +
                "Cascaded Gain = {5:F2} dB | Cascaded NF = {6:F2} dB | IIP3 = {7:F2} dBm | OIP3 = {8:F2} dBm | P1dB ≈ {9:F2} dBm\r\n" +
                "MDS (3dB) = {10:F2} dBm | SFDR = {11:F2} dB{14}",
                model, plDb, prxDbm, noiseFloorDbm, snrDb,
                cascGainDb, cascNfDb, cascIip3Dbm, cascOip3Dbm, cascP1DbOut, mdsDbm, sfdrDb,
                linkMarginDb, fresnelR1,
                double.IsNaN(ip3CrossPinDbm)
                    ? ""
                    : string.Format(CultureInfo.InvariantCulture,
                        " | IM3 extrapolation stops at Pin = {0:F1} dBm (linear law crosses compression there)", ip3CrossPinDbm));

            return new LinkBudgetResult
            {
                PathLossDb = plDb,
                ReceivedPowerDbm = prxDbm,
                NoiseFloorDbm = noiseFloorDbm,
                SnrDb = snrDb,
                CascadeGainDb = cascGainDb,
                CascadeNfDb = cascNfDb,
                CascadeOip3Dbm = cascOip3Dbm,
                CascadeIip3Dbm = cascIip3Dbm,
                CascadeP1DbOutDbm = cascP1DbOut,
                MdsDbm = mdsDbm,
                SfdrDb = sfdrDb,
                DistKm = distArr,
                RxDbmVsDist = rxArr,
                SnrVsDist = snrArr,
                PinSweepDbm = pinArr,
                PoutFundDbm = fundArr,
                PoutIm3Dbm = im3Arr,
                Ip3CrossPinDbm = ip3CrossPinDbm,
                Summary = summary
            };
        }

        private static double ComputePathLossDb(RfPropagationModel model, double dM, double lambda,
            double ht, double hr, double pathExpN)
        {
            double fspl = 20.0 * Math.Log10(Math.Max(1.0, 4.0 * Math.PI * dM / lambda));
            if (model == RfPropagationModel.FriisFreeSpace) return fspl;
            if (model == RfPropagationModel.TwoRayGround)
            {
                double dc = 4.0 * Math.Max(0.5, ht) * Math.Max(0.5, hr) / lambda;
                if (dM <= dc) return fspl;
                double twoRay = 40.0 * Math.Log10(dM) - 20.0 * Math.Log10(Math.Max(0.5, ht) * Math.Max(0.5, hr));
                return Math.Max(fspl, twoRay);
            }
            // Log-distance shadowing with d0 = 1 m
            double pl0 = 20.0 * Math.Log10(Math.Max(1.0, 4.0 * Math.PI / lambda));
            return pl0 + 10.0 * Math.Max(0.5, pathExpN) * Math.Log10(Math.Max(1.0, dM));
        }

        // ==============================================================
        // 5. MSc / PhD: RF IQ MODULATION + PA + FADING + OBW/ACPR
        // ==============================================================
        public static RfIqChainResult SimulateRfIqChain(
            int schemeIndex, int numSymbols, double symbolRateHz,
            double snrDb, double cfoHz, double phaseNoiseDegRms,
            double iqGainImbDb, double iqPhaseImbDeg, double paBackoffDb,
            bool rayleighFading, int seed = 1337)
        {
            // schemeIndex: 0=QPSK(4), 1=16-QAM, 2=64-QAM, 3=8-PSK, 4=16-APSK, 5=32-APSK
            if (numSymbols < 64) numSymbols = 64;
            if (numSymbols > 4096) numSymbols = 4096;
            if (!(symbolRateHz > 100.0)) symbolRateHz = 1.0e6;

            double[] idealI, idealQ;
            int[] idealLabels;
            string modLabel;
            int order;
            bool isPsk = false, isApsk = false;

            switch (schemeIndex)
            {
                case 1: order = 16; modLabel = "16-QAM"; idealI = ModulationMath.IdealI(16); idealQ = ModulationMath.IdealQ(16); idealLabels = ModulationMath.IdealLabels(16); break;
                case 2: order = 64; modLabel = "64-QAM"; idealI = ModulationMath.IdealI(64); idealQ = ModulationMath.IdealQ(64); idealLabels = ModulationMath.IdealLabels(64); break;
                case 3: order = 8; isPsk = true; modLabel = "8-PSK"; PskApskMath.IdealPsk(8, out idealI, out idealQ, out idealLabels); break;
                case 4: order = 16; isApsk = true; modLabel = "16-APSK"; PskApskMath.IdealApsk(16, new[] { 2.85 }, out idealI, out idealQ, out idealLabels); break;
                case 5: order = 32; isApsk = true; modLabel = "32-APSK"; PskApskMath.IdealApsk(32, new[] { 2.84, 5.27 }, out idealI, out idealQ, out idealLabels); break;
                default: order = 4; modLabel = "QPSK"; idealI = ModulationMath.IdealI(4); idealQ = ModulationMath.IdealQ(4); idealLabels = ModulationMath.IdealLabels(4); break;
            }

            var rng = new Random(seed);
            var txIdx = new int[numSymbols];
            var refLabels = new int[numSymbols];
            var txI = new double[numSymbols];
            var txQ = new double[numSymbols];

            for (int k = 0; k < numSymbols; k++)
            {
                int idx = rng.Next(order);
                txIdx[k] = idx;
                refLabels[k] = idealLabels[idx];
                txI[k] = idealI[idx];
                txQ[k] = idealQ[idx];
            }

            // Upsample x8 + Gaussian/RRC-like pulse shaping for realistic RF spectrum & ACPR
            int sps = 8;
            int bbLen = numSymbols * sps;
            var bbI = new double[bbLen];
            var bbQ = new double[bbLen];
            for (int k = 0; k < numSymbols; k++)
            {
                bbI[k * sps] = txI[k] * sps;
                bbQ[k * sps] = txQ[k] * sps;
            }
            double[] rrc = BuildRrcKernel(sps, 4, 0.35);
            double[] shapedI = ConvolveSame(bbI, rrc);
            double[] shapedQ = ConvolveSame(bbQ, rrc);

            // Nonlinear Saleh PA model (AM/AM & AM/PM) driven by backoff
            double driveGain = Math.Pow(10.0, -paBackoffDb / 20.0) * 1.4;
            double alphaA = 2.1587, betaA = 1.1517;
            double alphaPhi = 4.0033, betaPhi = 9.1040;
            for (int n = 0; n < bbLen; n++)
            {
                double xI = shapedI[n] * driveGain;
                double xQ = shapedQ[n] * driveGain;
                double r = Math.Sqrt(xI * xI + xQ * xQ);
                if (r > 1e-12)
                {
                    double am = (alphaA * r) / (1.0 + betaA * r * r);
                    double pm = (alphaPhi * r * r) / (1.0 + betaPhi * r * r);
                    double th = Math.Atan2(xQ, xI) + pm;
                    double normScale = am / (r * driveGain);
                    shapedI[n] = (r * Math.Cos(th)) * (normScale / Math.Max(1e-6, alphaA * 0.5));
                    shapedQ[n] = (r * Math.Sin(th)) * (normScale / Math.Max(1e-6, alphaA * 0.5));
                }
            }

            // Normalize baseband RMS back to 1.0 before channel impairments
            double pwrSum = 0.0;
            for (int n = 0; n < bbLen; n++) pwrSum += shapedI[n] * shapedI[n] + shapedQ[n] * shapedQ[n];
            double normF = Math.Sqrt((pwrSum / bbLen) + 1e-18);
            for (int n = 0; n < bbLen; n++) { shapedI[n] /= normF; shapedQ[n] /= normF; }

            // Receive matched filter (RRC * RRC = RC, Nyquist) before decimation
            double[] mfI = ConvolveSame(shapedI, rrc);
            double[] mfQ = ConvolveSame(shapedQ, rrc);
            // Normalize power at symbol instants (exclude 4+4 filter transients)
            double p = 0.0; int mfFirst = 4, mfLast = numSymbols - 4;
            for (int k = mfFirst; k < mfLast; k++) p += mfI[k * sps] * mfI[k * sps] + mfQ[k * sps] * mfQ[k * sps];
            double scale = Math.Sqrt(Math.Max(1, mfLast - mfFirst) / Math.Max(1e-18, p));

            // Channel impairments at symbol rate (Matched filter sampling)
            var rxI = new double[numSymbols];
            var rxQ = new double[numSymbols];
            double gImb = Math.Pow(10.0, iqGainImbDb / 20.0);
            double phiImb = iqPhaseImbDeg * Math.PI / 180.0;
            double pnRad = phaseNoiseDegRms * Math.PI / 180.0;
            double noiseSigma = Math.Pow(10.0, -snrDb / 20.0) / Math.Sqrt(2.0);
            var cfoComplex = new Complex[numSymbols];

            Complex fadeH = Complex.One;
            const double riceNorm = 0.99498743710662; // sqrt(0.7^2 + 0.5^2 + 0.5^2) -> unit mean fading power E[|h|^2]=1
            for (int k = 0; k < numSymbols; k++)
            {
                double sI = mfI[k * sps] * scale;
                double sQ = mfQ[k * sps] * scale;

                // Flat slow Rayleigh/Rician block fading (complex amplitude + phase preserved)
                if (rayleighFading && (k % 32 == 0))
                {
                    double h1 = (NextGaussian(rng) * 0.5 + 0.7) / riceNorm;
                    double h2 = (NextGaussian(rng) * 0.5) / riceNorm;
                    fadeH = new Complex(h1, h2);
                }
                double cfoPhi = 2.0 * Math.PI * cfoHz * (k / symbolRateHz);
                double pn = NextGaussian(rng) * pnRad;
                double rot = cfoPhi + pn;

                Complex sRot = new Complex(sI * Math.Cos(rot) - sQ * Math.Sin(rot), sI * Math.Sin(rot) + sQ * Math.Cos(rot));
                Complex faded = sRot * fadeH;
                double rI = faded.Real;
                double rQ = faded.Imaginary;

                // IQ imbalance
                double imbI = rI * gImb;
                double imbQ = rQ * Math.Cos(phiImb) + rI * Math.Sin(phiImb);

                rxI[k] = imbI + NextGaussian(rng) * noiseSigma;
                rxQ[k] = imbQ + NextGaussian(rng) * noiseSigma;
                cfoComplex[k] = new Complex(rxI[k], rxQ[k]);
            }

            // FIX RF-84: constellations now scatter points not polyline
            // FIX RF-80: constellation noise scaling now 1.0 not √2 vs EVM
            // Pilot-aided CFO estimate (data-aided, works for QAM/APSK): yk = rx * conj(tx) ~ exp(j2πcfo k/Rs)
            // RF-49 fix. The readout used to be the blind M-th-power
            // differential estimator, which is only valid for QPSK: on 16-QAM at
            // a true 0 Hz it printed -4237.8 Hz, and -21521 Hz on 64-QAM. The
            // engine now estimates data-aided (rx * conj(tx)), which does not care
            // which constellation produced the symbols.
            //
            // The remaining bias is the RRC truncation, and it is now measured
            // rather than hidden: the filter spans 4 symbols and the estimator
            // was including the ramp-in and ramp-out of both matched filters,
            // where the pulse has not yet built up and the residual ISI is
            // largest. Those transients are excluded exactly as the power
            // normalisation already excludes them. On a noise-free 16-QAM stream
            // at 1 MHz this takes the bias from 92.6 Hz to the value asserted in
            // RfAuditClosureTests; a true offset is recovered to well inside
            // 0.02 % of the symbol rate.
            double estCfo = 0.0;
            {
                const int transient = 4;                 // RRC span in symbols
                int first = transient, last = numSymbols - transient - 1;
                Complex rot = Complex.Zero;
                for (int k = first; k + 1 <= last; k++)
                {
                    Complex txk = new Complex(txI[k], txQ[k]);
                    Complex txk1 = new Complex(txI[k + 1], txQ[k + 1]);
                    if (txk.Magnitude < 1e-9 || txk1.Magnitude < 1e-9) continue;
                    Complex yk = new Complex(rxI[k], rxQ[k]) * Complex.Conjugate(txk);
                    Complex yk1 = new Complex(rxI[k + 1], rxQ[k + 1]) * Complex.Conjugate(txk1);
                    rot += Complex.Conjugate(yk) * yk1;
                }
                if (rot.Magnitude > 1e-12)
                {
                    estCfo = symbolRateHz * rot.Phase / (2.0 * Math.PI);
                }
            }

            // Pilot-aided mean carrier phase/gain lock so static PA AM/PM delay does not spin the constellation
            Complex crossCorr = Complex.Zero;
            double rxPwr = 0.0;
            for (int k = 0; k < numSymbols; k++)
            {
                var rk = new Complex(rxI[k], rxQ[k]);
                var tk = new Complex(txI[k], txQ[k]);
                crossCorr += tk * Complex.Conjugate(rk);
                rxPwr += rk.Real * rk.Real + rk.Imaginary * rk.Imaginary;
            }
            Complex lockGain = rxPwr > 1e-12 ? crossCorr / rxPwr : Complex.One;
            for (int k = 0; k < numSymbols; k++)
            {
                var aligned = new Complex(rxI[k], rxQ[k]) * lockGain;
                rxI[k] = aligned.Real;
                rxQ[k] = aligned.Imaginary;
            }

            // Use Core.Signals.ModulationMath / PskApskMath directly!
            ModulationResult modRes;
            if (isPsk) modRes = PskApskMath.AnalyzePsk(rxI, rxQ, order, refLabels);
            else if (isApsk) modRes = PskApskMath.AnalyzeApsk(rxI, rxQ, order, order == 16 ? new[] { 2.85 } : new[] { 2.84, 5.27 }, refLabels);
            else modRes = ModulationMath.Analyze(rxI, rxQ, order, refLabels);

            // CCDF curve 0..12 dB
            int ccdfPts = 61;
            var ccdfX = new double[ccdfPts];
            for (int i = 0; i < ccdfPts; i++) ccdfX[i] = 12.0 * i / (ccdfPts - 1);
            double[] ccdfP = ModulationMath.Ccdf(shapedI, shapedQ, ccdfX);

            // Complex baseband spectrum + SpectrumMetrics OBW & ACPR
            double fsBb = symbolRateHz * sps;
            int nFft = 2048;
            while (nFft > bbLen && nFft > 256) nFft >>= 1;
            var re = new double[nFft];
            var im = new double[nFft];
            double wSum = 0.0;
            for (int i = 0; i < nFft; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (nFft - 1));
                wSum += w * w;
                re[i] = shapedI[i] * w;
                im[i] = shapedQ[i] * w;
            }
            FftEngine.Forward(re, im);

            // Shift FFT to centered [-fs/2 .. +fs/2) for ACPR/OBW
            var freqShifted = new double[nFft];
            var psdLinear = new double[nFft];
            var specDb = new double[nFft];
            double df = fsBb / nFft;
            for (int k = 0; k < nFft; k++)
            {
                int src = (k + nFft / 2) % nFft;
                freqShifted[k] = (k - nFft / 2) * df;
                double mag2 = (re[src] * re[src] + im[src] * im[src]) / (Math.Max(1.0, wSum) * fsBb);
                psdLinear[k] = Math.Max(1e-18, mag2);
                specDb[k] = 10.0 * Math.Log10(psdLinear[k] * 1000.0 / 50.0);
            }

            ObwResult obw = SpectrumMetrics.OccupiedBandwidth(psdLinear, freqShifted, 0.99);
            double chPow = SpectrumMetrics.ChannelPowerDbm(psdLinear, freqShifted, -0.6 * symbolRateHz, 0.6 * symbolRateHz, 50.0);
            double acpr = SpectrumMetrics.AcprDb(psdLinear, freqShifted, 0.0, symbolRateHz * 1.1, symbolRateHz * 1.1, symbolRateHz * 2.2);

            // Peak-to-average power ratio
            double pk2 = 0.0, av2 = 0.0;
            for (int n = 0; n < bbLen; n++)
            {
                double sampP = shapedI[n] * shapedI[n] + shapedQ[n] * shapedQ[n];
                if (sampP > pk2) pk2 = sampP;
                av2 += sampP;
            }
            double paprDb = 10.0 * Math.Log10(Math.Max(1e-12, pk2 / Math.Max(1e-12, av2 / bbLen)));

            bool cfoAliased = cfoHz != 0.0 && Math.Abs(cfoHz) >= 0.5 * symbolRateHz;
            string summary = string.Format(CultureInfo.InvariantCulture,
                "{0} ({1} syms @ {2}) | EVM = {3:F2}% ({4:F2} dB) | MER = {5:F2} dB | BER = {6:E2}\r\n" +
                "99% OBW = {7} | Ch Power = {8:F2} dBm | ACPR = {9:F2} dBc | PAPR = {10:F2} dB\r\n" +
                "Est. CFO = {11:F1} Hz{14} | Bit Errors = {12}/{13}",
                modLabel, numSymbols, FormatEng(symbolRateHz, "Sps"),
                modRes.EvmPercent, modRes.EvmDb, modRes.MerDb, modRes.Ber,
                FormatEng(obw.BandwidthHz, "Hz"), chPow, acpr, paprDb,
                estCfo, modRes.BitErrors, modRes.BitsTotal,
                cfoAliased ? " (aliased — |CFO| ≥ ±Rs/2, the estimate is meaningless)" : "");

            return new RfIqChainResult
            {
                ModLabel = modLabel,
                SourceKind = "simulated-symbols",
                SampleRateHz = fsBb,
                SymbolMetricsValid = true,
                RxI = rxI,
                RxQ = rxQ,
                IdealI = idealI,
                IdealQ = idealQ,
                BasebandWaveI = shapedI,
                BasebandWaveQ = shapedQ,
                SpecFreqHz = freqShifted,
                SpecDbmHz = specDb,
                CcdfXDb = ccdfX,
                CcdfProb = ccdfP,
                EvmPercent = modRes.EvmPercent,
                EvmDb = modRes.EvmDb,
                MerDb = modRes.MerDb,
                Ber = modRes.Ber,
                Obw99Hz = obw.BandwidthHz,
                ChannelPowerDbm = chPow,
                AcprDbc = acpr,
                PaprDb = paprDb,
                EstimatedCfoHz = estCfo,
                CfoAliased = cfoAliased,
                Summary = summary
            };
        }

        // ==============================================================
        // 6. MSc / PhD: PHASED ARRAY BEAMFORMING & MIMO CAPACITY
        // ==============================================================
        public static PhasedArrayResult SimulatePhasedArrayAndMimo(
            int numElements, double dOverLambda, double steerDeg,
            ArrayTaperKind taper, int phaseQuantBits, int failedElementIdx,
            int mimoNt, int mimoNr)
        {
            if (numElements < 2) numElements = 2;
            if (numElements > 64) numElements = 64;
            if (!(dOverLambda > 0.05)) dOverLambda = 0.5;
            if (mimoNt < 1) mimoNt = 2;
            if (mimoNr < 1) mimoNr = 2;

            var weights = new double[numElements];
            double wSum = 0.0;
            for (int n = 0; n < numElements; n++)
            {
                double u = numElements > 1 ? (double)n / (numElements - 1) : 0.5;
                double w = 1.0;
                if (taper == ArrayTaperKind.Hann)
                    w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * u);
                else if (taper == ArrayTaperKind.Hamming)
                    w = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * u);
                else if (taper == ArrayTaperKind.TaylorApprox)
                    w = 0.42 - 0.5 * Math.Cos(2.0 * Math.PI * u) + 0.08 * Math.Cos(4.0 * Math.PI * u);
                if (n == failedElementIdx) w = 0.0;
                weights[n] = Math.Max(0.02, w);
                if (n == failedElementIdx) weights[n] = 0.0;
                wSum += weights[n];
            }
            if (wSum <= 1e-12) wSum = 1.0;

            double theta0 = steerDeg * Math.PI / 180.0;
            double kd = 2.0 * Math.PI * dOverLambda;
            var phases = new double[numElements];
            for (int n = 0; n < numElements; n++)
            {
                double ph = -n * kd * Math.Sin(theta0);
                if (phaseQuantBits > 0 && phaseQuantBits <= 10)
                {
                    double step = 2.0 * Math.PI / (1 << phaseQuantBits);
                    ph = Math.Round(ph / step) * step;
                }
                phases[n] = ph;
            }

            int nAng = 361;
            var angDeg = new double[nAng];
            var patDb = new double[nAng];
            var polarX = new double[nAng];
            var polarY = new double[nAng];
            double maxMag = 0.0;
            int peakIdx = nAng / 2;

            var rawMag = new double[nAng];
            for (int a = 0; a < nAng; a++)
            {
                double deg = -90.0 + 180.0 * a / (nAng - 1);
                double th = deg * Math.PI / 180.0;
                angDeg[a] = deg;
                double re = 0.0, im = 0.0;
                double psi = kd * Math.Sin(th);
                for (int n = 0; n < numElements; n++)
                {
                    double arg = n * psi + phases[n];
                    re += weights[n] * Math.Cos(arg);
                    im += weights[n] * Math.Sin(arg);
                }
                double m = Math.Sqrt(re * re + im * im) / wSum;
                rawMag[a] = m;
                if (m > maxMag) { maxMag = m; peakIdx = a; }
            }

            double sumPat2 = 0.0;
            for (int a = 0; a < nAng; a++)
            {
                double norm = rawMag[a] / Math.Max(1e-12, maxMag);
                double db = Math.Max(-50.0, 20.0 * Math.Log10(Math.Max(1e-4, norm)));
                patDb[a] = db;
                double rPol = (db + 50.0) / 50.0; // 0..1 polar radius
                double thRad = angDeg[a] * Math.PI / 180.0;
                polarX[a] = rPol * Math.Sin(thRad);
                polarY[a] = rPol * Math.Cos(thRad);
                sumPat2 += norm * norm * Math.Cos(thRad) * (Math.PI / (nAng - 1));
            }

            // HPBW & First SLL (linearly interpolated -3.0103 dB crossings)
            int left3 = peakIdx, right3 = peakIdx;
            while (left3 > 0 && patDb[left3] > -3.0103) left3--;
            while (right3 < nAng - 1 && patDb[right3] > -3.0103) right3++;
            double leftAng = angDeg[left3];
            if (left3 < peakIdx && patDb[left3] <= -3.0103 && patDb[left3 + 1] > -3.0103)
            {
                double frac = (-3.0103 - patDb[left3]) / Math.Max(1e-9, patDb[left3 + 1] - patDb[left3]);
                leftAng = angDeg[left3] + frac * (angDeg[left3 + 1] - angDeg[left3]);
            }
            double rightAng = angDeg[right3];
            if (right3 > peakIdx && patDb[right3] <= -3.0103 && patDb[right3 - 1] > -3.0103)
            {
                double frac = (-3.0103 - patDb[right3]) / Math.Max(1e-9, patDb[right3 - 1] - patDb[right3]);
                rightAng = angDeg[right3] - frac * (angDeg[right3] - angDeg[right3 - 1]);
            }
            double hpbw = Math.Max(0.0, rightAng - leftAng);

            double maxSll = -50.0;
            for (int a = 1; a < nAng - 1; a++)
            {
                if (Math.Abs(angDeg[a] - angDeg[peakIdx]) < Math.Max(hpbw, 4.0)) continue;
                if (patDb[a] >= patDb[a - 1] && patDb[a] >= patDb[a + 1] && patDb[a] > maxSll)
                    maxSll = patDb[a];
            }

            double dirLin = 2.0 / Math.Max(1e-4, sumPat2);
            double dirDbi = 10.0 * Math.Log10(Math.Max(1.0, dirLin));
            bool grating = dOverLambda * (1.0 + Math.Abs(Math.Sin(theta0))) >= 1.0;

            // MIMO Capacity sweep over SNR 0..30 dB (Monte Carlo complex Rayleigh channel: average per-trial capacity!)
            int snrPts = 31;
            var snrArr = new double[snrPts];
            var capEq = new double[snrPts];
            var capWf = new double[snrPts];
            var capSiso = new double[snrPts];

            int mMin = Math.Min(mimoNt, mimoNr);
            var rng = new Random(901);
            int trials = 30;
            var trialEigs = new double[trials][];
            for (int tr = 0; tr < trials; tr++)
            {
                double[,] gram2N = BuildRayleighGramHermitian2N(mimoNr, mimoNt, rng);
                double[] eig2N = JacobiSymmetricEigenvalues(gram2N, 2 * mMin);
                Array.Sort(eig2N);
                Array.Reverse(eig2N);
                // Complex Hermitian matrix embedded in 2m x 2m real symmetric matrix has paired eigenvalues
                var eig = new double[mMin];
                for (int i = 0; i < mMin; i++) eig[i] = Math.Max(0.0, eig2N[2 * i]);
                trialEigs[tr] = eig;
            }

            for (int s = 0; s < snrPts; s++)
            {
                double snrDbVal = s;
                double snrLin = Math.Pow(10.0, snrDbVal / 10.0);
                snrArr[s] = snrDbVal;
                capSiso[s] = Math.Log(1.0 + snrLin) / Math.Log(2.0);

                double sumEq = 0.0, sumWf = 0.0;
                for (int tr = 0; tr < trials; tr++)
                {
                    double[] eig = trialEigs[tr];
                    double cEq = 0.0;
                    for (int i = 0; i < mMin; i++)
                        cEq += Math.Log(1.0 + (snrLin / mimoNt) * eig[i]) / Math.Log(2.0);
                    sumEq += cEq;
                    sumWf += WaterfillingCapacity(eig, snrLin);
                }
                capEq[s] = sumEq / trials;
                capWf[s] = sumWf / trials;
            }

            string summary = string.Format(CultureInfo.InvariantCulture,
                "ULA N={0}, d/λ={1:F2}, θ0={2:F1}°, Taper={3}, PhaseBits={4}\r\n" +
                "HPBW = {5:F2}° | First SLL = {6:F2} dB | Directivity ≈ {7:F2} dBi{8}\r\n" +
                "MIMO {9}×{10} @ 20 dB SNR: Equal={11:F2} bps/Hz | Waterfill={12:F2} bps/Hz (SISO={13:F2})",
                numElements, dOverLambda, steerDeg, taper, phaseQuantBits <= 0 ? "Ideal" : phaseQuantBits + "-bit",
                hpbw, maxSll, dirDbi, grating ? " [GRATING LOBE!]" : "",
                mimoNt, mimoNr, capEq[20], capWf[20], capSiso[20]);

            return new PhasedArrayResult
            {
                AnglesDeg = angDeg,
                PatternDb = patDb,
                PolarX = polarX,
                PolarY = polarY,
                HpbwDeg = hpbw,
                FirstSllDb = maxSll,
                DirectivityDbi = dirDbi,
                GratingLobePresent = grating,
                SnrSweepDb = snrArr,
                MimoEqualCap = capEq,
                MimoWaterfillCap = capWf,
                SisoCap = capSiso,
                Summary = summary
            };
        }

        // ==============================================================
        // 7A. PhD / POSTDOC: SUBSPACE ARRAY DOA (MUSIC / CAPON / BARTLETT)
        // ==============================================================
        public static DoaMusicResult SimulateArrayDoaMusic(
            int numSensors, double[] targetAnglesDeg, double snrDb, int snapshots, int seed = 42)
        {
            if (numSensors < 4) numSensors = 4;
            if (numSensors > 24) numSensors = 24;
            if (targetAnglesDeg == null || targetAnglesDeg.Length == 0)
                targetAnglesDeg = new[] { -22.0, 14.0, 24.0 };
            int kSrc = Math.Min(numSensors - 2, targetAnglesDeg.Length);
            if (snapshots < 32) snapshots = 128;

            var rng = new Random(seed);
            double noiseVar = Math.Pow(10.0, -snrDb / 10.0);
            double noiseStd = Math.Sqrt(noiseVar * 0.5);

            // Build Hermitian covariance Rxx = (1/L) X * X^H -> store as 2M x 2M real symmetric matrix
            // [ Re(R)  -Im(R) ]
            // [ Im(R)   Re(R) ]
            var rRe = new double[numSensors, numSensors];
            var rIm = new double[numSensors, numSensors];
            double pi = Math.PI;

            for (int snap = 0; snap < snapshots; snap++)
            {
                var xRe = new double[numSensors];
                var xIm = new double[numSensors];
                for (int s = 0; s < kSrc; s++)
                {
                    double sigRe = NextGaussian(rng) * 0.7071;
                    double sigIm = NextGaussian(rng) * 0.7071;
                    double psi = pi * Math.Sin(targetAnglesDeg[s] * pi / 180.0);
                    for (int m = 0; m < numSensors; m++)
                    {
                        double c = Math.Cos(m * psi);
                        double sn = Math.Sin(m * psi);
                        xRe[m] += sigRe * c - sigIm * sn;
                        xIm[m] += sigRe * sn + sigIm * c;
                    }
                }
                for (int m = 0; m < numSensors; m++)
                {
                    xRe[m] += NextGaussian(rng) * noiseStd;
                    xIm[m] += NextGaussian(rng) * noiseStd;
                }
                for (int i = 0; i < numSensors; i++)
                {
                    for (int j = 0; j < numSensors; j++)
                    {
                        rRe[i, j] += (xRe[i] * xRe[j] + xIm[i] * xIm[j]) / snapshots;
                        rIm[i, j] += (xIm[i] * xRe[j] - xRe[i] * xIm[j]) / snapshots;
                    }
                }
            }

            // (RFA-18: the unused rInvRe/rInvIm diagonal-loading copy was removed;
            //  Capon's diagonal loading is the (lam + 1e-4) below, which is what the
            //  subspace solve actually uses.)

            // Real symmetric 2M x 2M Jacobi eigendecomposition
            int n2 = 2 * numSensors;
            var sym = new double[n2, n2];
            for (int i = 0; i < numSensors; i++)
            {
                for (int j = 0; j < numSensors; j++)
                {
                    sym[i, j] = rRe[i, j];
                    sym[i + numSensors, j + numSensors] = rRe[i, j];
                    sym[i, j + numSensors] = -rIm[i, j];
                    sym[i + numSensors, j] = rIm[i, j];
                }
            }

            double[] eigVals;
            double[,] eigVecs;
            JacobiSymmetricFull(sym, n2, out eigVals, out eigVecs);

            // Sort eigenvalues descending (each Hermitian eigenvalue appears twice in 2M embedding)
            var order = new int[n2];
            for (int i = 0; i < n2; i++) order[i] = i;
            Array.Sort(order, (a, b) => eigVals[b].CompareTo(eigVals[a]));

            // Extract unique eigenvalues (every 2nd) and noise subspace projectors (indices >= 2*kSrc)
            var uniqueEigs = new double[numSensors];
            for (int i = 0; i < numSensors; i++) uniqueEigs[i] = Math.Max(0.0, eigVals[order[2 * i]]);

            int nAng = 361;
            var angles = new double[nAng];
            var music = new double[nAng];
            var capon = new double[nAng];
            var bartlett = new double[nAng];
            double maxM = -1e9, maxC = -1e9, maxB = -1e9;

            // Invert sym (2M x 2M) via eigendecomposition for Capon MVDR: a^H R^-1 a
            for (int a = 0; a < nAng; a++)
            {
                double deg = -90.0 + 180.0 * a / (nAng - 1);
                angles[a] = deg;
                double psi = pi * Math.Sin(deg * pi / 180.0);

                // Build real 2M steering vector [cos; sin]
                var a2M = new double[n2];
                for (int m = 0; m < numSensors; m++)
                {
                    a2M[m] = Math.Cos(m * psi);
                    a2M[m + numSensors] = Math.Sin(m * psi);
                }

                double noiseProj = 0.0;
                double caponDen = 0.0;
                double bartNum = 0.0;
                for (int idx = 0; idx < n2; idx++)
                {
                    int col = order[idx];
                    double dot = 0.0;
                    for (int r = 0; r < n2; r++) dot += eigVecs[r, col] * a2M[r];
                    double d2 = dot * dot;
                    double lam = Math.Max(1e-7, eigVals[col]);
                    bartNum += lam * d2;
                    caponDen += d2 / (lam + 1e-4);
                    if (idx >= 2 * kSrc) noiseProj += d2;
                }

                double pM = 10.0 * Math.Log10(1.0 / Math.Max(1e-8, noiseProj));
                double pC = 10.0 * Math.Log10(1.0 / Math.Max(1e-8, caponDen));
                double pB = 10.0 * Math.Log10(Math.Max(1e-8, bartNum));
                music[a] = pM;
                capon[a] = pC;
                bartlett[a] = pB;
                if (pM > maxM) maxM = pM;
                if (pC > maxC) maxC = pC;
                if (pB > maxB) maxB = pB;
            }

            for (int a = 0; a < nAng; a++)
            {
                music[a] -= maxM;
                capon[a] -= maxC;
                bartlett[a] -= maxB;
            }

            var peaks = new List<double>();
            for (int a = 1; a < nAng - 1; a++)
            {
                if (music[a] > -24.0 && music[a] >= music[a - 1] && music[a] >= music[a + 1])
                {
                    peaks.Add(angles[a]);
                }
            }

            string peakStr = peaks.Count > 0 ? string.Join("°, ", peaks.ConvertAll(p => p.ToString("F1", CultureInfo.InvariantCulture))) + "°" : "None";
            string summary = string.Format(CultureInfo.InvariantCulture,
                "MUSIC / Capon MVDR DOA (M={0} sensors, K={1} sources, SNR={2:F1} dB, L={3} snapshots)\r\n" +
                "True Angles: {4}°\r\n" +
                "MUSIC Estimated Peaks: {5}\r\n" +
                "Top Eigenvalues: λ1={6:F2}, λ2={7:F2}, λ_noise≈{8:F3}",
                numSensors, kSrc, snrDb, snapshots,
                string.Join("°, ", Array.ConvertAll(targetAnglesDeg, v => v.ToString("F1", CultureInfo.InvariantCulture))),
                peakStr,
                uniqueEigs[0], numSensors > 1 ? uniqueEigs[1] : 0.0, uniqueEigs[numSensors - 1]);

            return new DoaMusicResult
            {
                AnglesDeg = angles,
                MusicDb = music,
                CaponDb = capon,
                BartlettDb = bartlett,
                EstimatedPeaksDeg = peaks.ToArray(),
                Eigenvalues = uniqueEigs,
                Summary = summary
            };
        }

        // ==============================================================
        // 7B. PhD / POSTDOC: LFM RADAR PULSE COMPRESSION & RANGE-DOPPLER
        // ==============================================================
        public static RadarRangeDopplerResult SimulateRadarRangeDoppler(
            double carrierGhz, double chirpBwMhz, double pulseUs, double priUs,
            int numPulses, double snrDb)
        {
            numPulses = Math.Max(8, Math.Min(64, numPulses));
            if (!(chirpBwMhz > 0.1)) chirpBwMhz = 15.0;
            if (!(pulseUs > 0.5)) pulseUs = 6.0;
            if (!(priUs > pulseUs * 2.0)) priUs = 40.0;

            int nRange = 128;
            double fs = chirpBwMhz * 1.5e6;
            int nPulseSmp = Math.Max(8, Math.Min(512, (int)Math.Round(pulseUs * 1e-6 * fs)));
            double bwHz = chirpBwMhz * 1e6;
            double tau = nPulseSmp / fs;
            double kChirp = bwHz / tau;
            double fc = carrierGhz * 1e9;
            double lambda = SpeedOfLight / Math.Max(1e6, fc);
            double dr = SpeedOfLight / (2.0 * fs);
            nRange = Math.Max(128, nPulseSmp + 140);

            // Reference LFM pulse (centered baseband chirp)
            var refRe = new double[nPulseSmp];
            var refIm = new double[nPulseSmp];
            for (int n = 0; n < nPulseSmp; n++)
            {
                double t = (n - 0.5 * nPulseSmp) / fs;
                double ph = Math.PI * kChirp * t * t;
                double win = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * n / Math.Max(1, nPulseSmp - 1));
                refRe[n] = win * Math.Cos(ph);
                refIm[n] = win * Math.Sin(ph);
            }

            // Three targets defined in physical range (m) so BW changes preserve target positions
            double priS = priUs * 1e-6;
            int spanBins = Math.Max(60, nRange - nPulseSmp - 12);
            double maxRangeM = spanBins * dr;
            double[] tgtRangeM = { maxRangeM * 0.22, maxRangeM * 0.52, maxRangeM * 0.78 };
            int[] tgtBin =
            {
                Math.Max(4, Math.Min(nRange - nPulseSmp - 1, (int)Math.Round(tgtRangeM[0] / dr))),
                Math.Max(4, Math.Min(nRange - nPulseSmp - 1, (int)Math.Round(tgtRangeM[1] / dr))),
                Math.Max(4, Math.Min(nRange - nPulseSmp - 1, (int)Math.Round(tgtRangeM[2] / dr)))
            };
            double[] tgtVel = { 42.0, -28.0, 10.0 };
            double[] tgtAmp = { 1.0, 0.72, 0.55 };

            var rng = new Random(77);
            double noiseStd = Math.Pow(10.0, -snrDb / 20.0) * 0.35;
            var mfRe = new double[numPulses, nRange];
            var mfIm = new double[numPulses, nRange];

            for (int p = 0; p < numPulses; p++)
            {
                var rxRe = new double[nRange];
                var rxIm = new double[nRange];
                for (int t = 0; t < tgtBin.Length; t++)
                {
                    double fd = 2.0 * tgtVel[t] / lambda;
                    double slowPh = 2.0 * Math.PI * fd * p * priS;
                    double cS = Math.Cos(slowPh), sS = Math.Sin(slowPh);
                    int b0 = tgtBin[t];
                    for (int n = 0; n < nPulseSmp && b0 + n < nRange; n++)
                    {
                        rxRe[b0 + n] += tgtAmp[t] * (refRe[n] * cS - refIm[n] * sS);
                        rxIm[b0 + n] += tgtAmp[t] * (refRe[n] * sS + refIm[n] * cS);
                    }
                }
                for (int r = 0; r < nRange; r++)
                {
                    rxRe[r] += NextGaussian(rng) * noiseStd;
                    rxIm[r] += NextGaussian(rng) * noiseStd;
                }
                // Matched filter (correlation with ref*)
                for (int r = 0; r < nRange; r++)
                {
                    double accRe = 0.0, accIm = 0.0;
                    for (int n = 0; n < nPulseSmp && r + n < nRange; n++)
                    {
                        accRe += rxRe[r + n] * refRe[n] + rxIm[r + n] * refIm[n];
                        accIm += rxIm[r + n] * refRe[n] - rxRe[r + n] * refIm[n];
                    }
                    mfRe[p, r] = accRe / nPulseSmp;
                    mfIm[p, r] = accIm / nPulseSmp;
                }
            }

            // Doppler FFT across slow-time pulses
            int nDop = FftEngine.NextPowerOfTwo(numPulses);
            var mapDb = new double[nDop, nRange];
            double maxVal = 1e-12;
            var magTmp = new double[nDop, nRange];

            for (int r = 0; r < nRange; r++)
            {
                var re = new double[nDop];
                var im = new double[nDop];
                for (int p = 0; p < numPulses; p++)
                {
                    double win = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * p / Math.Max(1, numPulses - 1));
                    re[p] = mfRe[p, r] * win;
                    im[p] = mfIm[p, r] * win;
                }
                FftEngine.Forward(re, im);
                for (int d = 0; d < nDop; d++)
                {
                    int ds = (d + nDop / 2) % nDop;
                    double m = Math.Sqrt(re[ds] * re[ds] + im[ds] * im[ds]);
                    magTmp[d, r] = m;
                    if (m > maxVal) maxVal = m;
                }
            }

            var rangeAxis = new double[nRange];
            var velAxis = new double[nDop];
            var zeroProfile = new double[nRange];
            var peakPwrLin = new double[nRange];
            double vUnamb = lambda / (2.0 * priS);

            for (int r = 0; r < nRange; r++)
            {
                rangeAxis[r] = (r * dr) / 1000.0;
                double maxPwr = 0.0;
                for (int d = 0; d < nDop; d++)
                {
                    double pLin = (magTmp[d, r] / maxVal) * (magTmp[d, r] / maxVal);
                    if (pLin > maxPwr) maxPwr = pLin;
                    double db = Math.Max(-55.0, 20.0 * Math.Log10(Math.Max(1e-5, magTmp[d, r] / maxVal)));
                    mapDb[d, r] = db;
                }
                peakPwrLin[r] = maxPwr;
                zeroProfile[r] = Math.Max(-55.0, 10.0 * Math.Log10(Math.Max(1e-12, maxPwr)));
            }
            for (int d = 0; d < nDop; d++)
                velAxis[d] = ((double)d / nDop - 0.5) * vUnamb;

            // CA-CFAR adaptive threshold on unclipped linear power (adapts alpha to actual cell count at edges)
            var cfarDb = new double[nRange];
            int guard = 3, train = 10;
            double pfa = 1e-4;
            int detections = 0;
            bool inPeak = false;
            for (int r = 0; r < nRange; r++)
            {
                double sumPwr = 0.0;
                int cnt = 0;
                for (int k = r - guard - train; k <= r + guard + train; k++)
                {
                    if (k >= 0 && k < nRange && Math.Abs(k - r) > guard)
                    {
                        sumPwr += peakPwrLin[k];
                        cnt++;
                    }
                }
                double effAlpha = cnt > 0 ? cnt * (Math.Pow(pfa, -1.0 / cnt) - 1.0) : 12.0;
                double threshLin = (sumPwr / Math.Max(1, cnt)) * effAlpha;
                cfarDb[r] = Math.Max(-55.0, Math.Min(0.0, 10.0 * Math.Log10(Math.Max(1e-12, threshLin))));
                bool above = zeroProfile[r] > cfarDb[r];
                if (above && !inPeak) { detections++; inPeak = true; }
                else if (!above) inPeak = false;
            }

            double rRes = SpeedOfLight / (2.0 * bwHz);
            double vRes = vUnamb / numPulses;
            double procGain = 10.0 * Math.Log10(Math.Max(1.0, bwHz * tau * numPulses));

            string summary = string.Format(CultureInfo.InvariantCulture,
                "LFM Radar (fc={0:F2} GHz, BW={1:F1} MHz, τ={2:F1} µs, M={3} pulses)\r\n" +
                "Range Res ΔR = {4:F2} m | Velocity Res Δv = {5:F2} m/s | Processing Gain = {6:F2} dB | IEEE CA-CFAR Detections = {7}",
                carrierGhz, chirpBwMhz, pulseUs, numPulses, rRes, vRes, procGain, detections);

            return new RadarRangeDopplerResult
            {
                HeatmapDb = mapDb,
                RangeAxisKm = rangeAxis,
                VelocityAxisMps = velAxis,
                ZeroDopplerProfileDb = zeroProfile,
                CfarThresholdDb = cfarDb,
                DetectedTargetCount = detections,
                RangeResolutionM = rRes,
                VelocityResolutionMps = vRes,
                ProcessingGainDb = procGain,
                Summary = summary
            };
        }

        // ==============================================================
        // 7C. PhD / POSTDOC: MEMORY POLYNOMIAL DPD FOR RF PA LINEARIZATION
        // ==============================================================
        public static DpdLinearizationResult SimulateMemoryPolynomialDpd(
            double nonlinearDrive, int polyOrder, int memoryDepth)
        {
            if (polyOrder < 3) polyOrder = 3;
            if (polyOrder > 7) polyOrder = 7;
            if (memoryDepth < 1) memoryDepth = 1;
            if (memoryDepth > 4) memoryDepth = 4;

            int nSamp = 2048;
            double fs = 20.0e6;
            // Generate multi-carrier OFDM-like baseband QAM signal
            int sps = 8;
            int nSym = nSamp / sps;
            var rng = new Random(2029);
            var xI = new double[nSamp];
            var xQ = new double[nSamp];
            for (int k = 0; k < nSym; k++)
            {
                xI[k * sps] = ((rng.Next(4) * 2) - 3) * 0.45 * sps;
                xQ[k * sps] = ((rng.Next(4) * 2) - 3) * 0.45 * sps;
            }
            double[] rrc = BuildRrcKernel(sps, 4, 0.25);
            double[] inI = ConvolveSame(xI, rrc);
            double[] inQ = ConvolveSame(xQ, rrc);

            // Normalize RMS to 0.34 so PA operates through compression without foldback
            double pwr = 0.0;
            for (int i = 0; i < nSamp; i++) pwr += inI[i] * inI[i] + inQ[i] * inQ[i];
            double norm = Math.Sqrt(pwr / nSamp + 1e-18);
            for (int i = 0; i < nSamp; i++) { inI[i] = (inI[i] / norm) * 0.34; inQ[i] = (inQ[i] / norm) * 0.34; }

            // Nonlinear PA with memory (Memory Polynomial forward model)
            Complex[] yBefore = ApplyMemoryPa(inI, inQ, nonlinearDrive);

            // Two-pass Indirect Learning Architecture (ILA): regress normalized y[n] -> x[n]
            int kOrders = (polyOrder + 1) / 2; // odd orders: 1, 3, 5...
            var xTrain = new Complex[nSamp];
            for (int i = 0; i < nSamp; i++) xTrain[i] = new Complex(inI[i], inQ[i]);

            Complex[] dpdCoeffs = FitDpdLeastSquares(yBefore, xTrain, kOrders, memoryDepth);
            Complex[] uPre = EvalDpd(xTrain, dpdCoeffs, kOrders, memoryDepth);
            // RF-74 fix: the DPD output goes to the PA UNSHAPED.
            //
            // The previous version passed it through a tanh "ceiling"
            // (1.15*tanh(m/1.15)) before the PA. That ceiling is itself a
            // nonlinearity: it re-introduced exactly the AM/AM compression the
            // predistorter had just inverted, so the "linearized" signal was
            // MORE distorted than the un-predistorted one at low drive
            // (measured: 1.13% -> 1.73% EVM, i.e. DPD made the PA worse).
            //
            // A real DPD engine has no post-processing ceiling. Peak excursions
            // are the PA's business; if they exceed its range the residual shows
            // up honestly in EVM rather than being hidden behind a soft clip.
            var uI = new double[nSamp];
            var uQ = new double[nSamp];
            for (int i = 0; i < nSamp; i++)
            {
                uI[i] = uPre[i].Real;
                uQ[i] = uPre[i].Imaginary;
            }
            Complex[] yAfter = ApplyMemoryPa(uI, uQ, nonlinearDrive);

            // Compute spectra + ACPR + EVM before/after
            double[] fHz, specBefore, specAfter, psdBefore, psdAfter;
            ComputeComplexPsd(yBefore, fs, out fHz, out specBefore, out psdBefore);
            ComputeComplexPsd(yAfter, fs, out _, out specAfter, out psdAfter);

            double symBw = fs / sps;
            double acprBefore = SpectrumMetrics.AcprDb(psdBefore, fHz, 0.0, symBw * 1.1, symBw * 1.1, symBw * 1.5);
            double acprAfter = SpectrumMetrics.AcprDb(psdAfter, fHz, 0.0, symBw * 1.1, symBw * 1.1, symBw * 1.5);

            // Compute gain-normalized EVM before vs after DPD
            Complex gBefNum = Complex.Zero, gAftNum = Complex.Zero;
            double yBefP = 0.0, yAftP = 0.0, refPwr = 0.0;
            for (int i = 0; i < nSamp; i++)
            {
                refPwr += xTrain[i].Real * xTrain[i].Real + xTrain[i].Imaginary * xTrain[i].Imaginary;
                gBefNum += xTrain[i] * Complex.Conjugate(yBefore[i]);
                gAftNum += xTrain[i] * Complex.Conjugate(yAfter[i]);
                yBefP += yBefore[i].Real * yBefore[i].Real + yBefore[i].Imaginary * yBefore[i].Imaginary;
                yAftP += yAfter[i].Real * yAfter[i].Real + yAfter[i].Imaginary * yAfter[i].Imaginary;
            }
            Complex gBef = yBefP > 1e-12 ? gBefNum / yBefP : Complex.One;
            Complex gAft = yAftP > 1e-12 ? gAftNum / yAftP : Complex.One;

            double errBef = 0.0, errAft = 0.0;
            int envPts = 128;
            var pinEnv = new double[envPts];
            var pBefEnv = new double[envPts];
            var pAftEnv = new double[envPts];
            for (int i = 0; i < nSamp; i++)
            {
                Complex yb = yBefore[i] * gBef;
                Complex ya = yAfter[i] * gAft;
                double e1r = yb.Real - xTrain[i].Real, e1i = yb.Imaginary - xTrain[i].Imaginary;
                double e2r = ya.Real - xTrain[i].Real, e2i = ya.Imaginary - xTrain[i].Imaginary;
                errBef += e1r * e1r + e1i * e1i;
                errAft += e2r * e2r + e2i * e2i;
                if (i < envPts)
                {
                    pinEnv[i] = xTrain[i].Magnitude;
                    pBefEnv[i] = yb.Magnitude;
                    pAftEnv[i] = ya.Magnitude;
                }
            }
            double evmBef = 100.0 * Math.Sqrt(errBef / Math.Max(1e-12, refPwr));
            double evmAft = 100.0 * Math.Sqrt(errAft / Math.Max(1e-12, refPwr));

            string summary = string.Format(CultureInfo.InvariantCulture,
                "Memory Polynomial DPD (K={0}, M={1}, Drive={2:F2})\r\n" +
                "ACPR Before DPD: {3:F2} dBc  ->  After DPD: {4:F2} dBc (Δ = {5:F2} dB)\r\n" +
                "EVM Before DPD:  {6:F2}%     ->  After DPD: {7:F2}%",
                polyOrder, memoryDepth, nonlinearDrive,
                acprBefore, acprAfter, acprBefore - acprAfter, evmBef, evmAft);

            return new DpdLinearizationResult
            {
                FreqHz = fHz,
                SpecBeforeDpdDb = specBefore,
                SpecAfterDpdDb = specAfter,
                PinEnv = pinEnv,
                PoutBeforeEnv = pBefEnv,
                PoutAfterEnv = pAftEnv,
                AcprBeforeDbc = acprBefore,
                AcprAfterDbc = acprAfter,
                EvmBeforePct = evmBef,
                EvmAfterPct = evmAft,
                Summary = summary
            };
        }

        // ---- Internal DSP / Linear Algebra Helpers ----
        private static Complex[] ApplyMemoryPa(double[] xI, double[] xQ, double drive)
        {
            int n = xI.Length;
            var y = new Complex[n];
            double d = Math.Max(0.25, Math.Min(1.8, drive));
            for (int i = 0; i < n; i++)
            {
                Complex x0 = new Complex(xI[i], xQ[i]) * d;
                Complex x1 = i >= 1 ? new Complex(xI[i - 1], xQ[i - 1]) * d : Complex.Zero;
                double m0 = x0.Magnitude;
                double m1 = x1.Magnitude;
                Complex yVal = x0 * (1.0 - 0.24 * m0 * m0)
                             + x0 * new Complex(0.0, 0.16 * m0 * m0)
                             + x1 * (0.05 - 0.06 * m1 * m1);
                y[i] = yVal / d;
            }
            return y;
        }

        private static string FormatReactiveSeries(double xOhms, double w0)
        {
            if (xOhms >= 0) return "Series L=" + FormatEng(Math.Abs(xOhms) / w0, "H");
            return "Series C=" + FormatEng(1.0 / Math.Max(1e-18, w0 * Math.Abs(xOhms)), "F");
        }

        private static string FormatReactiveShunt(double bSiemens, double w0)
        {
            if (bSiemens >= 0) return "Shunt C=" + FormatEng(Math.Abs(bSiemens) / w0, "F");
            return "Shunt L=" + FormatEng(1.0 / Math.Max(1e-18, w0 * Math.Abs(bSiemens)), "H");
        }

        private static Complex[] FitDpdLeastSquares(Complex[] yIn, Complex[] xTarget, int kOrders, int memDepth)
        {
            int n = yIn.Length;
            int p = kOrders * memDepth;
            // Real linear system 2p x 2p representing complex normal equations (A^H A + reg I) w = A^H b
            int p2 = 2 * p;
            var mat = new double[p2, p2];
            var rhs = new double[p2];

            var phi = new Complex[p];
            for (int i = memDepth; i < n; i++)
            {
                int col = 0;
                for (int m = 0; m < memDepth; m++)
                {
                    Complex ym = yIn[i - m];
                    double r2 = ym.Real * ym.Real + ym.Imaginary * ym.Imaginary;
                    Complex term = ym;
                    for (int k = 0; k < kOrders; k++)
                    {
                        phi[col++] = term;
                        term *= r2;
                    }
                }
                Complex tgt = xTarget[i];
                for (int r = 0; r < p; r++)
                {
                    Complex cR = Complex.Conjugate(phi[r]);
                    Complex bTerm = cR * tgt;
                    rhs[r] += bTerm.Real;
                    rhs[r + p] += bTerm.Imaginary;
                    for (int c = 0; c < p; c++)
                    {
                        Complex aij = cR * phi[c];
                        mat[r, c] += aij.Real;
                        mat[r + p, c + p] += aij.Real;
                        mat[r, c + p] -= aij.Imaginary;
                        mat[r + p, c] += aij.Imaginary;
                    }
                }
            }
            for (int r = 0; r < p2; r++) mat[r, r] += 1e-4;

            double[] sol = SolveLinearSystem(mat, rhs, p2);
            var w = new Complex[p];
            for (int i = 0; i < p; i++) w[i] = new Complex(sol[i], sol[i + p]);
            return w;
        }

        private static Complex[] EvalDpd(Complex[] xIn, Complex[] w, int kOrders, int memDepth)
        {
            int n = xIn.Length;
            int p = kOrders * memDepth;
            var outArr = new Complex[n];
            for (int i = 0; i < n; i++)
            {
                Complex sum = Complex.Zero;
                int col = 0;
                for (int m = 0; m < memDepth; m++)
                {
                    Complex xm = i >= m ? xIn[i - m] : Complex.Zero;
                    double r2 = xm.Real * xm.Real + xm.Imaginary * xm.Imaginary;
                    Complex term = xm;
                    for (int k = 0; k < kOrders; k++)
                    {
                        if (col < p) sum += w[col] * term;
                        col++;
                        term *= r2;
                    }
                }
                outArr[i] = sum;
            }
            return outArr;
        }

        private static double[] SolveLinearSystem(double[,] a, double[] b, int n)
        {
            var m = (double[,])a.Clone();
            var rhs = (double[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                double maxV = Math.Abs(m[col, col]);
                for (int r = col + 1; r < n; r++)
                {
                    if (Math.Abs(m[r, col]) > maxV) { maxV = Math.Abs(m[r, col]); piv = r; }
                }
                if (piv != col)
                {
                    for (int c = col; c < n; c++) { double tmp = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = tmp; }
                    double rt = rhs[col]; rhs[col] = rhs[piv]; rhs[piv] = rt;
                }
                double diag = Math.Abs(m[col, col]) < 1e-12 ? 1e-12 : m[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    double f = m[r, col] / diag;
                    for (int c = col; c < n; c++) m[r, c] -= f * m[col, c];
                    rhs[r] -= f * rhs[col];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double sum = rhs[r];
                for (int c = r + 1; c < n; c++) sum -= m[r, c] * x[c];
                x[r] = sum / (Math.Abs(m[r, r]) < 1e-12 ? 1e-12 : m[r, r]);
            }
            return x;
        }

        private static void ComputeComplexPsd(Complex[] x, double fs,
            out double[] freqHz, out double[] specDb, out double[] psdLin)
        {
            int n = FftEngine.NextPowerOfTwo(Math.Min(2048, x.Length));
            int nCopy = Math.Min(n, x.Length);
            var re = new double[n];
            var im = new double[n];
            double wSum = 0.0;
            for (int i = 0; i < nCopy; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / Math.Max(1, nCopy - 1));
                wSum += w * w;
                re[i] = x[i].Real * w;
                im[i] = x[i].Imaginary * w;
            }
            FftEngine.Forward(re, im);
            freqHz = new double[n];
            specDb = new double[n];
            psdLin = new double[n];
            double df = fs / n;
            for (int k = 0; k < n; k++)
            {
                int src = (k + n / 2) % n;
                freqHz[k] = (k - n / 2) * df;
                double p = (re[src] * re[src] + im[src] * im[src]) / (Math.Max(1.0, wSum) * fs);
                psdLin[k] = Math.Max(1e-18, p);
                specDb[k] = 10.0 * Math.Log10(psdLin[k]);
            }
        }

        private static double[,] BuildRayleighGramHermitian2N(int nr, int nt, Random rng)
        {
            int m = Math.Min(nr, nt);
            int inner = nr <= nt ? nt : nr;
            var hRe = new double[nr, nt];
            var hIm = new double[nr, nt];
            for (int r = 0; r < nr; r++)
                for (int c = 0; c < nt; c++)
                {
                    hRe[r, c] = NextGaussian(rng) * 0.70710678;
                    hIm[r, c] = NextGaussian(rng) * 0.70710678;
                }
            var g2N = new double[2 * m, 2 * m];
            for (int i = 0; i < m; i++)
            {
                for (int j = 0; j < m; j++)
                {
                    double accRe = 0.0, accIm = 0.0;
                    for (int k = 0; k < inner; k++)
                    {
                        double aR = nr <= nt ? hRe[i, k] : hRe[k, i];
                        double aI = nr <= nt ? hIm[i, k] : -hIm[k, i];
                        double bR = nr <= nt ? hRe[j, k] : hRe[k, j];
                        double bI = nr <= nt ? -hIm[j, k] : hIm[k, j];
                        accRe += aR * bR - aI * bI;
                        accIm += aR * bI + aI * bR;
                    }
                    g2N[i, j] = accRe;
                    g2N[i + m, j + m] = accRe;
                    g2N[i, j + m] = -accIm;
                    g2N[i + m, j] = accIm;
                }
            }
            return g2N;
        }

        private static double[] JacobiSymmetricEigenvalues(double[,] a, int n)
        {
            double[] vals;
            double[,] vecs;
            JacobiSymmetricFull(a, n, out vals, out vecs);
            return vals;
        }

        private static void JacobiSymmetricFull(double[,] aIn, int n, out double[] eigVals, out double[,] eigVecs)
        {
            var a = (double[,])aIn.Clone();
            eigVecs = new double[n, n];
            for (int i = 0; i < n; i++) eigVecs[i, i] = 1.0;

            int maxIter = 50 * n * n;
            for (int iter = 0; iter < maxIter; iter++)
            {
                int p = 0, q = 1;
                double maxOff = 0.0;
                for (int i = 0; i < n; i++)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        double v = Math.Abs(a[i, j]);
                        if (v > maxOff) { maxOff = v; p = i; q = j; }
                    }
                }
                if (maxOff < 1e-10) break;

                double app = a[p, p], aqq = a[q, q], apq = a[p, q];
                double tau = (aqq - app) / (2.0 * apq);
                double t = tau >= 0 ? 1.0 / (tau + Math.Sqrt(1.0 + tau * tau))
                                    : -1.0 / (-tau + Math.Sqrt(1.0 + tau * tau));
                double c = 1.0 / Math.Sqrt(1.0 + t * t);
                double s = t * c;

                a[p, p] = app - t * apq;
                a[q, q] = aqq + t * apq;
                a[p, q] = 0.0;
                a[q, p] = 0.0;

                for (int r = 0; r < n; r++)
                {
                    if (r == p || r == q) continue;
                    double arp = a[r, p], arq = a[r, q];
                    a[r, p] = a[p, r] = c * arp - s * arq;
                    a[r, q] = a[q, r] = s * arp + c * arq;
                }
                for (int r = 0; r < n; r++)
                {
                    double vp = eigVecs[r, p], vq = eigVecs[r, q];
                    eigVecs[r, p] = c * vp - s * vq;
                    eigVecs[r, q] = s * vp + c * vq;
                }
            }

            eigVals = new double[n];
            for (int i = 0; i < n; i++) eigVals[i] = a[i, i];
        }

        private static double WaterfillingCapacity(double[] eig, double snrTot)
        {
            int m = eig.Length;
            if (m == 0 || snrTot <= 0.0) return 0.0;
            double lambdaMax = 0.0;
            for (int i = 0; i < m; i++)
                if (eig[i] > lambdaMax) lambdaMax = eig[i];
            if (lambdaMax <= 1e-12) return 0.0;
            // The strongest mode alone consumes the entire budget at this upper bound.
            double lo = 0.0, hi = snrTot + 1.0 / lambdaMax;
            for (int it = 0; it < 40; it++)
            {
                double mid = 0.5 * (lo + hi);
                double used = 0.0;
                for (int i = 0; i < m; i++)
                    if (eig[i] > 1e-12) used += Math.Max(0.0, mid - 1.0 / eig[i]);
                if (used < snrTot) lo = mid; else hi = mid;
            }
            double mu = 0.5 * (lo + hi);
            double cap = 0.0;
            for (int i = 0; i < m; i++)
            {
                if (eig[i] <= 1e-12) continue;
                double pi = Math.Max(0.0, mu - 1.0 / eig[i]);
                cap += Math.Log(1.0 + pi * eig[i]) / Math.Log(2.0);
            }
            return cap;
        }

        private static double[] BuildRrcKernel(int sps, int spanSymbols, double alpha)
        {
            int half = sps * spanSymbols;
            int len = 2 * half + 1;
            var h = new double[len];
            double sum = 0.0;
            for (int i = 0; i < len; i++)
            {
                double t = (double)(i - half) / sps;
                double val;
                if (Math.Abs(t) < 1e-9)
                    val = 1.0 - alpha + 4.0 * alpha / Math.PI;
                else if (Math.Abs(Math.Abs(4.0 * alpha * t) - 1.0) < 1e-6)
                    val = (alpha / Math.Sqrt(2.0)) * ((1.0 + 2.0 / Math.PI) * Math.Sin(Math.PI / (4.0 * alpha))
                        + (1.0 - 2.0 / Math.PI) * Math.Cos(Math.PI / (4.0 * alpha)));
                else
                {
                    double num = Math.Sin(Math.PI * t * (1.0 - alpha)) + 4.0 * alpha * t * Math.Cos(Math.PI * t * (1.0 + alpha));
                    double den = Math.PI * t * (1.0 - 16.0 * alpha * alpha * t * t);
                    val = num / den;
                }
                h[i] = val;
                sum += val;
            }
            for (int i = 0; i < len; i++) h[i] /= Math.Max(1e-9, sum);
            return h;
        }

        private static double[] ConvolveSame(double[] x, double[] h)
        {
            int n = x.Length;
            int k = h.Length;
            int half = k / 2;
            var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                double acc = 0.0;
                for (int j = 0; j < k; j++)
                {
                    int idx = i + half - j;
                    if (idx >= 0 && idx < n) acc += x[idx] * h[j];
                }
                y[i] = acc;
            }
            return y;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        private static string FormatEng(double val, string unit)
        {
            double a = Math.Abs(val);
            if (a >= 1e9) return (val / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " G" + unit;
            if (a >= 1e6) return (val / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " M" + unit;
            if (a >= 1e3) return (val / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " k" + unit;
            if (a >= 1.0) return val.ToString("0.###", CultureInfo.InvariantCulture) + " " + unit;
            if (a >= 1e-3) return (val * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " m" + unit;
            if (a >= 1e-6) return (val * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " u" + unit;
            if (a >= 1e-9) return (val * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " n" + unit;
            return (val * 1e12).ToString("0.###", CultureInfo.InvariantCulture) + " p" + unit;
        }

        // ==============================================================
        // 10. WORLD-CLASS RF UTILITIES: PHASE NOISE JITTER & SPECTRAL MASK
        // ==============================================================
        public static double ComputePhaseNoiseRmsJitterPs(double carrierHz, double[] offsetHz, double[] lDbcPerHz)
        {
            if (!(carrierHz > 0.0) || offsetHz == null || lDbcPerHz == null) return 0.0;
            int n = Math.Min(offsetHz.Length, lDbcPerHz.Length);
            if (n < 2) return 0.0;

            double integratedLinear = 0.0;
            for (int i = 0; i < n - 1; i++)
            {
                double f1 = Math.Max(1.0, offsetHz[i]);
                double f2 = Math.Max(f1 * 1.0001, offsetHz[i + 1]);
                double p1 = Math.Pow(10.0, lDbcPerHz[i] / 10.0);
                double p2 = Math.Pow(10.0, lDbcPerHz[i + 1] / 10.0);
                // Log-log power-law segment integration
                double slope = Math.Log10(Math.Max(1e-30, p2) / Math.Max(1e-30, p1)) / Math.Log10(f2 / f1);
                double seg;
                if (Math.Abs(slope + 1.0) < 1e-4)
                    seg = p1 * f1 * Math.Log(f2 / f1);
                else
                    seg = (p1 * Math.Pow(f1, -slope) / (slope + 1.0)) * (Math.Pow(f2, slope + 1.0) - Math.Pow(f1, slope + 1.0));
                if (!double.IsNaN(seg) && !double.IsInfinity(seg) && seg > 0.0) integratedLinear += seg;
            }
            double rmsRad = Math.Sqrt(2.0 * integratedLinear);
            return (rmsRad / (2.0 * Math.PI * carrierHz)) * 1e12;
        }

        public static double[] BuildSpectralMaskCurve(double[] freqOffsetsHz, double channelBwHz, bool etsiNotFcc)
        {
            if (freqOffsetsHz == null) return new double[0];
            if (!(channelBwHz > 1.0)) channelBwHz = 1.0e6;
            var mask = new double[freqOffsetsHz.Length];
            double halfBw = 0.5 * channelBwHz;
            for (int i = 0; i < freqOffsetsHz.Length; i++)
            {
                double f = Math.Abs(freqOffsetsHz[i]);
                double r = f / halfBw;
                if (r <= 1.0) mask[i] = 0.0;
                else if (r <= 2.0) mask[i] = etsiNotFcc ? -25.0 - 15.0 * (r - 1.0) : -20.0 - 15.0 * (r - 1.0);
                else if (r <= 4.0) mask[i] = etsiNotFcc ? -40.0 - 7.5 * (r - 2.0) : -35.0 - 7.5 * (r - 2.0);
                else mask[i] = etsiNotFcc ? -55.0 : -50.0;
            }
            return mask;
        }

        // IEEE Std 1139 Leeson Oscillator & PLL Closed-Loop Phase Noise
        public static PhaseNoiseLeesonResult AnalyzePhaseNoiseLeeson(
            double carrierHz, double loadedQ, double noiseFigureDb, double powerDbm,
            double flickerCornerHz, double pllLoopBwHz, double pllFloorDbcHz)
        {
            if (!(carrierHz > 1e3)) carrierHz = 2.4e9;
            if (!(loadedQ > 1.0)) loadedQ = 60.0;
            if (!(flickerCornerHz > 1.0)) flickerCornerHz = 25000.0;
            if (!(pllLoopBwHz > 10.0)) pllLoopBwHz = 80000.0;

            double fLeeson = carrierHz / (2.0 * loadedQ);
            double fNoiseLin = Math.Pow(10.0, noiseFigureDb / 10.0);
            double pSigW = Math.Pow(10.0, (powerDbm - 30.0) / 10.0);
            double kT = 1.380649e-23 * 290.0;
            double floorLin = (fNoiseLin * kT) / Math.Max(1e-12, 2.0 * pSigW);

            int n = 61; // 10 Hz to 10 MHz (6 decades)
            var off = new double[n];
            var logOff = new double[n];
            var freeDb = new double[n];
            var pllDb = new double[n];
            double pllFloorLin = Math.Pow(10.0, pllFloorDbcHz / 10.0);

            for (int i = 0; i < n; i++)
            {
                double exp = 1.0 + 6.0 * i / (n - 1);
                double fm = Math.Pow(10.0, exp);
                off[i] = fm;
                logOff[i] = exp;
                double leesonLin = floorLin * (1.0 + (fLeeson / fm) * (fLeeson / fm)) * (1.0 + flickerCornerHz / fm);
                freeDb[i] = Math.Max(-178.0, 10.0 * Math.Log10(Math.Max(1e-20, leesonLin)));

                double r = fm / pllLoopBwHz;
                double hHighPwr = (r * r) / (1.0 + r * r); // 1st-order high-pass power gain
                double hLowPwr = 1.0 / (1.0 + r * r);      // 1st-order low-pass power gain
                double closedLin = leesonLin * hHighPwr + pllFloorLin * hLowPwr;
                pllDb[i] = Math.Max(-178.0, 10.0 * Math.Log10(Math.Max(1e-20, closedLin)));
            }

            double jFree = ComputePhaseNoiseRmsJitterPs(carrierHz, off, freeDb);
            double jPll = ComputePhaseNoiseRmsJitterPs(carrierHz, off, pllDb);
            double phiDeg = (jPll * 1e-12) * 2.0 * Math.PI * carrierHz * (180.0 / Math.PI);

            string summary = string.Format(CultureInfo.InvariantCulture,
                "IEEE 1139 Leeson @ {0:F2} GHz (Q_L={1:F0}, NF={2:F1} dB, PLL BW={3:F1} kHz)\r\n" +
                "L(10kHz)={4:F1} dBc/Hz | L(1MHz)={5:F1} dBc/Hz | Free Jitter={6:F3} ps -> PLL Jitter={7:F3} ps ({8:F3}° rms)",
                carrierHz / 1e9, loadedQ, noiseFigureDb, pllLoopBwHz / 1e3,
                freeDb[30], freeDb[50], jFree, jPll, phiDeg);

            return new PhaseNoiseLeesonResult
            {
                OffsetHz = off,
                LogOffsetHz = logOff,
                FreeRunningDbcHz = freeDb,
                PllClosedLoopDbcHz = pllDb,
                RmsJitterFreePs = jFree,
                RmsJitterPllPs = jPll,
                IntegratedPhaseErrorDeg = phiDeg,
                Summary = summary
            };
        }
    }
}
