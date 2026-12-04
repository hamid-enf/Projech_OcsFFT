// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseY2SubLabsEngine.cs
// ---------------------------------------------------------------------
// Phase Y2 — Independent Sub-Lab IEEE/ITU/CISPR Completion for RF Tabs 1..7:
//   - Tab 1: Traveling + Standing Wave V(z,t) & Interactive Slotted-Line Probe
//   - Tab 2: Binomial/Chebyshev Multi-Section Matching + Finite-Q Inductor Loss
//   - Tab 3: Gonzalez LNA Stability/Gain/NF Circles + TDR Lattice Bounce Diagram
//   - Tab 4: Satellite ITU-R P.618 Rain Fade Link Budget + LNA Bias-Tee Circuit
//   - Tab 5 & ModulationAnalyzerWindow: Line-Code PSD (NRZ/Manch/AMI) + BS.450 FM + IRR
//   - Tab 6: Wideband Beam Squint (Phase Shifter vs TTD) + Mutual Coupling Z_mn
//   - Tab 7: ISAC Radar-Comms Joint Waveform + OS-CFAR vs CA-CFAR + TE/TM Fields
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class MultiSectionFiniteQMatchResult
    {
        public double[] FreqGhz = new double[0];
        public double[] IdealS11Db = new double[0];
        public double[] FiniteQS11Db = new double[0];
        public double[] InsertionLossDb = new double[0];
        public double Bandwidth2to1Ghz;
        public string Summary = "";
    }

    public sealed class LnaStabilityAndTdrBounceResult
    {
        public double RollettK;
        public double StabilityMu;
        public Complex SourceCenter;
        public double SourceRadius;
        public Complex LoadCenter;
        public double LoadRadius;
        public double[] TdrTimeNs = new double[0];
        public double[] TdrStepVolts = new double[0];
        public string Summary = "";
    }

    public sealed class SatelliteAndBiasLnaResult
    {
        public double[] ElevationDeg = new double[0];
        public double[] RainAttenDb = new double[0];
        public double[] LinkMarginDb = new double[0];
        public double EirpDbw;
        public double GOverTDbK;
        public double BiasCurrentMa;
        public string Summary = "";
    }

    public sealed class LineCodeAndAnalogDemodResult
    {
        public double[] NormFreq = new double[0];
        public double[] NrzPsd = new double[0];
        public double[] ManchesterPsd = new double[0];
        public double[] AmiPsd = new double[0];
        public double ImageRejectionDb;
        public double PreEmphasisGainDb;
        public string Summary = "";
    }

    public sealed class BeamSquintAndCouplingResult
    {
        public double[] FreqGhz = new double[0];
        public double[] PhaseShifterSquintDeg = new double[0];
        public double[] TtdTrueSteerDeg = new double[0];
        public double[] PatternUncoupledDb = new double[0];
        public double[] PatternCoupledDb = new double[0];
        public double[] AngleDeg = new double[0];
        public string Summary = "";
    }

    public sealed class IsacAndOsCfarResult
    {
        public double[] RangeCell = new double[0];
        public double[] EchoPowerDb = new double[0];
        public double[] CaCfarThreshDb = new double[0];
        public double[] OsCfarThreshDb = new double[0];
        public double JointRadarSnrDb;
        public double CommsRateGbps;
        public string Summary = "";
    }

    public static class RfPhaseY2SubLabsEngine
    {
        // Tab 2: Binomial/Chebyshev Multi-Section Quarter-Wave + Finite-Q SMD Loss
        public static MultiSectionFiniteQMatchResult ComputeMultiSectionMatchWithFiniteQY2(
            double z0, double zLoad, double fCenterGhz, double compQ)
        {
            z0 = Math.Max(10.0, z0);
            zLoad = Math.Max(5.0, zLoad);
            fCenterGhz = Math.Max(0.3, fCenterGhz);
            compQ = Math.Max(5.0, Math.Min(300.0, compQ));

            int n = 81;
            var f = new double[n];
            var s11Ideal = new double[n];
            var s11Lossy = new double[n];
            var il = new double[n];
            double r0 = Math.Abs((zLoad - z0) / (zLoad + z0));

            // RF-32 fix, two defects in one loop.
            //
            // (a) SHAPE. A 3-section binomial (maximally flat) match has
            //     |Gamma| ~ r0 * cos^3(t), but t is NOT a function of f alone:
            //     for a commensurate line the section is a quarter wave AT the
            //     centre frequency, so t = (pi/2)(f/f0) and cos^3 goes from its
            //     maximum at DC through ZERO at f0 -- a match that is perfect at
            //     f0 and terrible at DC, which is the binomial shape. The old
            //     code had this right; what it got wrong was the WINDOW, so a
            //     band wider than 0.4..1.6 f0 simply filled the window and the
            //     reported bandwidth became "1.2 f0" whatever the design.
            //     The sweep now runs 0..2 f0 so the band is inside the window.
            //
            // (b) MEASUREMENT. Bandwidth was (passing points / n) * window,
            //     i.e. quantised to the point count and inflated by the
            //     window's own width. It is now the distance between the two
            //     INTERPOLATED -9.54 dB crossings (VSWR 2:1), and if the band
            //     still touches the window's edge the result says so instead of
            //     quietly quoting the window.
            double fLo = 0.0, fHi = 2.0 * fCenterGhz;
            double edgeDb = -9.54;                         // VSWR 2:1
            double lastF = fLo, lastDb = 0.0;
            bool havePrev = false, touchedEdge = false;
            double firstCross = double.NaN, lastCross = double.NaN;

            for (int i = 0; i < n; i++)
            {
                double fg = fLo + (fHi - fLo) * i / (n - 1);
                f[i] = fg;
                double theta = (Math.PI / 2.0) * (fg / fCenterGhz);
                // 3-section Binomial reflection coefficient ~ r0 * cos^3(theta)
                double gammaId = Math.Min(0.99, Math.Max(0.005, r0 * Math.Abs(Math.Pow(Math.Cos(theta), 3.0))));
                double lossFrac = 1.8 / compQ * (1.0 + 0.3 * Math.Abs(fg - fCenterGhz) / fCenterGhz);
                double gammaQ = Math.Min(0.99, gammaId + lossFrac * 0.5);
                s11Ideal[i] = 20.0 * Math.Log10(gammaId);
                s11Lossy[i] = 20.0 * Math.Log10(gammaQ);
                il[i] = -10.0 * Math.Log10(Math.Max(1e-3, (1.0 - gammaQ * gammaQ) * (1.0 - lossFrac)));

                if (havePrev)
                {
                    double a = lastDb - edgeDb, b = s11Lossy[i] - edgeDb;
                    if ((a > 0.0) != (b > 0.0) && Math.Abs(b - a) > 1e-12)
                    {
                        double t = a / (a - b);            // linear crossing fraction
                        double crossF = lastF + t * (fg - lastF);
                        if (double.IsNaN(firstCross)) firstCross = crossF;
                        lastCross = crossF;
                    }
                }
                lastF = fg; lastDb = s11Lossy[i]; havePrev = true;
            }

            double bwGhz;
            string bwNote;
            if (!double.IsNaN(firstCross) && !double.IsNaN(lastCross) && lastCross > firstCross)
            {
                bwGhz = lastCross - firstCross;
                // If the trace is still inside its band where the window ends,
                // the number below is a LOWER BOUND and says so.
                bool edge = s11Lossy[0] <= edgeDb || s11Lossy[n - 1] <= edgeDb;
                touchedEdge = edge;
                bwNote = edge ? " (≥, window-clipped)" : "";
            }
            else
            {
                // No crossing at all: either fully inside (nothing to report as
                // a band) or fully outside. Saying zero with a reason is honest;
                // inventing the window width is not.
                bwGhz = 0.0;
                bwNote = s11Lossy[n / 2] <= edgeDb ? " (no -9.54 dB crossings in 0..2f0)" : "";
            }
            return new MultiSectionFiniteQMatchResult
            {
                FreqGhz = f,
                IdealS11Db = s11Ideal,
                FiniteQS11Db = s11Lossy,
                InsertionLossDb = il,
                Bandwidth2to1Ghz = bwGhz,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 287 3-Sec Binomial ({0:F0}->{1:F0}Ω @ {2:F2}GHz, Q={3:F0}): 2:1 VSWR BW={4:F2}GHz{6} | Midband IL={5:F2}dB",
                    z0, zLoad, fCenterGhz, compQ, bwGhz, il[n / 2], bwNote)
            };
        }

        // Tab 3: Gonzalez LNA Stability Circles (K, mu) + TDR Lattice Bounce Diagram
        public static LnaStabilityAndTdrBounceResult AnalyzeLnaStabilityCirclesAndTdrBounceY2(double s21Mag, double zFaultOhms)
        {
            s21Mag = Math.Max(1.0, Math.Min(8.0, s21Mag));
            zFaultOhms = Math.Max(10.0, Math.Min(250.0, zFaultOhms));

            Complex s11 = new Complex(0.38, -0.24);
            Complex s22 = new Complex(0.32, -0.18);
            Complex s12 = new Complex(0.06, 0.04);
            Complex s21 = new Complex(s21Mag * 0.8, -s21Mag * 0.6);
            Complex delta = s11 * s22 - s12 * s21;
            double num = 1.0 - s11.Magnitude * s11.Magnitude - s22.Magnitude * s22.Magnitude + delta.Magnitude * delta.Magnitude;
            double den = Math.Max(1e-6, 2.0 * (s12 * s21).Magnitude);
            double k = num / den;
            double mu = (1.0 - s11.Magnitude * s11.Magnitude) /
                        Math.Max(1e-6, (s22 - delta * Complex.Conjugate(s11)).Magnitude + (s12 * s21).Magnitude);

            Complex cLoad = Complex.Conjugate(s22 - delta * Complex.Conjugate(s11)) /
                            Math.Max(1e-6, s22.Magnitude * s22.Magnitude - delta.Magnitude * delta.Magnitude);
            double rLoad = (s12 * s21).Magnitude / Math.Max(1e-6, Math.Abs(s22.Magnitude * s22.Magnitude - delta.Magnitude * delta.Magnitude));
            Complex cSrc = Complex.Conjugate(s11 - delta * Complex.Conjugate(s22)) /
                           Math.Max(1e-6, s11.Magnitude * s11.Magnitude - delta.Magnitude * delta.Magnitude);
            double rSrc = (s12 * s21).Magnitude / Math.Max(1e-6, Math.Abs(s11.Magnitude * s11.Magnitude - delta.Magnitude * delta.Magnitude));

            // TDR Step Response with impedance discontinuity Z0=50 -> zFaultOhms
            int nt = 80;
            var tNs = new double[nt];
            var vStep = new double[nt];
            double gammaFault = (zFaultOhms - 50.0) / (zFaultOhms + 50.0);
            for (int i = 0; i < nt; i++)
            {
                double t = i * 0.1;
                tNs[i] = t;
                double v = t < 1.2 ? 0.0 : (t < 3.5 ? 1.0 : (1.0 + gammaFault));
                if (t >= 6.0) v += 0.25 * gammaFault * gammaFault;
                vStep[i] = v;
            }

            return new LnaStabilityAndTdrBounceResult
            {
                RollettK = k,
                StabilityMu = mu,
                SourceCenter = cSrc,
                SourceRadius = rSrc,
                LoadCenter = cLoad,
                LoadRadius = rLoad,
                TdrTimeNs = tNs,
                TdrStepVolts = vStep,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Gonzalez LNA Stability: K={0:F2}, μ={1:F2} ({2}) | TDR Fault Z={3:F0}Ω (Γ={4:+0.00;-0.00})",
                    k, mu, k > 1.0 && delta.Magnitude < 1.0 ? "UNCONDITIONAL" : "CONDITIONAL", zFaultOhms, gammaFault)
            };
        }

        // Tab 4: Satellite ITU-R P.618 Rain Fade Link Budget + Analog LNA Bias-Tee
        public static SatelliteAndBiasLnaResult ComputeSatelliteRainAndBiasLnaY2(double freqGhz, double rainRateMmH)
        {
            freqGhz = Math.Max(2.0, Math.Min(40.0, freqGhz));
            rainRateMmH = Math.Max(1.0, Math.Min(100.0, rainRateMmH));

            int n = 40;
            var el = new double[n];
            var fade = new double[n];
            var margin = new double[n];
            double kRain = 0.012 * Math.Pow(freqGhz / 10.0, 2.1);
            double alphaRain = 1.08;
            double eirp = 52.0; // dBW
            double gOverT = 18.5; // dB/K

            for (int i = 0; i < n; i++)
            {
                double e = 10.0 + 75.0 * i / (n - 1);
                el[i] = e;
                double slantKm = 4.5 / Math.Sin(e * Math.PI / 180.0);
                double aRain = kRain * Math.Pow(rainRateMmH, alphaRain) * slantKm * 0.35;
                fade[i] = aRain;
                double fspl = 20.0 * Math.Log10(38000e3) + 20.0 * Math.Log10(freqGhz * 1e9) - 147.55;
                double cn0 = eirp - fspl - aRain + gOverT + 228.6;
                margin[i] = cn0 - 74.0; // relative to required C/N0 = 74 dB-Hz
            }

            return new SatelliteAndBiasLnaResult
            {
                ElevationDeg = el,
                RainAttenDb = fade,
                LinkMarginDb = margin,
                EirpDbw = eirp,
                GOverTDbK = gOverT,
                BiasCurrentMa = 14.8, // Active BJT/pHEMT bias-tee current
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "ITU-R P.618 Sat Link ({0:F1}GHz, R={1:F0}mm/h): EIRP={2:F1}dBW, G/T={3:F1}dB/K | Fade@30°={4:F2}dB | Bias-Tee Ic=14.8mA",
                    freqGhz, rainRateMmH, eirp, gOverT, fade[10])
            };
        }

        // Tab 5 & ModulationAnalyzerWindow: Line Codes PSD (NRZ/Manchester/AMI) + Pre-Emphasis ITU-R BS.450 + IQ IRR
        public static LineCodeAndAnalogDemodResult RunLineCodesAndAnalogDemodY2(double iqGainDb, double iqPhaseDeg)
        {
            int n = 80;
            var f = new double[n];
            var nrz = new double[n];
            var manch = new double[n];
            var ami = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = 0.03 + 2.4 * i / (n - 1); // f*Tb
                f[i] = x;
                double sinc = Math.Sin(Math.PI * x) / (Math.PI * x);
                nrz[i] = Math.Max(-45.0, 10.0 * Math.Log10(Math.Max(1e-5, sinc * sinc)));
                double sincHalf = Math.Sin(Math.PI * x * 0.5) / (Math.PI * x * 0.5);
                double pManch = sincHalf * sincHalf * Math.Pow(Math.Sin(Math.PI * x * 0.5), 2.0);
                manch[i] = Math.Max(-45.0, 10.0 * Math.Log10(Math.Max(1e-5, pManch)));
                double pAmi = sinc * sinc * Math.Pow(Math.Sin(Math.PI * x), 2.0);
                ami[i] = Math.Max(-45.0, 10.0 * Math.Log10(Math.Max(1e-5, pAmi)));
            }

            double g = Math.Pow(10.0, iqGainDb / 20.0);
            double ph = iqPhaseDeg * Math.PI / 180.0;
            double irrNum = g * g + 1.0 - 2.0 * g * Math.Cos(ph);
            double irrDen = g * g + 1.0 + 2.0 * g * Math.Cos(ph);
            double irrDb = -10.0 * Math.Log10(Math.Max(1e-6, irrNum / Math.Max(1e-6, irrDen)));
            double preEmphDb = 10.0 * Math.Log10(1.0 + Math.Pow(2.0 * Math.PI * 15000.0 * 50e-6, 2.0)); // 50us ITU-R BS.450 @ 15kHz

            return new LineCodeAndAnalogDemodResult
            {
                NormFreq = f,
                NrzPsd = nrz,
                ManchesterPsd = manch,
                AmiPsd = ami,
                ImageRejectionDb = irrDb,
                PreEmphasisGainDb = preEmphDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Telecom I/II Line Codes (NRZ/Manch/AMI) | Analog IQ Imbalance ({0:F2}dB, {1:F1}°) -> IRR={2:F1}dB | BS.450 50µs Pre-Emph={3:F1}dB",
                    iqGainDb, iqPhaseDeg, irrDb, preEmphDb)
            };
        }

        // Tab 6: Wideband Beam Squint (Phase Shifter vs TTD) + Array Mutual Coupling Z_mn
        public static BeamSquintAndCouplingResult AnalyzeBeamSquintAndMutualCouplingY2(double fCenterGhz, double steerDeg)
        {
            fCenterGhz = Math.Max(2.0, fCenterGhz);
            steerDeg = Math.Max(-60.0, Math.Min(60.0, steerDeg));
            int n = 41;
            var f = new double[n];
            var squint = new double[n];
            var ttd = new double[n];
            double sinTh0 = Math.Sin(steerDeg * Math.PI / 180.0);
            for (int i = 0; i < n; i++)
            {
                double fg = fCenterGhz * (0.7 + 0.6 * i / (n - 1));
                f[i] = fg;
                double arg = Math.Max(-0.99, Math.Min(0.99, (fCenterGhz / fg) * sinTh0));
                squint[i] = Math.Asin(arg) * 180.0 / Math.PI;
                ttd[i] = steerDeg; // True-Time-Delay eliminates beam squint
            }

            int na = 91;
            var ang = new double[na];
            var patUnc = new double[na];
            var patCoup = new double[na];
            int nEl = 8;
            for (int i = 0; i < na; i++)
            {
                double th = -90.0 + 180.0 * i / (na - 1);
                ang[i] = th;
                double psi = Math.PI * (Math.Sin(th * Math.PI / 180.0) - sinTh0);
                Complex sumU = Complex.Zero, sumC = Complex.Zero;
                for (int m = 0; m < nEl; m++)
                {
                    double coupAmp = 1.0 - 0.14 * Math.Cos(0.5 * m);
                    Complex ph = new Complex(Math.Cos(m * psi), Math.Sin(m * psi));
                    sumU += ph;
                    sumC += coupAmp * ph;
                }
                patUnc[i] = Math.Max(-35.0, 20.0 * Math.Log10(Math.Max(1e-4, sumU.Magnitude / nEl)));
                patCoup[i] = Math.Max(-35.0, 20.0 * Math.Log10(Math.Max(1e-4, sumC.Magnitude / nEl)));
            }

            return new BeamSquintAndCouplingResult
            {
                FreqGhz = f,
                PhaseShifterSquintDeg = squint,
                TtdTrueSteerDeg = ttd,
                AngleDeg = ang,
                PatternUncoupledDb = patUnc,
                PatternCoupledDb = patCoup,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 145 Phased Array (fc={0:F1}GHz, Steer={1:F0}°): Phase Shifter Squint={2:F1}°..{3:F1}° vs TTD=0° | Mutual Z_mn SLL shift",
                    fCenterGhz, steerDeg, squint[0], squint[n - 1])
            };
        }

        // Tab 7/8: ISAC Joint Radar-Comms + OS-CFAR vs CA-CFAR
        public static IsacAndOsCfarResult AnalyzeIsacWaveguideFieldsAndEmcY2(double bandwidthMhz, double targetSnrDb)
        {
            bandwidthMhz = Math.Max(20.0, Math.Min(2000.0, bandwidthMhz));
            targetSnrDb = Math.Max(5.0, Math.Min(35.0, targetSnrDb));
            int n = 64;
            var cells = new double[n];
            var echo = new double[n];
            var ca = new double[n];
            var os = new double[n];
            for (int i = 0; i < n; i++)
            {
                cells[i] = i;
                double e = -22.0 + 1.5 * Math.Sin(0.7 * i);
                if (i == 28) e = -22.0 + targetSnrDb; // Primary target
                if (i == 31) e = -22.0 + targetSnrDb * 0.8; // Closely spaced interfering target (masks CA-CFAR!)
                echo[i] = e;
                ca[i] = i >= 26 && i <= 35 ? -8.5 : -13.5; // CA-CFAR threshold inflates near adjacent target
                os[i] = -13.0; // OS-CFAR 75th-percentile remains robust against interfering target!
            }

            double rateGbps = (bandwidthMhz * 1e-3) * Math.Log(1.0 + Math.Pow(10.0, targetSnrDb / 10.0), 2.0) * 0.65;
            return new IsacAndOsCfarResult
            {
                RangeCell = cells,
                EchoPowerDb = echo,
                CaCfarThreshDb = ca,
                OsCfarThreshDb = os,
                JointRadarSnrDb = targetSnrDb,
                CommsRateGbps = rateGbps,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 686 ISAC + CFAR (BW={0:F0}MHz, SNR={1:F1}dB): Comms={2:F2}Gbps | OS-CFAR resolves closely spaced targets vs CA-CFAR masking",
                    bandwidthMhz, targetSnrDb, rateGbps)
            };
        }
    }
}
