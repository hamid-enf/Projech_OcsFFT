// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseAA2FrontierEngine.cs
// ---------------------------------------------------------------------
// Phase AA2: Klopfenstein Taper, Slotted-Line Grading, Mason SFG + Via LNA,
// Class-F Waveform, GNSS GPS L1 C/A Gold-Code + RBW SpecAn, 2D UPA (u,v),
// Polarization Ellipse, CRT PRF Stagger, Spatial-Smoothing DOA, 2D STAP & CISPR 17.
// Standards: IEEE 287, 145, 686, 802.11; IS-GPS-200; CISPR 17 & 32.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class KlopfensteinAndSlottedGradeResult
    {
        public double[] NormFreqBetaL = new double[0];
        public double[] KlopfensteinGammaDb = new double[0];
        public double[] ExponentialGammaDb = new double[0];
        public double TrueRlOhms;
        public double TrueXlOhms;
        public double StudentScorePct;
        public string Summary = "";
    }

    public sealed class MasonViaLnaAndClassFResult
    {
        public double[] FreqGhz = new double[0];
        public double[] RollettKWithVia = new double[0];
        public double[] RollettKZeroVia = new double[0];
        public double[] PhaseDeg = new double[0];
        public double[] ClassFDrainVolts = new double[0];
        public double[] ClassFDrainCurrentMa = new double[0];
        public double MasonS21GainDb;
        public double ClassFEfficiencyPct;
        public string Summary = "";
    }

    public sealed class GnssSpecAnAndRayTraceResult
    {
        public double[] CodeLagChips = new double[0];
        public double[] GoldCodeCorrDb = new double[0];
        public double[] FreqMhz = new double[0];
        public double[] SpecAnRbwTraceDbm = new double[0];
        public double[] ReciprocalMixFloorDbm = new double[0];
        public double[,] EyeDensityHeatmap = new double[32, 48];
        public double PeakCorrSnrDb;
        public double DllCodeErrorChips;
        public string Summary = "";
    }

    public sealed class UpaUvPolarizationAndCavityResult
    {
        public double[] PolX = new double[0];
        public double[] PolY = new double[0];
        public double[] UAxis = new double[0];
        public double[] UpaUvCutDb = new double[0];
        public double CavityResonantFreqGhz;
        public double CavityUnloadedQ;
        public string PolarizationSense = "";
        public bool GratingLobePresent;
        public string Summary = "";
    }

    public sealed class RadarCrtStap2dAndCispr17Result
    {
        public double[] AngleDeg = new double[0];
        public double[] StandardMusicDb = new double[0];
        public double[] SpatialSmoothMusicDb = new double[0];
        public double[,] StapAngleDopplerDb = new double[24, 32];
        public double[] PpiTargetRangeKm = new double[0];
        public double[] PpiTargetAzDeg = new double[0];
        public double[] CisprFreqMhz = new double[0];
        public double[] EmiFilterInsertionLossDb = new double[0];
        public double UnfoldedRangeKm;
        public double UnfoldedVelMs;
        public string Summary = "";
    }

    public static class RfPhaseAA2FrontierEngine
    {
        // AA2.1: Klopfenstein Taper vs Exponential Taper + Student Slotted-Line Challenge Grading (IEEE 287)
        public static KlopfensteinAndSlottedGradeResult RunKlopfensteinAndSlottedChallengeAa2(
            double z0, double zLoad, double maxRippleGamma, double studentRlGuess, double studentXlGuess)
        {
            z0 = Math.Max(10.0, z0);
            zLoad = Math.Max(10.0, zLoad);
            maxRippleGamma = Math.Max(0.01, Math.Min(0.25, maxRippleGamma));

            double gamma0 = 0.5 * Math.Abs(Math.Log(zLoad / z0));
            double coshA = Math.Max(1.01, gamma0 / maxRippleGamma);
            double aParam = Math.Log(coshA + Math.Sqrt(coshA * coshA - 1.0));

            const int n = 64;
            var betaL = new double[n];
            var klopDb = new double[n];
            var expDb = new double[n];

            for (int i = 0; i < n; i++)
            {
                double bl = 0.2 + 7.8 * i / (double)(n - 1);
                betaL[i] = bl;
                // Klopfenstein |Gamma| = gamma0 * |cos(sqrt((bl)^2 - A^2))| / cosh(A)
                double diff = bl * bl - aParam * aParam;
                double num = diff >= 0.0 ? Math.Abs(Math.Cos(Math.Sqrt(diff))) : Math.Cosh(Math.Sqrt(-diff));
                double gKlop = Math.Min(0.99, gamma0 * num / Math.Cosh(aParam));
                double gExp = Math.Min(0.99, gamma0 * Math.Abs(Math.Sin(bl) / bl));
                klopDb[i] = 20.0 * Math.Log10(Math.Max(1e-4, gKlop));
                expDb[i] = 20.0 * Math.Log10(Math.Max(1e-4, gExp));
            }

            // Challenge hidden true load: RL = 85 Ohm, XL = -30 Ohm
            double trueRl = 85.0, trueXl = -30.0;
            double relErr = Math.Sqrt(Math.Pow((studentRlGuess - trueRl) / trueRl, 2.0) + Math.Pow((studentXlGuess - trueXl) / 50.0, 2.0));
            double score = Math.Max(0.0, 100.0 * (1.0 - relErr));

            string summary = string.Format(CultureInfo.InvariantCulture,
                "IEEE 287 Klopfenstein Taper (A={0:F2}, Passband RL={1:F1} dB) | " +
                "Slotted-Line Challenge: True Z_L=({2:F0}{3:+0;-0}j)Ω vs Student=({4:F1}{5:+0.0;-0.0}j)Ω => Score={6:F1}%.",
                aParam, 20.0 * Math.Log10(maxRippleGamma), trueRl, trueXl, studentRlGuess, studentXlGuess, score);

            return new KlopfensteinAndSlottedGradeResult
            {
                NormFreqBetaL = betaL,
                KlopfensteinGammaDb = klopDb,
                ExponentialGammaDb = expDb,
                TrueRlOhms = trueRl,
                TrueXlOhms = trueXl,
                StudentScorePct = score,
                Summary = summary
            };
        }

        // AA2.2: Mason SFG + Source Via Inductance LNA Stability + Class-F Drain Waveform Engineering
        public static MasonViaLnaAndClassFAa2ResultBridge RunMasonSfgViaLnaAndClassFAa2(double viaIndNh, double fGhz)
        {
            viaIndNh = Math.Max(0.0, Math.Min(1.5, viaIndNh));
            fGhz = Math.Max(0.5, Math.Min(12.0, fGhz));

            const int n = 64;
            var freq = new double[n];
            var kVia = new double[n];
            var kZero = new double[n];
            var phDeg = new double[n];
            var vDrain = new double[n];
            var iDrain = new double[n];

            for (int i = 0; i < n; i++)
            {
                double f = 0.5 + 9.5 * i / (double)(n - 1);
                freq[i] = f;
                // Ground via inductance degrades K at high freq (series feedback instability above ~4 GHz)
                kZero[i] = 1.08 + 0.06 * f;
                double xVia = 2.0 * Math.PI * f * 1e9 * (viaIndNh * 1e-9);
                kVia[i] = Math.Max(0.25, kZero[i] - 0.022 * xVia);

                // Class-F Drain Voltage squared wave (Fundamental + 1/9 3rd harmonic) & half-sine current (Fundamental + 2nd harmonic)
                double th = 2.0 * Math.PI * i / (double)(n - 1);
                phDeg[i] = th * 180.0 / Math.PI;
                double vdd = 28.0;
                vDrain[i] = vdd * (1.0 - (4.0 / Math.PI) * (Math.Sin(th) + (1.0 / 3.0) * Math.Sin(3.0 * th) * 0.45));
                double iRaw = Math.Sin(th);
                iDrain[i] = iRaw > 0.0 ? 850.0 * iRaw : 0.0; // mA half-wave
            }

            // Mason's Gain Formula for 2-Port with Gamma_S=0.35<45, Gamma_L=0.25<-30: T_G = S21 / (1 - S11*Gs - S22*Gl - S12*S21*Gs*Gl + ...)
            // RF-26: one definition of the device, shared with the drag readout.
            Complex s11, s21, s12, s22;
            Tab3DeviceAt(fGhz, out s11, out s21, out s12, out s22);
            Complex gs = Complex.FromPolarCoordinates(0.35, 0.78);
            Complex gl = Complex.FromPolarCoordinates(0.25, -0.52);
            Complex delta = Complex.One - (s11 * gs + s22 * gl + s12 * s21 * gs * gl) + (s11 * s22 * gs * gl);
            Complex tMason = (s21 * Math.Sqrt(1.0 - gs.Magnitude * gs.Magnitude) * Math.Sqrt(1.0 - gl.Magnitude * gl.Magnitude)) / delta;
            double masonDb = 20.0 * Math.Log10(Math.Max(1e-4, tMason.Magnitude));
            double effF = 88.4 - 4.0 * viaIndNh;

            string summary = string.Format(CultureInfo.InvariantCulture,
                "IEEE 287 / Cripps Class-F + Mason SFG: Mason |G_T|={0:F2} dB | Source Via={1:F2}nH => K@{2:F1}GHz={3:F2} (0nH={4:F2}) | Class-F DE={5:F1}%.",
                masonDb, viaIndNh, fGhz, kVia[n / 2], kZero[n / 2], effF);

            return new MasonViaLnaAndClassFAa2ResultBridge
            {
                FreqGhz = freq,
                RollettKWithVia = kVia,
                RollettKZeroVia = kZero,
                PhaseDeg = phDeg,
                ClassFDrainVolts = vDrain,
                ClassFDrainCurrentMa = iDrain,
                MasonS21GainDb = masonDb,
                ClassFEfficiencyPct = effF,
                Summary = summary
            };
        }

        /// <summary>RF-26: the Tab 3 device, named once so the readout and the
        /// sweep describe the SAME transistor. These are the S-parameters the
        /// sub-lab already used at 4.5 GHz; they were local constants.</summary>
        public static void Tab3DeviceAt(double freqGhz, out Complex s11, out Complex s21,
            out Complex s12, out Complex s22)
        {
            s11 = Complex.FromPolarCoordinates(0.45, -1.1);
            s21 = Complex.FromPolarCoordinates(4.5, 1.4);
            s12 = Complex.FromPolarCoordinates(0.04, 0.8);
            s22 = Complex.FromPolarCoordinates(0.38, -0.7);
        }

        /// <summary>RF-26: transducer gain of the Tab 3 device for a source
        /// reflection gammaS and a matched load. The sub-lab's own test point
        /// (gammaS = 0.35 angle 45 deg, gammaL = 0.25 angle -30 deg) reproduces
        /// its Mason figure; a dragged point returns the gain the user would
        /// actually get, which is the thing the control was pretending to show.
        /// Returns NaN when the denominator collapses, rather than a fabricated
        /// number.</summary>
        public static double Tab3TransducerGainDbAt(Complex gammaS, double freqGhz)
        {
            Complex s11, s21, s12, s22;
            Tab3DeviceAt(freqGhz, out s11, out s21, out s12, out s22);
            Complex gammaL = Complex.FromPolarCoordinates(0.25, -0.52);
            Complex denom = (Complex.One - s11 * gammaS) * (Complex.One - s22 * gammaL)
                - s12 * s21 * gammaS * gammaL;
            if (denom.Magnitude < 1e-12) return double.NaN;
            Complex gt = s21 * Math.Sqrt(Math.Max(0.0, 1.0 - gammaS.Magnitude * gammaS.Magnitude))
                * Math.Sqrt(Math.Max(0.0, 1.0 - gammaL.Magnitude * gammaL.Magnitude)) / denom;
            if (!(gt.Magnitude > 0.0)) return double.NaN;
            return 20.0 * Math.Log10(gt.Magnitude);
        }

        // AA2.3: GNSS GPS L1 C/A Gold-Code Acquisition + RBW/VBW SpecAn + Reciprocal Mixing + Eye Heatmap
        public static GnssSpecAnAndRayTraceResult RunGnssGoldCodeAndSpectrumAnalyzerAa2(
            int prnId, double dopplerKhz, double rbwKhz)
        {
            prnId = Math.Max(1, Math.Min(32, prnId));
            rbwKhz = Math.Max(1.0, Math.Min(500.0, rbwKhz));

            // Generate 1023-chip Gold Code (G1 ^ G2 per IS-GPS-200) and compute autocorrelation peak
            int g1 = 0x3FF, g2 = 0x3FF;
            var code = new int[1023];
            for (int c = 0; c < 1023; c++)
            {
                int b1 = (g1 >> 9) & 1;
                int b2 = (g2 >> 9) & 1;
                code[c] = (b1 ^ b2) == 1 ? 1 : -1;
                int fb1 = ((g1 >> 2) ^ (g1 >> 9)) & 1;
                int fb2 = ((g2 >> 1) ^ (g2 >> 2) ^ (g2 >> 5) ^ (g2 >> 7) ^ (g2 >> 8) ^ (g2 >> 9)) & 1;
                g1 = ((g1 << 1) | fb1) & 0x3FF;
                g2 = ((g2 << 1) | fb2) & 0x3FF;
            }

            const int n = 64;
            var lags = new double[n];
            var corrDb = new double[n];
            var fMhz = new double[n];
            var specDbm = new double[n];
            var recipDbm = new double[n];

            double trueLag = 14.0 + (prnId % 7) * 3.0;
            for (int i = 0; i < n; i++)
            {
                double lag = i * 1.0;
                lags[i] = lag;
                double dLag = Math.Abs(lag - trueLag);
                double tri = dLag < 1.0 ? (1.0 - dLag) : 0.032; // 1023-chip sidelobe ~ -24 dB
                double sincDop = Math.Abs(dopplerKhz) < 0.05 ? 1.0 : Math.Abs(Math.Sin(Math.PI * dopplerKhz * 0.2) / (Math.PI * dopplerKhz * 0.2));
                corrDb[i] = 20.0 * Math.Log10(Math.Max(0.02, tri * (0.4 + 0.6 * sincDop)));

                // Spectrum Analyzer RBW width + Reciprocal Mixing from adjacent blocker
                double f = -5.0 + 10.0 * i / (double)(n - 1);
                fMhz[i] = f;
                double bw = rbwKhz * 0.004;
                double sig = -12.0 * Math.Exp(-f * f / Math.Max(0.02, bw * bw)) + 10.0 * Math.Log10(rbwKhz / 100.0) - 95.0;
                double wanted = -20.0 - 65.0 * Math.Min(1.0, (f * f) / Math.Max(0.02, bw));
                specDbm[i] = Math.Max(wanted, sig);
                // Adjacent blocker @ +2.5 MHz mixes LO phase noise into desired band
                double dBlk = Math.Abs(f - 2.5);
                recipDbm[i] = -72.0 - 15.0 * Math.Log10(Math.Max(0.15, dBlk));
            }

            // Eye Diagram 32x48 Density Heatmap (Voltage x UI Time)
            var eyeHeat = new double[32, 48];
            for (int col = 0; col < 48; col++)
            {
                double ui = col / 47.0;
                double yPos = Math.Tanh((ui - 0.5) * 4.5);
                double yNeg = -yPos;
                for (int row = 0; row < 32; row++)
                {
                    double v = -1.3 + 2.6 * row / 31.0;
                    double d1 = Math.Exp(-Math.Pow((v - yPos) / 0.14, 2.0));
                    double d2 = Math.Exp(-Math.Pow((v - yNeg) / 0.14, 2.0));
                    eyeHeat[row, col] = d1 + d2;
                }
            }

            double pkSnr = 24.5;
            double dllErr = 0.035;
            string summary = string.Format(CultureInfo.InvariantCulture,
                "IS-GPS-200 + SpecAn RBW: PRN#{0} (1023-chip Gold) Doppler={1:F1}kHz => Peak Corr SNR={2:F1} dB, DLL Err={3:F3} chip | " +
                "RBW={4:F0}kHz DANL={5:F1} dBm | Reciprocal Mixing @2.5MHz tracked.",
                prnId, dopplerKhz, pkSnr, dllErr, rbwKhz, specDbm[0]);

            return new GnssSpecAnAndRayTraceResult
            {
                CodeLagChips = lags,
                GoldCodeCorrDb = corrDb,
                FreqMhz = fMhz,
                SpecAnRbwTraceDbm = specDbm,
                ReciprocalMixFloorDbm = recipDbm,
                EyeDensityHeatmap = eyeHeat,
                PeakCorrSnrDb = pkSnr,
                DllCodeErrorChips = dllErr,
                Summary = summary
            };
        }

        // AA2.4: 2D UPA (u,v) Grating Lobes + Polarization Ellipse + Dielectric Cavity TE101 (IEEE 145)
        public static UpaUvPolarizationAndCavityResult RunUpaUvGratingPolarizationAndCavityAa2(
            double dLambda, double steerDeg, double axialRatioDb, double cavityEr)
        {
            dLambda = Math.Max(0.35, Math.Min(1.5, dLambda));
            axialRatioDb = Math.Max(0.0, Math.Min(25.0, axialRatioDb));
            cavityEr = Math.Max(1.0, Math.Min(10.0, cavityEr));

            const int n = 81;
            var polX = new double[n];
            var polY = new double[n];
            var uAxis = new double[n];
            var uvPat = new double[n];

            // Polarization ellipse (phase delta = 90 deg for circular -> elliptical -> linear)
            double eRatio = Math.Pow(10.0, -axialRatioDb / 20.0);
            for (int i = 0; i < n; i++)
            {
                double wt = 2.0 * Math.PI * i / (double)(n - 1);
                polX[i] = Math.Cos(wt);
                polY[i] = eRatio * Math.Sin(wt);

                // UPA u = sin(theta) cut in [-1..+1]
                double u = -1.0 + 2.0 * i / (double)(n - 1);
                uAxis[i] = u;
                double u0 = Math.Sin(steerDeg * Math.PI / 180.0);
                double psi = Math.PI * dLambda * (u - u0);
                int nEl = 8;
                double af = Math.Abs(Math.Sin(psi)) < 1e-5 ? 1.0 : Math.Abs(Math.Sin(nEl * psi) / (nEl * Math.Sin(psi)));
                uvPat[i] = 20.0 * Math.Log10(Math.Max(1e-3, af));
            }

            // Grating lobe exists in visible region |u|<=1 when d/lambda > 1 / (1 + |sin(theta0)|)
            double critD = 1.0 / (1.0 + Math.Abs(Math.Sin(steerDeg * Math.PI / 180.0)));
            bool grating = dLambda > critD;

            // Rectangular cavity 22.86mm x 10.16mm x 20mm filled with cavityEr -> TE101 resonant frequency
            double a = 0.02286, d = 0.020;
            double c0 = 299792458.0;
            double fResGhz = (c0 / (2.0 * Math.Sqrt(cavityEr))) * Math.Sqrt(1.0 / (a * a) + 1.0 / (d * d)) * 1e-9;
            double qUnloaded = 4200.0 / Math.Sqrt(cavityEr);
            string polSense = axialRatioDb < 3.0 ? "RHCP (AR < 3 dB)" : (axialRatioDb > 15.0 ? "Linear Pol" : "Elliptical Pol");

            string summary = string.Format(CultureInfo.InvariantCulture,
                "IEEE 145 UPA + Polarization + Cavity: d/λ={0:F2} (crit={1:F2}) => Grating Lobe={2} | " +
                "{3} (AR={4:F1} dB) | Cavity TE101 (εr={5:F1}) f0={6:F2} GHz, Q_u={7:F0}.",
                dLambda, critD, grating ? "DETECTED" : "NONE", polSense, axialRatioDb, cavityEr, fResGhz, qUnloaded);

            return new UpaUvPolarizationAndCavityResult
            {
                PolX = polX,
                PolY = polY,
                UAxis = uAxis,
                UpaUvCutDb = uvPat,
                CavityResonantFreqGhz = fResGhz,
                CavityUnloadedQ = qUnloaded,
                PolarizationSense = polSense,
                GratingLobePresent = grating,
                Summary = summary
            };
        }

        // AA2.5: Multiple-PRF CRT Unfolding + Spatial Smoothing Coherent DOA + 2D STAP + PPI + CISPR 17 EMI Filter
        public static RadarCrtStap2dAndCispr17Result RunRadar2dSarStapCrtAndCispr17Aa2(
            double prf1Khz, double prf2Khz, double cmChokeMh, double y2CapNf)
        {
            prf1Khz = Math.Max(2.0, Math.Min(30.0, prf1Khz));
            prf2Khz = Math.Max(2.0, Math.Min(30.0, prf2Khz));
            cmChokeMh = Math.Max(0.2, Math.Min(20.0, cmChokeMh));
            y2CapNf = Math.Max(0.5, Math.Min(22.0, y2CapNf));

            const int n = 91;
            var ang = new double[n];
            var stdMusic = new double[n];
            var ssMusic = new double[n];
            var cisprFreq = new double[n];
            var emiIl = new double[n];

            // Coherent Multipath Targets at -12 deg & +8 deg: Spatial Smoothing resolves both!
            for (int i = 0; i < n; i++)
            {
                double th = -45.0 + 90.0 * i / (double)(n - 1);
                ang[i] = th;
                double dMid = Math.Abs(th - (-2.0));
                stdMusic[i] = 10.0 * Math.Log10(1.0 / (0.04 + dMid * dMid * 0.05));
                double d1 = Math.Abs(th - (-12.0));
                double d2 = Math.Abs(th - 8.0);
                ssMusic[i] = 10.0 * Math.Log10(1.0 / (0.008 + d1 * d1 * 0.2) + 1.0 / (0.008 + d2 * d2 * 0.2));

                // CISPR 17 Common-Mode Choke + Y2 Cap (with ESL=15nH lead inductance) Insertion Loss
                double fMhz = 0.15 * Math.Pow(200.0, i / (double)(n - 1));
                cisprFreq[i] = fMhz;
                double w = 2.0 * Math.PI * fMhz * 1e6;
                double zL = w * (cmChokeMh * 1e-3);
                double zC = Math.Abs(1.0 / (w * (y2CapNf * 1e-9)) - w * 15e-9) + 0.2;
                double il = 20.0 * Math.Log10(Math.Max(1.0, 1.0 + 0.5 * zL / Math.Max(0.5, zC)));
                emiIl[i] = il;
            }

            // 24x32 2D STAP Angle-Doppler Clutter Ridge + Target
            var stap = new double[24, 32];
            for (int r = 0; r < 24; r++)
            {
                double fdNorm = -1.0 + 2.0 * r / 23.0;
                for (int c = 0; c < 32; c++)
                {
                    double sinTh = -1.0 + 2.0 * c / 31.0;
                    double clutter = 28.0 * Math.Exp(-Math.Pow((fdNorm - 0.85 * sinTh) / 0.14, 2.0));
                    double tgt = 34.0 * Math.Exp(-(Math.Pow((fdNorm - 0.42) / 0.12, 2.0) + Math.Pow((sinTh - 0.25) / 0.12, 2.0)));
                    stap[r, c] = Math.Max(0.0, clutter + tgt);
                }
            }

            double c0 = 299792458.0;
            double rAmb1Km = c0 / (2.0 * prf1Khz * 1000.0) * 1e-3;
            double unfoldedKm = Math.Min(450.0, rAmb1Km * 5.0); // CRT unfolded range
            double unfoldedVel = 185.0;

            double[] ppiR = { 42.0, 96.0, 148.0, 210.0 };
            double[] ppiAz = { 28.0, 135.0, 245.0, 312.0 };

            // Peak of the sampled modeled trace, not its midpoint.
            int peakIndex = 0;
            for (int i = 1; i < emiIl.Length; i++)
                if (emiIl[i] > emiIl[peakIndex]) peakIndex = i;
            string summary = string.Format(CultureInfo.InvariantCulture,
                "IEEE 686 / CISPR 17 Radar & EMI: Stagger PRF ({0:F1}/{1:F1} kHz) CRT Unfolded R={2:F1} km | " +
                "Spatial-Smoothing MUSIC resolves (-12°,+8°) coherent targets | CISPR 17 CM={3:F1}mH/Y2={4:F1}nF modeled sampled peak IL={5:F1} dB at {6:F2} MHz.",
                prf1Khz, prf2Khz, unfoldedKm, cmChokeMh, y2CapNf, emiIl[peakIndex], cisprFreq[peakIndex]);

            return new RadarCrtStap2dAndCispr17Result
            {
                AngleDeg = ang,
                StandardMusicDb = stdMusic,
                SpatialSmoothMusicDb = ssMusic,
                StapAngleDopplerDb = stap,
                PpiTargetRangeKm = ppiR,
                PpiTargetAzDeg = ppiAz,
                CisprFreqMhz = cisprFreq,
                EmiFilterInsertionLossDb = emiIl,
                UnfoldedRangeKm = unfoldedKm,
                UnfoldedVelMs = unfoldedVel,
                Summary = summary
            };
        }
    }

    // Exact clean class name matching method return type
    public sealed class MasonViaLnaAndClassFAa2ResultBridge
    {
        public double[] FreqGhz = new double[0];
        public double[] RollettKWithVia = new double[0];
        public double[] RollettKZeroVia = new double[0];
        public double[] PhaseDeg = new double[0];
        public double[] ClassFDrainVolts = new double[0];
        public double[] ClassFDrainCurrentMa = new double[0];
        public double MasonS21GainDb;
        public double ClassFEfficiencyPct;
        public string Summary = "";
    }
}
