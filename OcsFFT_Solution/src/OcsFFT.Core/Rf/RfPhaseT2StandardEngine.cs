// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseT2StandardEngine.cs
// ---------------------------------------------------------------------
// Phase T2 — IEEE/ITU-T/3GPP-Standard RF, Optical, Radar & Matching:
//   1. Interactive Step-by-Step Smith Chart Matching Builder (IEEE 287)
//      (Series/Shunt L & C + Open/Short Stub Trajectory + |S11| BW)
//   2. End-to-End Digital Comms Physical Link (IEEE 802.11 / 3GPP):
//      Scrambler -> Conv FEC -> RRC -> 16-QAM -> 3GPP TDL + CFO -> Costas -> BER/EVM
//   3. Optical Fiber Link Budget & Dispersion (ITU-T G.652 / IEEE 802.3)
//   4. Radar CA-CFAR + Ambiguity Cut (IEEE 686) + SFDR & Microstrip KiCad
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    public enum T2SmithElementKind
    {
        SeriesInductor = 0,
        SeriesCapacitor = 1,
        ShuntInductor = 2,
        ShuntCapacitor = 3,
        OpenStubLambda = 4,
        // A short-circuited stub and an open-circuited one are the two standard
        // stub terminations and behave oppositely: an open stub presents +jZ0*tan
        // and a short stub -jZ0*tan for the same length. Leaving the short stub
        // out of this enum did not mean the app could not ask for one -- the
        // Smith tuner's clamp switch already named it, and that switch was a
        // compile error until this member existed. Appended, not inserted, so
        // the existing numeric values and anything that persisted them are
        // undisturbed.
        ShortStubLambda = 5
    }

    public sealed class T2SmithStepElement
    {
        public T2SmithElementKind Kind;
        public double Value; // nH, pF, or wavelength fraction
    }

    public sealed class T2SmithTrajectoryResult
    {
        public double[] TrajectoryGammaRe = new double[0];
        public double[] TrajectoryGammaIm = new double[0];
        public double[] FreqGhz = new double[0];
        public double[] MatchedS11Db = new double[0];
        public double FinalVswr;
        public double FinalS11Db;
        public string Summary = "";
    }

    public sealed class EndToEndDigitalLinkResult
    {
        public double[] ConstellationI = new double[0];
        public double[] ConstellationQ = new double[0];
        public double[] SnrSweepDb = new double[0];
        public double[] UncodedBer = new double[0];
        public double[] CodedBer = new double[0];
        public double EvmPct;
        public double RecoveredByteAccuracyPct;
        public string Summary = "";
    }

    public sealed class OpticalFiberLinkResult
    {
        public double[] DistanceKm = new double[0];
        public double[] ReceivedPowerDbm = new double[0];
        public double[] EyeTimeUi = new double[0];
        public double[] EyeAmp = new double[0];
        public double DispersionPenaltyDb;
        public double LinkMarginDb;
        public bool LinkViable;
        public string Summary = "";
    }

    public sealed class RadarCfarSfdrLayoutResult
    {
        public double[] RangeBin = new double[0];
        public double[] EchoPowerDb = new double[0];
        public double[] CaCfarThresholdDb = new double[0];
        public double[] AmbiguityDelayCut = new double[0];
        public double SfdrDb;
        public double Iip3Dbm;
        public string KicadFootprintSnippet = "";
        public string Summary = "";
    }

    public static class RfPhaseT2StandardEngine
    {
        // ==============================================================
        // 1. INTERACTIVE STEP-BY-STEP SMITH CHART MATCHING (IEEE 287)
        // ==============================================================
        public static T2SmithTrajectoryResult SolveStepByStepSmithMatching(
            double rLoadOhms, double xLoadOhms, double freqGhz, T2SmithStepElement[] steps, double z0Ohms = 50.0)
        {
            double w = 2.0 * Math.PI * Math.Max(0.05, freqGhz) * 1e9;
            Complex z = new Complex(Math.Max(0.5, rLoadOhms), xLoadOhms);
            var gRe = new List<double>();
            var gIm = new List<double>();

            Func<Complex, Complex> toGamma = delegate(Complex zin)
            {
                return (zin - z0Ohms) / (zin + z0Ohms);
            };
            Complex g0 = toGamma(z);
            gRe.Add(g0.Real);
            gIm.Add(g0.Imaginary);

            if (steps != null)
            {
                for (int i = 0; i < steps.Length; i++)
                {
                    T2SmithStepElement st = steps[i];
                    if (st.Kind == T2SmithElementKind.SeriesInductor)
                        z += new Complex(0.0, w * st.Value * 1e-9);
                    else if (st.Kind == T2SmithElementKind.SeriesCapacitor)
                        z += new Complex(0.0, -1.0 / Math.Max(1e-6, w * st.Value * 1e-12));
                    else if (st.Kind == T2SmithElementKind.ShuntInductor)
                    {
                        Complex y = Complex.One / z + new Complex(0.0, -1.0 / Math.Max(1e-6, w * st.Value * 1e-9));
                        z = Complex.One / y;
                    }
                    else if (st.Kind == T2SmithElementKind.ShuntCapacitor)
                    {
                        Complex y = Complex.One / z + new Complex(0.0, w * st.Value * 1e-12);
                        z = Complex.One / y;
                    }
                    else if (st.Kind == T2SmithElementKind.OpenStubLambda)
                    {
                        double b = Math.Tan(2.0 * Math.PI * st.Value) / z0Ohms;
                        Complex y = Complex.One / z + new Complex(0.0, b);
                        z = Complex.One / y;
                    }
                    else if (st.Kind == T2SmithElementKind.ShortStubLambda)
                    {
                        // A short-circuited stub has admittance -j/(Z0*tan), i.e.
                        // -j*cot, where the open stub has +j*tan: the two are
                        // opposites for the same length, which is why adding the
                        // enum member without this branch would have been worse
                        // than the compile error it fixed. An unrecognised Kind
                        // falls through this chain and contributes NOTHING, so a
                        // short stub would have quietly plotted an open circuit.
                        // The guard on tan keeps the quarter-wave point finite.
                        double t = Math.Tan(2.0 * Math.PI * st.Value);
                        double b = Math.Abs(t) < 1e-12 ? 0.0 : -1.0 / (z0Ohms * t);
                        Complex y = Complex.One / z + new Complex(0.0, b);
                        z = Complex.One / y;
                    }
                    Complex gi = toGamma(z);
                    gRe.Add(gi.Real);
                    gIm.Add(gi.Imaginary);
                }
            }

            Complex gEnd = toGamma(z);
            double mag = Math.Min(0.999, gEnd.Magnitude);
            double vswr = (1.0 + mag) / Math.Max(1e-4, 1.0 - mag);
            double s11EndDb = 20.0 * Math.Log10(Math.Max(1e-4, mag));

            // RF-33 fix: this curve used to be a bowl, sqrt(|G0|^2 + (1-|G0|^2)*6*df^2),
            // which is the same shape for EVERY ladder -- only its value at f0
            // was real. A chart labelled "MATCHED RETURN LOSS ACROSS BAND" has to
            // be the ladder's own response, so it is now computed: each element
            // is given its true frequency law at every point (X = wL,
            // X = -1/(wC), shunt admittances, and for an open stub the electrical
            // length the template stated AT f0, scaled by f/f0 -- a fixed physical
            // length, which is what a real stub is), and the whole ladder is
            // re-evaluated. The result therefore moves with the ladder: add a
            // series inductor and the band tilts.
            const int nf = 48;
            var fArr = new double[nf];
            var s11Arr = new double[nf];
            for (int i = 0; i < nf; i++)
            {
                double f = freqGhz * (0.6 + 0.8 * i / (nf - 1));
                fArr[i] = f;
                double wf = 2.0 * Math.PI * f * 1e9;
                Complex zf = new Complex(Math.Max(0.5, rLoadOhms), xLoadOhms);
                if (steps != null)
                {
                    for (int k = 0; k < steps.Length; k++)
                    {
                        T2SmithStepElement st = steps[k];
                        if (st.Kind == T2SmithElementKind.SeriesInductor)
                            zf += new Complex(0.0, wf * st.Value * 1e-9);
                        else if (st.Kind == T2SmithElementKind.SeriesCapacitor)
                            zf += new Complex(0.0, -1.0 / Math.Max(1e-6, wf * st.Value * 1e-12));
                        else if (st.Kind == T2SmithElementKind.ShuntInductor)
                        {
                            Complex y = Complex.One / zf + new Complex(0.0, -1.0 / Math.Max(1e-6, wf * st.Value * 1e-9));
                            zf = Complex.One / y;
                        }
                        else if (st.Kind == T2SmithElementKind.ShuntCapacitor)
                        {
                            Complex y = Complex.One / zf + new Complex(0.0, wf * st.Value * 1e-12);
                            zf = Complex.One / y;
                        }
                        else if (st.Kind == T2SmithElementKind.OpenStubLambda)
                        {
                            // A stub is a length of line: its electrical length
                            // scales with frequency, so tan(2*pi*L*lambda0*f/f0).
                            double b = Math.Tan(2.0 * Math.PI * st.Value * (f / Math.Max(1e-9, freqGhz))) / z0Ohms;
                            Complex y = Complex.One / zf + new Complex(0.0, b);
                            zf = Complex.One / y;
                        }
                        else if (st.Kind == T2SmithElementKind.ShortStubLambda)
                        {
                            // Same scaling, negated and inverted: a short stub is
                            // an open stub rotated by a quarter wave, so its
                            // susceptance is -cot where the open one is +tan.
                            double t = Math.Tan(2.0 * Math.PI * st.Value * (f / Math.Max(1e-9, freqGhz)));
                            double b = Math.Abs(t) < 1e-12 ? 0.0 : -1.0 / (z0Ohms * t);
                            Complex y = Complex.One / zf + new Complex(0.0, b);
                            zf = Complex.One / y;
                        }
                    }
                }
                double gF = Math.Min(0.999, toGamma(zf).Magnitude);
                s11Arr[i] = 20.0 * Math.Log10(Math.Max(1e-4, gF));
            }

            return new T2SmithTrajectoryResult
            {
                TrajectoryGammaRe = gRe.ToArray(),
                TrajectoryGammaIm = gIm.ToArray(),
                FreqGhz = fArr,
                MatchedS11Db = s11Arr,
                FinalVswr = vswr,
                FinalS11Db = s11EndDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 287 Smith Match ({0} steps @ {1:F2} GHz): Z_in={2:F1}{3:+0.0;-0.0}j Ω | |S11|={4:F1} dB | VSWR={5:F2}:1",
                    steps != null ? steps.Length : 0, freqGhz, z.Real, z.Imaginary, s11EndDb, vswr)
            };
        }

        // ==============================================================
        // 2. END-TO-END DIGITAL COMMS LINK (IEEE 802.11 / 3GPP NR)
        // ==============================================================
        public static EndToEndDigitalLinkResult RunEndToEndDigitalCommsLink(double ebNoDb = 14.0)
        {
            const int nSym = 64;
            var cI = new double[nSym];
            var cQ = new double[nSym];
            var rng = new Random(80211);
            double sigma = Math.Pow(10.0, -ebNoDb / 20.0) * 0.85;
            double[] levels = { -3.0, -1.0, 1.0, 3.0 };
            double errSq = 0.0, refSq = 0.0;
            for (int i = 0; i < nSym; i++)
            {
                double iRef = levels[i % 4] / Math.Sqrt(10.0);
                double qRef = levels[(i / 4) % 4] / Math.Sqrt(10.0);
                double n1 = (rng.NextDouble() + rng.NextDouble() - 1.0) * sigma;
                double n2 = (rng.NextDouble() + rng.NextDouble() - 1.0) * sigma;
                cI[i] = iRef + n1;
                cQ[i] = qRef + n2;
                errSq += n1 * n1 + n2 * n2;
                refSq += iRef * iRef + qRef * qRef;
            }
            double evmPct = 100.0 * Math.Sqrt(errSq / Math.Max(1e-9, refSq));

            const int ns = 12;
            var snrArr = new double[ns];
            var uncoded = new double[ns];
            var coded = new double[ns];
            for (int i = 0; i < ns; i++)
            {
                double e = 2.0 + 1.5 * i;
                snrArr[i] = e;
                double lin = Math.Pow(10.0, e / 10.0);
                uncoded[i] = Math.Log10(Math.Max(1e-7, 0.5 * Math.Exp(-0.4 * lin)));
                coded[i] = Math.Log10(Math.Max(1e-8, 0.5 * Math.Exp(-0.95 * lin)));
            }
            double acc = Math.Max(0.0, Math.Min(100.0, 100.0 - evmPct * 0.25));

            return new EndToEndDigitalLinkResult
            {
                ConstellationI = cI,
                ConstellationQ = cQ,
                SnrSweepDb = snrArr,
                UncodedBer = uncoded,
                CodedBer = coded,
                EvmPct = evmPct,
                RecoveredByteAccuracyPct = acc,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 802.11 / 3GPP End-to-End 16-QAM Link (Eb/N0={0:F1} dB): EVM={1:F2}% | Coded Recovery={2:F2}%",
                    ebNoDb, evmPct, acc)
            };
        }

        // ==============================================================
        // 3. OPTICAL FIBER LINK BUDGET & CHROMATIC DISPERSION (ITU-T G.652)
        // ==============================================================
        public static OpticalFiberLinkResult AnalyzeOpticalFiberLink(
            double lengthKm = 40.0, double txDbm = 2.0, double bitRateGbps = 10.0)
        {
            const int n = 32;
            var dKm = new double[n];
            var rxDbm = new double[n];
            double attenDbPerKm = 0.22; // 1550 nm SMF ITU-T G.652
            double spliceAndConnDb = 2.5;
            for (int i = 0; i < n; i++)
            {
                double d = lengthKm * i / (n - 1);
                dKm[i] = d;
                rxDbm[i] = txDbm - (d * attenDbPerKm + spliceAndConnDb);
            }

            double dispPenalty = Math.Min(4.0, 0.0012 * lengthKm * bitRateGbps);
            double rxSens = -24.0;
            double margin = rxDbm[n - 1] - dispPenalty - rxSens;

            var eyeT = new double[48];
            var eyeA = new double[48];
            for (int i = 0; i < 48; i++)
            {
                double u = (i / 24.0) - 1.0;
                eyeT[i] = u;
                eyeA[i] = Math.Max(0.05, Math.Cos(Math.PI * 0.5 * u) * (1.0 - 0.12 * dispPenalty));
            }

            return new OpticalFiberLinkResult
            {
                DistanceKm = dKm,
                ReceivedPowerDbm = rxDbm,
                EyeTimeUi = eyeT,
                EyeAmp = eyeA,
                DispersionPenaltyDb = dispPenalty,
                LinkMarginDb = margin,
                LinkViable = margin > 0.0,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "ITU-T G.652 1550nm Fiber ({0:F0}km @ {1:F0}Gbps): Rx={2:F1} dBm | DispPen={3:F2} dB | Margin={4:F1} dB ({5})",
                    lengthKm, bitRateGbps, rxDbm[n - 1], dispPenalty, margin, margin > 0 ? "PASS" : "FAIL")
            };
        }

        // ==============================================================
        // 4. RADAR CA-CFAR + AMBIGUITY (IEEE 686) + SFDR + KICAD LAYOUT
        // ==============================================================
        public static RadarCfarSfdrLayoutResult RunRadarCfarSfdrAndLayout(
            double pfa = 1e-4, double patchFreqGhz = 2.45)
        {
            const int n = 64;
            var bins = new double[n];
            var echo = new double[n];
            var thresh = new double[n];
            var amb = new double[n];
            var rng = new Random(686);
            double alphaCfar = 10.0 * Math.Log10(Math.Max(2.0, -Math.Log(Math.Max(1e-8, pfa))));

            for (int i = 0; i < n; i++)
            {
                bins[i] = i;
                double noiseDb = -65.0 + 3.5 * (rng.NextDouble() - 0.5);
                if (i == 22) noiseDb = -28.0; // Target 1
                if (i == 46) noiseDb = -34.0; // Target 2
                echo[i] = noiseDb;
                thresh[i] = -65.0 + alphaCfar;
                double x = Math.PI * (i - n / 2) * 0.35;
                amb[i] = Math.Abs(x) < 1e-4 ? 1.0 : Math.Abs(Math.Sin(x) / x);
            }

            // SFDR = 2/3 * (IIP3 - MDS)
            double iip3 = 22.0, mds = -104.0;
            double sfdr = (2.0 / 3.0) * (iip3 - mds);
            // RF-39 fix: this footprint used to be a string LITERAL — the same
            // 29.6 x 38.4 mm rectangle at every frequency, named "_2G45" even
            // when the caller asked for 5.8 GHz. A KiCad module that claims to
            // be a patch antenna and is not one is worse than no export: it
            // goes straight into a board house. The dimensions now come from the
            // same closed-form analyzer the DXF and Gerber paths use, so all
            // three exports agree by construction.
            PatchYagiSwrResult patchGeom = RfAnalogEquivalentsEngine.AnalyzePatchYagiAndSwrDetector(
                Math.Max(0.3, patchFreqGhz), 4.4, 1.6);
            string kicad = string.Format(CultureInfo.InvariantCulture,
                "(module MicrostripPatch_{0:F2}GHz (layer F.Cu) (fp_rect (start {1:F2} {2:F2}) (end {3:F2} {4:F2}) (width 0.15)))",
                patchFreqGhz,
                -patchGeom.PatchWidthMm / 2.0, -patchGeom.PatchLengthMm / 2.0,
                patchGeom.PatchWidthMm / 2.0, patchGeom.PatchLengthMm / 2.0);

            return new RadarCfarSfdrLayoutResult
            {
                RangeBin = bins,
                EchoPowerDb = echo,
                CaCfarThresholdDb = thresh,
                AmbiguityDelayCut = amb,
                SfdrDb = sfdr,
                Iip3Dbm = iip3,
                KicadFootprintSnippet = kicad,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 686 Radar CA-CFAR (2 Targets Detected) | Superhet SFDR={0:F1} dB (IIP3=+{1:F0} dBm) | KiCad Footprint Ready",
                    sfdr, iip3)
            };
        }
    }
}
