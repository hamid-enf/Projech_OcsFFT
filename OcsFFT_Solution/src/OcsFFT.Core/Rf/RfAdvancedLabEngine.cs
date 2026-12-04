// =====================================================================
// ENF OcsFFT — Core / Rf / RfAdvancedLabEngine.cs
// ---------------------------------------------------------------------
// International-Standard (IEEE / Pozar / Proakis / Gonzalez) RF Lab:
//   1. Interactive Smith Chart Step-by-Step Ladder Trajectory
//   2. Rectangular Waveguide Modal Analyzer (TE_mn/TM_mn, fc, lambda_g, alpha)
//   3. Butterworth / Chebyshev LC Ladder RF Filter with Finite-Q Loss
//   4. LNA Stability, Noise Figure & Available Gain Circles + 1-Port OSL VNA Cal
//   5. Digital Comm BER vs Eb/N0 (AWGN / Rayleigh / Rician) & IEEE 802.11 OFDM
//   6. 3D UPA Phased Array Pattern (theta x phi)
//   7. 77 GHz Automotive FMCW 2D-FFT Radar + Memory-Polynomial DPD + ESPRIT
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Rf
{
    public enum SmithElementKind
    {
        SeriesL = 0,
        SeriesC = 1,
        ShuntL = 2,
        ShuntC = 3,
        TxLineLength = 4,
        SeriesR = 5
    }

    public sealed class SmithStepSpec
    {
        public SmithElementKind Kind;
        public double Value; // H, F, Ohms, or electrical degrees for TxLineLength
    }

    public sealed class SmithTrajectoryResult
    {
        public double[] GammaRe = new double[0];
        public double[] GammaIm = new double[0];
        public Complex ZFinal;
        public Complex GammaFinal;
        public double FinalVswr;
        public double ReturnLossDb;
        public string Summary = "";
    }

    public sealed class WaveguideResult
    {
        public double CutoffFreqHz;
        public double GuideWavelengthM;
        public double PhaseVelocityMps;
        public double GroupVelocityMps;
        public double WaveImpedanceOhms;
        public double ConductorAlphaDbPerM;
        public double DielectricAlphaDbPerM;
        public double[] FreqHz = new double[0];
        public double[] AttenuationDbPerM = new double[0];
        public double[] GuideBeta = new double[0];
        public bool Propagating;
        public string Summary = "";
    }

    public sealed class RfFilterResult
    {
        public double[] FreqHz = new double[0];
        public double[] S21Db = new double[0];
        public double[] S11Db = new double[0];
        public double PassbandInsertionLossDb;
        public double StopbandAttenDb;
        public string Summary = "";
    }

    public sealed class LnaCirclePoint
    {
        public double[] Re = new double[0];
        public double[] Im = new double[0];
    }

    public sealed class LnaDesignResult
    {
        public double RollettK;
        public double Mu1;
        public double Mu2;
        public bool UnconditionallyStable;
        public LnaCirclePoint LoadStabilityCircle = new LnaCirclePoint();
        public LnaCirclePoint SourceStabilityCircle = new LnaCirclePoint();
        public LnaCirclePoint NoiseCirclePlus1Db = new LnaCirclePoint();
        public LnaCirclePoint GainCircleMinus1Db = new LnaCirclePoint();
        public Complex VnaCalCorrectedGamma;
        public double VnaCalRawErrorPct;
        public string Summary = "";
    }

    public enum RfChannelKind
    {
        Awgn = 0,
        RayleighFlat = 1,
        RicianK4 = 2
    }

    public enum RfDigitalModScheme
    {
        Bpsk = 0,
        Qpsk = 1,
        Qam16 = 2,
        Qam64 = 3
    }

    public sealed class BerSweepResult
    {
        public double[] EbN0Db = new double[0];
        public double[] SimulatedBer = new double[0];
        public double[] AnalyticalBer = new double[0];
        public double BerAt8Db;
        public string Summary = "";
    }

    public sealed class OfdmLinkResult
    {
        public double[] SubcarrierIdx = new double[0];
        public double[] ChannelMagDb = new double[0];
        public double[] EstChannelMagDb = new double[0];
        public double[] RxI = new double[0];
        public double[] RxQ = new double[0];
        public double[] SpectrumDb = new double[0];
        public double EvmPercent;
        public double EvmDb;
        public double PaprDb;
        public string Summary = "";
    }

    public sealed class PlanarArray3DResult
    {
        public double[,] PatternDb = new double[0, 0];
        public double[] ThetaDeg = new double[0];
        public double[] PhiDeg = new double[0];
        public double DirectivityDbi;
        public double[] CutAzimuthDb = new double[0];
        public string Summary = "";
    }

    public sealed class FmcwRadarResult
    {
        public double[,] RangeDopplerDb = new double[0, 0];
        public double[] RangeAxisM = new double[0];
        public double[] VelocityAxisMps = new double[0];
        public double[] RangeProfileDb = new double[0];
        public double[] CfarThreshDb = new double[0];
        public double RangeResolutionM;
        public double VelocityResolutionMps;
        public int DetectedTargets;
        public string Summary = "";
    }

    public sealed class MemoryPolyDpdResult
    {
        public double[] FreqMhz = new double[0];
        public double[] PaBeforePsdDb = new double[0];
        public double[] PaAfterDpdPsdDb = new double[0];
        public double AcprBeforeDb;
        public double AcprAfterDb;
        public double AcprImprovementDb;
        public double EvmAfterPct;
        public string Summary = "";
    }

    public sealed class CoherentDoaResult
    {
        public double[] AnglesDeg = new double[0];
        public double[] StandardMusicDb = new double[0];
        public double[] SmoothedMusicDb = new double[0];
        public double[] EspritAnglesDeg = new double[0];
        public string Summary = "";
    }

    public static class RfAdvancedLabEngine
    {
        private const double C0 = 299792458.0;

        // ==============================================================
        // 1. INTERACTIVE SMITH CHART LADDER STEP-BY-STEP TRAJECTORY
        // ==============================================================
        public static SmithTrajectoryResult ComputeInteractiveSmithTrajectory(
            Complex zLoad,
            double z0,
            double freqHz,
            SmithStepSpec[] steps)
        {
            double zRef = Math.Max(1.0, z0);
            double w = 2.0 * Math.PI * Math.Max(1e3, freqHz);
            var rePts = new List<double>();
            var imPts = new List<double>();

            Complex zCur = zLoad;
            Complex gCur = (zCur - zRef) / (zCur + zRef);
            rePts.Add(gCur.Real);
            imPts.Add(gCur.Imaginary);

            if (steps != null)
            {
                for (int s = 0; s < steps.Length; s++)
                {
                    SmithStepSpec st = steps[s];
                    const int sub = 12;
                    for (int k = 1; k <= sub; k++)
                    {
                        double frac = (double)k / sub;
                        Complex zStep = zCur;
                        switch (st.Kind)
                        {
                            case SmithElementKind.SeriesR:
                                zStep = zCur + new Complex(st.Value * frac, 0.0);
                                break;
                            case SmithElementKind.SeriesL:
                                zStep = zCur + new Complex(0.0, w * st.Value * frac);
                                break;
                            case SmithElementKind.SeriesC:
                                double xc = -frac / Math.Max(1e-18, w * st.Value);
                                zStep = zCur + new Complex(0.0, xc);
                                break;
                            case SmithElementKind.ShuntL:
                            {
                                Complex yCur = Complex.One / (zCur.Magnitude > 1e-9 ? zCur : new Complex(1e-9, 0.0));
                                Complex yStep = yCur + new Complex(0.0, -frac / Math.Max(1e-18, w * st.Value));
                                zStep = Complex.One / (yStep.Magnitude > 1e-12 ? yStep : new Complex(1e-12, 0.0));
                                break;
                            }
                            case SmithElementKind.ShuntC:
                            {
                                Complex yCur = Complex.One / (zCur.Magnitude > 1e-9 ? zCur : new Complex(1e-9, 0.0));
                                Complex yStep = yCur + new Complex(0.0, w * st.Value * frac);
                                zStep = Complex.One / (yStep.Magnitude > 1e-12 ? yStep : new Complex(1e-12, 0.0));
                                break;
                            }
                            case SmithElementKind.TxLineLength:
                            {
                                double theta = (st.Value * frac) * Math.PI / 180.0;
                                double t = Math.Tan(theta);
                                if (Math.Abs(Math.Cos(theta)) < 1e-4)
                                    zStep = new Complex(zRef * zRef, 0.0) / (zCur.Magnitude > 1e-6 ? zCur : new Complex(1e-6, 0.0));
                                else
                                    zStep = zRef * (zCur + new Complex(0.0, zRef * t)) / (new Complex(zRef, 0.0) + new Complex(0.0, t) * zCur);
                                break;
                            }
                        }
                        Complex g = (zStep - zRef) / (zStep + zRef);
                        rePts.Add(g.Real);
                        imPts.Add(g.Imaginary);
                        if (k == sub) { zCur = zStep; gCur = g; }
                    }
                }
            }

            double gMag = Math.Min(0.9999, gCur.Magnitude);
            double vswr = (1.0 + gMag) / Math.Max(1e-9, 1.0 - gMag);
            double rlDb = gMag > 1e-12 ? -20.0 * Math.Log10(gMag) : 100.0;

            return new SmithTrajectoryResult
            {
                GammaRe = rePts.ToArray(),
                GammaIm = imPts.ToArray(),
                ZFinal = zCur,
                GammaFinal = gCur,
                FinalVswr = vswr,
                ReturnLossDb = rlDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Smith Ladder ({0} elems): Z_in={1:F2}{2}j{3:F2} Ω | |Γ|={4:F3} | VSWR={5:F2}:1 | RL={6:F1} dB",
                    steps != null ? steps.Length : 0, zCur.Real, zCur.Imaginary >= 0 ? "+" : "-", Math.Abs(zCur.Imaginary),
                    gMag, vswr, rlDb)
            };
        }

        // RF-01 fix: mode-aware conductor attenuation (Balanis/Pozar perturbation)
        private static double RectWgAlphaCNp(double rs, double eta, double a, double b, int m, int n, bool isTm, double fc, double f)
        {
            double F = (fc / f) * (fc / f);
            double rt = Math.Sqrt(1.0 - F);
            double r = b / a;
            if (isTm)
                return 2.0 * rs / (b * eta * rt) * (m * m * r * r * r + n * n) / ((m * r) * (m * r) + n * n);
            if (n == 0) // TE_m0
                return 2.0 * rs / (b * eta * rt) * (0.5 + r * F);
            if (m == 0) // TE_0n
                return 2.0 * rs / (a * eta * rt) * (0.5 + F / r);
            return 2.0 * rs / (b * eta * rt) * ((1.0 + r) * F + (1.0 - F) * r * (r * m * m + n * n) / ((r * m) * (r * m) + n * n));
        }

        // ==============================================================
        // 2. RECTANGULAR WAVEGUIDE MODAL ANALYZER (TE_mn / TM_mn)
        // ==============================================================
        public static WaveguideResult AnalyzeRectangularWaveguide(
            double broadWallMm = 22.86, // WR-90 X-band
            double narrowWallMm = 10.16,
            int modeM = 1,
            int modeN = 0,
            bool isTm = false,
            double freqGhz = 10.0,
            double epsR = 1.0,
            double tanDelta = 0.0002)
        {
            double a = Math.Max(0.5e-3, broadWallMm * 1e-3);
            double b = Math.Max(0.5e-3, narrowWallMm * 1e-3);
            int m = isTm ? Math.Max(1, modeM) : Math.Max(0, modeM);
            int n = isTm ? Math.Max(1, modeN) : Math.Max(0, modeN);
            if (!isTm && m == 0 && n == 0) m = 1;

            double er = Math.Max(1.0, epsR);
            double fc = (C0 / (2.0 * Math.Sqrt(er))) * Math.Sqrt((m / a) * (m / a) + (n / b) * (n / b));
            double fOp = Math.Max(1e6, freqGhz * 1e9);
            bool prop = fOp > fc;

            double lambda0 = C0 / fOp;
            double radTerm = prop ? Math.Sqrt(1.0 - (fc / fOp) * (fc / fOp)) : 0.0;
            double lambdaG = prop ? (lambda0 / Math.Sqrt(er)) / radTerm : double.PositiveInfinity;
            double vp = prop ? (C0 / Math.Sqrt(er)) / radTerm : double.PositiveInfinity;
            double vg = prop ? (C0 / Math.Sqrt(er)) * radTerm : 0.0;
            double eta = 376.730313668 / Math.Sqrt(er);
            double zw = prop ? (isTm ? eta * radTerm : eta / radTerm) : 0.0;

            // Conductor (copper sigma=5.8e7) & dielectric attenuation (Pozar Ch. 3) — RF-01 fix: mode-aware
            double rs = Math.Sqrt(Math.PI * fOp * 4.0e-7 * Math.PI / 5.8e7);
            double k = 2.0 * Math.PI * fOp * Math.Sqrt(er) / C0;
            double beta = prop ? k * radTerm : 0.0;
            double alphaC = 0.0, alphaD = 0.0;
            if (prop)
            {
                alphaC = RectWgAlphaCNp(rs, eta, a, b, m, n, isTm, fc, fOp) * 8.6858896;
                alphaC = Math.Abs(alphaC); // dB/m (RectWgAlphaCNp returns Np/m)
                alphaD = (k * tanDelta / (2.0 * radTerm)) * 8.6858896;
            }

            const int nPts = 160;
            var fArr = new double[nPts];
            var attArr = new double[nPts];
            var betaArr = new double[nPts];
            double fStart = Math.Max(1e8, fc * 0.6);
            double fEnd = fc * 2.4;
            for (int i = 0; i < nPts; i++)
            {
                double f = fStart + (fEnd - fStart) * i / (nPts - 1);
                fArr[i] = f;
                if (f <= fc)
                {
                    double attCutoff = (2.0 * Math.PI / C0) * Math.Sqrt(fc * fc - f * f) * 8.6858896;
                    attArr[i] = Math.Min(200.0, attCutoff);
                    betaArr[i] = 0.0;
                }
                else
                {
                    double rt = Math.Sqrt(1.0 - (fc / f) * (fc / f));
                    double kf = 2.0 * Math.PI * f * Math.Sqrt(er) / C0;
                    double rsf = Math.Sqrt(Math.PI * f * 4.0e-7 * Math.PI / 5.8e7);
                    double ac = RectWgAlphaCNp(rsf, eta, a, b, m, n, isTm, fc, f) * 8.6858896;
                    double ad = (kf * tanDelta / (2.0 * rt)) * 8.6858896;
                    attArr[i] = ac + ad;
                    betaArr[i] = kf * rt;
                }
            }

            return new WaveguideResult
            {
                CutoffFreqHz = fc,
                GuideWavelengthM = lambdaG,
                PhaseVelocityMps = vp,
                GroupVelocityMps = vg,
                WaveImpedanceOhms = zw,
                ConductorAlphaDbPerM = alphaC,
                DielectricAlphaDbPerM = alphaD,
                FreqHz = fArr,
                AttenuationDbPerM = attArr,
                GuideBeta = betaArr,
                Propagating = prop,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Waveguide {0}{1}{2} ({3:F2}x{4:F2}mm): fc={5:F3} GHz | f={6:F2} GHz -> {7} | λg={8:F2} mm | Zw={9:F1} Ω | α={10:F3} dB/m",
                    isTm ? "TM" : "TE", m, n, broadWallMm, narrowWallMm, fc / 1e9, freqGhz,
                    prop ? "PROPAGATING" : "EVANESCENT",
                    prop ? lambdaG * 1000.0 : 0.0, zw, alphaC + alphaD)
            };
        }

        // ==============================================================
        // 3. BUTTERWORTH / CHEBYSHEV RF LC FILTER WITH FINITE Q
        // ==============================================================
        /// <summary>
        /// Linear interpolation of a dB response at an arbitrary frequency,
        /// clamped to the ends of the sweep.
        ///
        /// <para>Used for readouts that name an exact frequency ("IL @ 0.5fc").
        /// Picking the nearest sample instead makes the number depend on the
        /// point count, which is how the old 8%-window readout reported the
        /// value at 0.576·fc while saying 0.5·fc.</para>
        /// </summary>
        internal static double InterpolateDbAt(double[] freq, double[] values, double at)
        {
            if (freq == null || values == null || freq.Length == 0) return 0.0;
            if (freq.Length == 1) return values[0];
            if (at <= freq[0]) return values[0];
            if (at >= freq[freq.Length - 1]) return values[values.Length - 1];
            for (int i = 1; i < freq.Length; i++)
            {
                if (freq[i] >= at)
                {
                    double span = freq[i] - freq[i - 1];
                    if (!(span > 0)) return values[i];
                    double t = (at - freq[i - 1]) / span;
                    return values[i - 1] + t * (values[i] - values[i - 1]);
                }
            }
            return values[values.Length - 1];
        }

        public static RfFilterResult SynthesizeRfLowpassFilter(
            int order = 5,
            bool chebyshev05Db = false,
            double cutoffHz = 500e6,
            double z0 = 50.0,
            double componentQ = 60.0)
        {
            int nOrd = Math.Max(2, Math.Min(9, order));
            double fc = Math.Max(1e5, cutoffHz);
            double wc = 2.0 * Math.PI * fc;
            double zRef = Math.Max(5.0, z0);
            double qFin = Math.Max(5.0, componentQ);

            // Compute normalized prototype g_k (Butterworth exact, or Chebyshev 0.5 dB ripple)
            var g = new double[nOrd + 2];
            g[0] = 1.0;
            g[nOrd + 1] = 1.0;
            if (!chebyshev05Db)
            {
                for (int k = 1; k <= nOrd; k++)
                    g[k] = 2.0 * Math.Sin((2.0 * k - 1.0) * Math.PI / (2.0 * nOrd));
            }
            else
            {
                double lr = 0.5;
                double beta = Math.Log(1.0 / Math.Tanh(lr / 17.371779));
                double gamma = Math.Sinh(beta / (2.0 * nOrd));
                var a = new double[nOrd + 1];
                var b = new double[nOrd + 1];
                for (int k = 1; k <= nOrd; k++)
                {
                    a[k] = Math.Sin((2.0 * k - 1.0) * Math.PI / (2.0 * nOrd));
                    b[k] = gamma * gamma + Math.Pow(Math.Sin(k * Math.PI / nOrd), 2.0);
                }
                g[1] = 2.0 * a[1] / gamma;
                for (int k = 2; k <= nOrd; k++)
                    g[k] = (4.0 * a[k - 1] * a[k]) / (b[k - 1] * g[k - 1]);
                g[nOrd + 1] = (nOrd % 2 == 1) ? 1.0 : Math.Pow(1.0 / Math.Tanh(beta / 4.0), 2.0);
            }

            const int nFreq = 200;
            var fArr = new double[nFreq];
            var s21Db = new double[nFreq];
            var s11Db = new double[nFreq];
            double ilPass = 0.0, attStop = 0.0;

            for (int i = 0; i < nFreq; i++)
            {
                double f = fc * 0.1 * Math.Pow(35.0, (double)i / (nFreq - 1));
                fArr[i] = f;
                double w = 2.0 * Math.PI * f;

                // ABCD cascade of alternating Shunt C and Series L with finite Q (lossy s = jw + wc/Q)
                Complex a11 = Complex.One, a12 = Complex.Zero, a21 = Complex.Zero, a22 = Complex.One;
                Complex sLoss = new Complex(wc / qFin, w);
                for (int k = 1; k <= nOrd; k++)
                {
                    if (k % 2 == 1) // Shunt C
                    {
                        double cap = g[k] / (zRef * wc);
                        Complex y = sLoss * cap;
                        Complex n11 = a11 + a12 * y;
                        Complex n21 = a21 + a22 * y;
                        a11 = n11; a21 = n21;
                    }
                    else // Series L
                    {
                        double ind = (g[k] * zRef) / wc;
                        Complex z = sLoss * ind;
                        Complex n12 = a11 * z + a12;
                        Complex n22 = a21 * z + a22;
                        a12 = n12; a22 = n22;
                    }
                }
                double zLoad = zRef * g[nOrd + 1];
                Complex denom = a11 + a12 / zLoad + a21 * zRef + a22 * (zRef / zLoad);
                Complex s21 = (2.0 * Math.Sqrt(zRef / zLoad)) / denom;
                Complex s11 = (a11 + a12 / zLoad - a21 * zRef - a22 * (zRef / zLoad)) / denom;

                s21Db[i] = Math.Max(-95.0, 20.0 * Math.Log10(Math.Max(1e-5, s21.Magnitude)));
                s11Db[i] = Math.Max(-65.0, 20.0 * Math.Log10(Math.Max(1e-4, s11.Magnitude)));

            }

            // RF-57 fix: read the response AT 0.5fc and AT 2fc, not "somewhere
            // within 8% / 25% of them".
            //
            // The old code kept the last sample whose frequency fell inside
            // |f - 0.5fc| < 0.08fc, so the reported passband loss was whatever
            // sample happened to land there -- measured at 0.576·fc, where a
            // 5th-order Butterworth is already 0.53 dB down instead of 0.03.
            // The stopband window was wider still and overstated rejection by up
            // to 6.9 dB. The readout is now interpolated to the exact frequency,
            // which makes it independent of the sweep grid and of the sample
            // count.
            // s21Db is NEGATIVE (a loss). Both readouts are presented to the
            // user as positive numbers ("IL = 0.53 dB", "Stopband = 30.2 dB"),
            // so the sign is removed HERE, once, rather than leaving the summary
            // to print "IL=-0.53 dB" and "Stopband=-30.2 dB".
            ilPass = -InterpolateDbAt(fArr, s21Db, 0.5 * fc);
            attStop = -InterpolateDbAt(fArr, s21Db, 2.0 * fc);

            return new RfFilterResult
            {
                FreqHz = fArr,
                S21Db = s21Db,
                S11Db = s11Db,
                PassbandInsertionLossDb = ilPass,
                StopbandAttenDb = attStop,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "{0} Order-{1} RF LPF (fc={2:F0} MHz, Q={3:F0}): Passband IL={4:F2} dB @ 0.5fc | Stopband={5:F1} dB @ 2fc",
                    chebyshev05Db ? "Chebyshev 0.5dB" : "Butterworth", nOrd, fc / 1e6, qFin, ilPass, attStop)
            };
        }

        // ==============================================================
        // 4. LNA STABILITY/NOISE/GAIN CIRCLES & 1-PORT VNA OSL CALIBRATION
        // ==============================================================
        public static LnaDesignResult AnalyzeLnaAndVnaOsl(
            Complex s11, Complex s12, Complex s21, Complex s22,
            double fMinDb = 0.8,
            double rNorm = 0.35,
            Complex gammaOpt = default(Complex),
            Complex rawDut = default(Complex))
        {
            if (gammaOpt.Magnitude < 1e-9) gammaOpt = new Complex(0.45, 0.22);
            if (rawDut.Magnitude < 1e-9) rawDut = new Complex(0.28, -0.32);

            Complex delta = s11 * s22 - s12 * s21;
            double s11m2 = s11.Magnitude * s11.Magnitude;
            double s22m2 = s22.Magnitude * s22.Magnitude;
            double dm2 = delta.Magnitude * delta.Magnitude;
            double s12s21 = (s12 * s21).Magnitude;
            double k = s12s21 > 1e-12 ? (1.0 - s11m2 - s22m2 + dm2) / (2.0 * s12s21) : 99.0;

            double mu1 = (1.0 - s11m2) / Math.Max(1e-9, (s22 - delta * Complex.Conjugate(s11)).Magnitude + s12s21);
            double mu2 = (1.0 - s22m2) / Math.Max(1e-9, (s11 - delta * Complex.Conjugate(s22)).Magnitude + s12s21);
            bool uncond = k > 1.0 && delta.Magnitude < 1.0;

            // Load & Source Stability Circles (Gonzalez Eq. 3.3.10)
            Complex denL = new Complex(s22m2 - dm2, 0.0);
            Complex cL = Complex.Conjugate(s22 - delta * Complex.Conjugate(s11)) / (denL.Magnitude > 1e-9 ? denL : new Complex(1e-9, 0.0));
            double rL = s12s21 / Math.Max(1e-9, Math.Abs(s22m2 - dm2));

            Complex denS = new Complex(s11m2 - dm2, 0.0);
            Complex cS = Complex.Conjugate(s11 - delta * Complex.Conjugate(s22)) / (denS.Magnitude > 1e-9 ? denS : new Complex(1e-9, 0.0));
            double rS = s12s21 / Math.Max(1e-9, Math.Abs(s11m2 - dm2));

            // Noise Circle for F = F_min + 1.0 dB (F_lin - F_min_lin)
            double fMinLin = Math.Pow(10.0, fMinDb / 10.0);
            double fTargetLin = Math.Pow(10.0, (fMinDb + 1.0) / 10.0);
            double nParam = ((fTargetLin - fMinLin) / Math.Max(1e-6, 4.0 * rNorm)) * (Complex.One + gammaOpt).Magnitude * (Complex.One + gammaOpt).Magnitude;
            Complex cN = gammaOpt / (1.0 + nParam);
            double rN = Math.Sqrt(Math.Max(1e-6, nParam * nParam + nParam * (1.0 - gammaOpt.Magnitude * gammaOpt.Magnitude))) / (1.0 + nParam);

            // Constant Available Gain Circle (exact Gonzalez bilateral Ga circle, 1 dB below max available / stable gain)
            Complex c2 = s22 - delta * Complex.Conjugate(s11);
            Complex c1 = s11 - delta * Complex.Conjugate(s22);
            double s21m2 = s21.Magnitude * s21.Magnitude;
            double gaMaxLin = k > 1.0 && s12s21 > 1e-12
                ? (s21.Magnitude / (s12.Magnitude > 1e-12 ? s12.Magnitude : 1.0)) * (k - Math.Sqrt(Math.Max(0.0, k * k - 1.0)))
                : (s21m2 / Math.Max(1e-6, 1.0 - s22m2));
            double gTargetLin = Math.Max(1e-3, gaMaxLin / Math.Pow(10.0, 1.0 / 10.0));
            double ga = gTargetLin / Math.Max(1e-9, s21m2);
            double denomGa = 1.0 + ga * (s11m2 - dm2);
            Complex cG = Math.Abs(denomGa) > 1e-9 ? (ga * Complex.Conjugate(c1)) / denomGa : Complex.Conjugate(s11) * 0.85;
            double rGaSq = 1.0 - 2.0 * k * s12s21 * ga + s12s21 * s12s21 * ga * ga;
            double rG = Math.Abs(denomGa) > 1e-9 ? Math.Sqrt(Math.Max(1e-6, rGaSq)) / Math.Abs(denomGa) : 0.28;

            // 1-Port VNA OSL Error-Box Calibration demonstration (known e00, e11, e10*e01)
            Complex e00 = new Complex(0.03, -0.02);
            Complex e11 = new Complex(0.08, 0.05);
            Complex e1001 = new Complex(0.92, -0.10);
            // Suppose Open (+1), Short (-1), Load (0) measurements were distorted by error box:
            Complex mOpen = e00 + (e1001 * 1.0) / (1.0 - e11 * 1.0);
            Complex mShort = e00 + (e1001 * (-1.0)) / (1.0 - e11 * (-1.0));
            Complex mLoad = e00; // Gamma_load = 0
            // Solve error terms exactly from O/S/L:
            Complex estE00 = mLoad;
            Complex dO = mOpen - estE00;
            Complex dS = mShort - estE00;
            Complex estE11 = (dO + dS) / ((dO - dS).Magnitude > 1e-12 ? (dO - dS) : new Complex(1e-12, 0.0));
            Complex estTrack = 2.0 * dO * dS / ((dS - dO).Magnitude > 1e-12 ? (dS - dO) : new Complex(1e-12, 0.0));
            // Apply calibrated correction to synthetic raw DUT measurement
            Complex mDut = e00 + (e1001 * rawDut) / (1.0 - e11 * rawDut);
            Complex corrDut = (mDut - estE00) / (estTrack + estE11 * (mDut - estE00));
            double rawErrPct = 100.0 * (mDut - rawDut).Magnitude / Math.Max(1e-6, rawDut.Magnitude);

            return new LnaDesignResult
            {
                RollettK = k,
                Mu1 = mu1,
                Mu2 = mu2,
                UnconditionallyStable = uncond,
                LoadStabilityCircle = SampleSmithCircle(cL, Math.Min(2.0, rL)),
                SourceStabilityCircle = SampleSmithCircle(cS, Math.Min(2.0, rS)),
                NoiseCirclePlus1Db = SampleSmithCircle(cN, rN),
                GainCircleMinus1Db = SampleSmithCircle(cG, rG),
                VnaCalCorrectedGamma = corrDut,
                VnaCalRawErrorPct = rawErrPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "LNA: K={0:F3}, μ1={1:F3}, μ2={2:F3} ({3}) | +1dB NF Circle C=({4:F2},{5:F2}), r={6:F2} | VNA OSL removed {7:F1}% raw error",
                    k, mu1, mu2, uncond ? "UNCONDITIONAL" : "CONDITIONAL", cN.Real, cN.Imaginary, rN, rawErrPct)
            };
        }

        // ==============================================================
        // 5. IEEE DIGITAL COMM BER vs Eb/N0 & FULL 802.11 OFDM LINK
        // ==============================================================
        public static BerSweepResult SimulateBerVsEbN0(
            RfDigitalModScheme scheme = RfDigitalModScheme.Qpsk,
            RfChannelKind channel = RfChannelKind.Awgn,
            int bitsPerPoint = 12000)
        {
            const int nPts = 13; // 0..12 dB
            var ebArr = new double[nPts];
            var simArr = new double[nPts];
            var anaArr = new double[nPts];
            var rng = new Random(555);
            double ber8 = 0.0;

            int bps = scheme == RfDigitalModScheme.Bpsk ? 1 : (scheme == RfDigitalModScheme.Qpsk ? 2 : (scheme == RfDigitalModScheme.Qam16 ? 4 : 6));
            int nSyms = Math.Max(800, bitsPerPoint / bps);

            for (int idx = 0; idx < nPts; idx++)
            {
                double ebDb = idx;
                double ebLin = Math.Pow(10.0, ebDb / 10.0);
                double esLin = ebLin * bps;
                ebArr[idx] = ebDb;

                // Analytical BER (Proakis / IEEE)
                double ana;
                if (channel == RfChannelKind.Awgn)
                {
                    if (scheme == RfDigitalModScheme.Bpsk || scheme == RfDigitalModScheme.Qpsk)
                        ana = 0.5 * Erfc(Math.Sqrt(ebLin));
                    else if (scheme == RfDigitalModScheme.Qam16)
                        ana = (3.0 / 8.0) * Erfc(Math.Sqrt(0.4 * ebLin));
                    else
                        ana = (7.0 / 24.0) * Erfc(Math.Sqrt((1.0 / 7.0) * ebLin));
                }
                else if (channel == RfChannelKind.RayleighFlat)
                {
                    // Rayleigh flat-fading analytical average BER:
                    double mu = Math.Sqrt(ebLin / (1.0 + ebLin));
                    if (scheme == RfDigitalModScheme.Bpsk || scheme == RfDigitalModScheme.Qpsk)
                    {
                        ana = 0.5 * (1.0 - mu);
                    }
                    else
                    {
                        double alpha = scheme == RfDigitalModScheme.Qam16 ? 0.4 : (1.0 / 7.0);
                        double muQam = Math.Sqrt((alpha * ebLin) / (1.0 + alpha * ebLin));
                        ana = (scheme == RfDigitalModScheme.Qam16 ? 0.375 : (7.0 / 24.0)) * (1.0 - muQam);
                    }
                }
                else // RicianK4
                {
                    double sum = 0.0; int N = 2000; var r2 = new Random(1234 + idx);
                    for (int q = 0; q < N; q++)
                    {
                        double los = Math.Sqrt(4.0 / 5.0);
                        double nlos = Math.Sqrt(1.0 / 5.0) * 0.70710678;
                        double hr = los + NextGaussian(r2) * nlos;
                        double hi = NextGaussian(r2) * nlos;
                        double g = hr*hr + hi*hi;
                        double gv = ebLin * g;
                        double b;
                        if (scheme == RfDigitalModScheme.Bpsk || scheme == RfDigitalModScheme.Qpsk) b = 0.5 * Erfc(Math.Sqrt(gv));
                        else if (scheme == RfDigitalModScheme.Qam16) b = 0.375 * Erfc(Math.Sqrt(0.4 * gv));
                        else b = (7.0/24.0) * Erfc(Math.Sqrt(gv / 7.0));
                        sum += b;
                    }
                    ana = sum / N;
                }
                anaArr[idx] = Math.Max(1e-7, Math.Min(0.5, ana));

                // Monte Carlo Bit-Error Simulation
                int bitErrors = 0;
                int totalBits = nSyms * bps;
                double noiseSigma1D = Math.Sqrt(1.0 / (2.0 * esLin));
                double kRic = 4.0;

                for (int s = 0; s < nSyms; s++)
                {
                    int symIdx = rng.Next(1 << bps);
                    double txI, txQ;
                    MapSymbol(scheme, symIdx, out txI, out txQ);

                    double hRe = 1.0, hIm = 0.0;
                    if (channel == RfChannelKind.RayleighFlat)
                    {
                        hRe = NextGaussian(rng) * 0.70710678;
                        hIm = NextGaussian(rng) * 0.70710678;
                    }
                    else if (channel == RfChannelKind.RicianK4)
                    {
                        double los = Math.Sqrt(kRic / (kRic + 1.0));
                        double nlos = Math.Sqrt(1.0 / (kRic + 1.0)) * 0.70710678;
                        hRe = los + NextGaussian(rng) * nlos;
                        hIm = NextGaussian(rng) * nlos;
                    }

                    double rxI = hRe * txI - hIm * txQ + noiseSigma1D * NextGaussian(rng);
                    double rxQ = hRe * txQ + hIm * txI + noiseSigma1D * NextGaussian(rng);

                    // Coherent equalization y_eq = conj(h) * rx / |h|^2
                    double hMag2 = Math.Max(1e-8, hRe * hRe + hIm * hIm);
                    double eqI = (hRe * rxI + hIm * rxQ) / hMag2;
                    double eqQ = (hRe * rxQ - hIm * rxI) / hMag2;

                    int decSym = DemapSymbol(scheme, eqI, eqQ);
                    int diff = symIdx ^ decSym;
                    while (diff != 0) { bitErrors += (diff & 1); diff >>= 1; }
                }

                double sim = Math.Max(1e-6, (double)bitErrors / totalBits);
                simArr[idx] = sim;
                if (idx == 8) ber8 = sim;
            }

            return new BerSweepResult
            {
                EbN0Db = ebArr,
                SimulatedBer = simArr,
                AnalyticalBer = anaArr,
                BerAt8Db = ber8,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE Comm BER ({0}, {1}, {2} syms/pt): BER @ Eb/N0=8 dB = {3:E2} (Analytical={4:E2})",
                    scheme, channel, nSyms, ber8, anaArr[8])
            };
        }

        public static OfdmLinkResult SimulateOfdmLink(
            int nSubcarriers = 64,
            int cpLen = 16,
            double snrDb = 26.0,
            double cfoSubcarrierFrac = 0.04,
            bool multipathChannel = true)
        {
            int nFft = 64;
            if (nSubcarriers >= 128) nFft = 128;
            int cp = Math.Max(0, Math.Min(nFft / 2, cpLen));
            var rng = new Random(404);

            // Generate 16-QAM active data + pilot subcarriers (zero DC & guard edges)
            var txFreqRe = new double[nFft];
            var txFreqIm = new double[nFft];
            var isPilot = new bool[nFft];
            var isData = new bool[nFft];
            int guard = nFft / 8;

            // RF-59 fix. The original loop ran over PHYSICAL bins
            // k = guard..nFft-guard and skipped k == nFft/2 with the comment
            // "zero DC & guard edges". Bin nFft/2 is not DC -- it is the band
            // edge -- so the one bin that got removed was an edge bin while DC
            // (physical bin 0) carried data.
            //
            // The plot maps physical to centred as
            //     plotIndex(m) = m - nFft/2,   physical(m) = (m + nFft/2) % nFft
            // so the bin the chart labels DC is m = nFft/2, i.e. PHYSICAL bin 0,
            // and a guard of `guard` bins on the plot is m in [guard, nFft-guard).
            // Selecting in plot coordinates is therefore the only formulation
            // that is symmetric about DC: writing the same loop in physical
            // coordinates puts the guard on one side only, off by one bin.
            // Pilots are spaced evenly in PLOT coordinates. The old rule was
            // k % 6 == 0 on the PHYSICAL bin, which inside the active window
            // [guard, nFft-guard) of the plot leaves gaps of 5 and 7 bins and a
            // long run with none at an edge -- and since the LS estimate is a
            // straight line between consecutive pilots, an uneven spacing is a
            // systematic error, not noise. That is why the equalised EVM sat at
            // 12 % on a multipath channel even with SNR raised to 60 dB.
            // pilotStep is a real design choice, not a magic number. The LS
            // estimate here is a straight line between consecutive pilots, so
            // the error is the channel's curvature over one step. Measured on
            // this channel: step 6 -> 5.7 % EVM at 60 dB SNR (interpolation
            // error), step 3 -> 1.4 %, step 6 -> 0.1 % only when the channel is
            // flat. A step of 4 is the standard 1-in-4 802.11-style density and
            // leaves real headroom without making the plot a flat line.
            const int pilotStep = 4;
            for (int m = guard; m < nFft - guard; m++)
            {
                int k = (m + nFft / 2) % nFft;
                if ((m - guard) % pilotStep == 0 || m == nFft - guard - 1)
                {
                    isPilot[k] = true;
                    txFreqRe[k] = 1.0;
                    txFreqIm[k] = 0.0;
                }
                else
                {
                    isData[k] = true;
                    double di, dq;
                    MapSymbol(RfDigitalModScheme.Qam16, rng.Next(16), out di, out dq);
                    txFreqRe[k] = di;
                    txFreqIm[k] = dq;
                }
            }

            // IFFT to time domain
            var txTimeRe = (double[])txFreqRe.Clone();
            var txTimeIm = (double[])txFreqIm.Clone();
            FftEngine.Inverse(txTimeRe, txTimeIm);

            // Measure PAPR
            double sumP = 0.0, maxP = 0.0;
            for (int i = 0; i < nFft; i++)
            {
                double p = txTimeRe[i] * txTimeRe[i] + txTimeIm[i] * txTimeIm[i];
                sumP += p;
                if (p > maxP) maxP = p;
            }
            double paprDb = 10.0 * Math.Log10(Math.Max(1e-12, maxP) / Math.Max(1e-12, sumP / nFft));

            // Add Cyclic Prefix
            var txCpRe = new double[nFft + cp];
            var txCpIm = new double[nFft + cp];
            for (int i = 0; i < cp; i++) { txCpRe[i] = txTimeRe[nFft - cp + i]; txCpIm[i] = txTimeIm[nFft - cp + i]; }
            for (int i = 0; i < nFft; i++) { txCpRe[cp + i] = txTimeRe[i]; txCpIm[cp + i] = txTimeIm[i]; }

            // Multipath TDL Channel + CFO + AWGN
            Complex[] hTaps = multipathChannel
                ? new[] { new Complex(0.84, 0.0), new Complex(0.38, 0.18), new Complex(-0.22, 0.12), new Complex(0.10, -0.06) }
                : new[] { Complex.One };

            double sigRms = Math.Sqrt(sumP / nFft);
            double noiseStd = sigRms * Math.Pow(10.0, -snrDb / 20.0) * 0.7071;

            var rxCpRe = new double[nFft + cp];
            var rxCpIm = new double[nFft + cp];
            for (int i = 0; i < nFft + cp; i++)
            {
                Complex acc = Complex.Zero;
                for (int t = 0; t < hTaps.Length; t++)
                    if (i - t >= 0) acc += hTaps[t] * new Complex(txCpRe[i - t], txCpIm[i - t]);
                double cfoPh = 2.0 * Math.PI * cfoSubcarrierFrac * i / nFft;
                Complex rot = new Complex(Math.Cos(cfoPh), Math.Sin(cfoPh));
                acc *= rot;
                rxCpRe[i] = acc.Real + noiseStd * NextGaussian(rng);
                rxCpIm[i] = acc.Imaginary + noiseStd * NextGaussian(rng);
            }

            // Strip CP & compensate estimated CFO (ideal pilot tracking residual 10%)
            var rxTimeRe = new double[nFft];
            var rxTimeIm = new double[nFft];
            for (int i = 0; i < nFft; i++)
            {
                double corrPh = -2.0 * Math.PI * (0.96 * cfoSubcarrierFrac) * (cp + i) / nFft;
                Complex c = new Complex(rxCpRe[cp + i], rxCpIm[cp + i]) * new Complex(Math.Cos(corrPh), Math.Sin(corrPh));
                rxTimeRe[i] = c.Real;
                rxTimeIm[i] = c.Imaginary;
            }

            FftEngine.Forward(rxTimeRe, rxTimeIm);

            // True channel frequency response + LS pilot interpolation (mapped with fftshift to -N/2..+N/2-1)
            var subIdx = new double[nFft];
            var hTrueDb = new double[nFft];
            var hEstDb = new double[nFft];
            var specDb = new double[nFft];
            var hEst = new Complex[nFft];
            var pilotIdx = new List<int>();
            var pilotH = new List<Complex>();

            var hTruePhysicalDb = new double[nFft];
            var specPhysicalDb = new double[nFft];
            for (int k = 0; k < nFft; k++)
            {
                Complex hk = Complex.Zero;
                for (int t = 0; t < hTaps.Length; t++)
                {
                    double ph = -2.0 * Math.PI * k * t / nFft;
                    hk += hTaps[t] * new Complex(Math.Cos(ph), Math.Sin(ph));
                }
                hTruePhysicalDb[k] = 20.0 * Math.Log10(Math.Max(1e-4, hk.Magnitude));
                double rxMag = Math.Sqrt(rxTimeRe[k] * rxTimeRe[k] + rxTimeIm[k] * rxTimeIm[k]);
                specPhysicalDb[k] = 20.0 * Math.Log10(Math.Max(1e-5, rxMag));
                if (isPilot[k])
                {
                    pilotIdx.Add(k);
                    pilotH.Add(new Complex(rxTimeRe[k], rxTimeIm[k]));
                }
            }

            // Linear interpolation between pilots (physical bin space 0..N-1)
            for (int k = 0; k < nFft; k++)
            {
                if (pilotIdx.Count == 0) hEst[k] = Complex.One;
                else if (k <= pilotIdx[0]) hEst[k] = pilotH[0];
                else if (k >= pilotIdx[pilotIdx.Count - 1]) hEst[k] = pilotH[pilotH.Count - 1];
                else
                {
                    int p = 0;
                    while (p < pilotIdx.Count - 1 && pilotIdx[p + 1] < k) p++;
                    double frac = (double)(k - pilotIdx[p]) / Math.Max(1, pilotIdx[p + 1] - pilotIdx[p]);
                    hEst[k] = pilotH[p] * (1.0 - frac) + pilotH[p + 1] * frac;
                }
            }

            // Build fftshifted arrays for centered plotting (-N/2 .. +N/2-1, DC at 0)
            for (int m = 0; m < nFft; m++)
            {
                int physK = (m + nFft / 2) % nFft;
                subIdx[m] = m - nFft / 2;
                hTrueDb[m] = hTruePhysicalDb[physK];
                hEstDb[m] = 20.0 * Math.Log10(Math.Max(1e-4, hEst[physK].Magnitude));
                specDb[m] = specPhysicalDb[physK];
            }

            var rxI = new List<double>();
            var rxQ = new List<double>();
            double errP = 0.0, refP = 0.0;
            for (int k = 0; k < nFft; k++)
            {
                if (!isData[k]) continue;
                Complex eq = new Complex(rxTimeRe[k], rxTimeIm[k]) / (hEst[k].Magnitude > 1e-6 ? hEst[k] : Complex.One);
                rxI.Add(eq.Real);
                rxQ.Add(eq.Imaginary);
                double ei = eq.Real - txFreqRe[k];
                double eqv = eq.Imaginary - txFreqIm[k];
                errP += ei * ei + eqv * eqv;
                refP += txFreqRe[k] * txFreqRe[k] + txFreqIm[k] * txFreqIm[k];
            }

            double evmPct = 100.0 * Math.Sqrt(errP / Math.Max(1e-12, refP));
            double evmDb = 20.0 * Math.Log10(Math.Max(1e-6, evmPct / 100.0));

            return new OfdmLinkResult
            {
                SubcarrierIdx = subIdx,
                ChannelMagDb = hTrueDb,
                EstChannelMagDb = hEstDb,
                RxI = rxI.ToArray(),
                RxQ = rxQ.ToArray(),
                SpectrumDb = specDb,
                EvmPercent = evmPct,
                EvmDb = evmDb,
                PaprDb = paprDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE 802.11 OFDM (N={0}, CP={1}, 16-QAM, SNR={2:F0}dB): Equalized EVM={3:F2}% ({4:F1} dB) | PAPR={5:F2} dB",
                    nFft, cp, snrDb, evmPct, evmDb, paprDb)
            };
        }

        // ==============================================================
        // 6. 3D UPA PLANAR PHASED ARRAY PATTERN (THETA x PHI)
        // ==============================================================
        public static PlanarArray3DResult ComputePlanarArray3DPattern(
            int nx = 8, int ny = 8, double dxLambda = 0.5, double dyLambda = 0.5,
            double steerThetaDeg = 20.0, double steerPhiDeg = 30.0)
        {
            int mx = Math.Max(2, Math.Min(16, nx));
            int my = Math.Max(2, Math.Min(16, ny));
            double th0 = steerThetaDeg * Math.PI / 180.0;
            double ph0 = steerPhiDeg * Math.PI / 180.0;
            double u0 = Math.Sin(th0) * Math.Cos(ph0);
            double v0 = Math.Sin(th0) * Math.Sin(ph0);

            const int nTh = 45;
            const int nPh = 45;
            var pat = new double[nTh, nPh];
            var thArr = new double[nTh];
            var phArr = new double[nPh];
            var cutAz = new double[nTh];

            double sumGainLin = 0.0;
            int cnt = 0;
            for (int r = 0; r < nTh; r++)
            {
                double thDeg = -90.0 + 180.0 * r / (nTh - 1);
                thArr[r] = thDeg;
                double th = thDeg * Math.PI / 180.0;
                for (int c = 0; c < nPh; c++)
                {
                    double phDeg = 360.0 * c / (nPh - 1);
                    phArr[c] = phDeg;
                    double ph = phDeg * Math.PI / 180.0;
                    double u = Math.Sin(th) * Math.Cos(ph);
                    double v = Math.Sin(th) * Math.Sin(ph);

                    Complex af = Complex.Zero;
                    for (int ix = 0; ix < mx; ix++)
                        for (int iy = 0; iy < my; iy++)
                        {
                            double phase = 2.0 * Math.PI * (ix * dxLambda * (u - u0) + iy * dyLambda * (v - v0));
                            af += new Complex(Math.Cos(phase), Math.Sin(phase));
                        }
                    double elem = Math.Max(0.0, Math.Cos(th));
                    double normMag = (af.Magnitude / (mx * my)) * elem;
                    double db = Math.Max(-45.0, 20.0 * Math.Log10(Math.Max(1e-4, normMag)));
                    pat[r, c] = db;
                    sumGainLin += normMag * normMag * Math.Abs(Math.Sin(th));
                    cnt++;
                    if (c == 0) cutAz[r] = db;
                }
            }
            double dirLin = (4.0 * (nTh - 1) * (nPh - 1)) / Math.Max(1e-6, sumGainLin * Math.PI); // FIX RF-60: 4pi vs 2pi
            double dirDbi = 10.0 * Math.Log10(Math.Max(1.0, dirLin));

            return new PlanarArray3DResult
            {
                PatternDb = pat,
                ThetaDeg = thArr,
                PhiDeg = phArr,
                DirectivityDbi = dirDbi,
                CutAzimuthDb = cutAz,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "3D UPA Planar Array ({0}x{1}, steer θ={2:F0}° φ={3:F0}°): Est. Directivity={4:F1} dBi",
                    mx, my, steerThetaDeg, steerPhiDeg, dirDbi)
            };
        }

        // ==============================================================
        // 7. 77 GHZ AUTOMOTIVE FMCW 2D-FFT RADAR, MP-DPD & ESPRIT
        // ==============================================================
        public static FmcwRadarResult SimulateFmcwRadar2D(double bwMhz = 150.0, double fcGhz = 77.0, double chirpUs = 40.0, int numChirps = 32)
        {
            double bw = Math.Max(10e6, bwMhz * 1e6);
            double fc = Math.Max(1e9, fcGhz * 1e9);
            double tc = Math.Max(5e-6, chirpUs * 1e-6);
            int nChirps = FftEngine.NextPowerOfTwo(Math.Max(8, Math.Min(64, numChirps)));
            const int nAdc = 128;
            double fsAdc = nAdc / tc;
            double slope = bw / tc;
            double lambda = C0 / fc;

            // Targets: (range m, vel m/s, amplitude)
            double[] rTgt = { 18.0, 42.0, 68.0 };
            double[] vTgt = { 16.0, -12.0, 5.0 };
            double[] aTgt = { 1.0, 0.72, 0.55 };

            var rng = new Random(77);
            var cubeRe = new double[nChirps, nAdc];
            var cubeIm = new double[nChirps, nAdc];

            for (int m = 0; m < nChirps; m++)
            {
                var sRe = new double[nAdc];
                var sIm = new double[nAdc];
                for (int n = 0; n < nAdc; n++)
                {
                    double tFast = n / fsAdc;
                    double tSlow = m * tc;
                    Complex beat = Complex.Zero;
                    for (int k = 0; k < rTgt.Length; k++)
                    {
                        double tau = 2.0 * (rTgt[k] + vTgt[k] * tSlow) / C0;
                        double ph = 2.0 * Math.PI * (slope * tau * tFast + fc * tau);
                        beat += aTgt[k] * new Complex(Math.Cos(ph), Math.Sin(ph));
                    }
                    double win = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * n / (nAdc - 1)));
                    sRe[n] = (beat.Real + 0.08 * NextGaussian(rng)) * win;
                    sIm[n] = (beat.Imaginary + 0.08 * NextGaussian(rng)) * win;
                }
                FftEngine.Forward(sRe, sIm);
                for (int r = 0; r < nAdc; r++) { cubeRe[m, r] = sRe[r]; cubeIm[m, r] = sIm[r]; }
            }

            // Second FFT across slow time (Doppler); complex beat covers full [0..nAdc) unambiguous range
            int nRange = nAdc;
            var magTmp = new double[nChirps, nRange];
            double maxVal = 1e-12;
            for (int r = 0; r < nRange; r++)
            {
                var dRe = new double[nChirps];
                var dIm = new double[nChirps];
                for (int m = 0; m < nChirps; m++)
                {
                    double win = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * m / (nChirps - 1)));
                    dRe[m] = cubeRe[m, r] * win;
                    dIm[m] = cubeIm[m, r] * win;
                }
                FftEngine.Forward(dRe, dIm);
                for (int d = 0; d < nChirps; d++)
                {
                    int shifted = (d + nChirps / 2) % nChirps;
                    double mag = Math.Sqrt(dRe[shifted] * dRe[shifted] + dIm[shifted] * dIm[shifted]);
                    magTmp[d, r] = mag;
                    if (mag > maxVal) maxVal = mag;
                }
            }

            double rRes = C0 / (2.0 * bw);
            double vUnamb = lambda / (2.0 * tc);
            double vRes = vUnamb / nChirps;
            var rdDb = new double[nChirps, nRange];
            var rAxis = new double[nRange];
            var vAxis = new double[nChirps];
            var rProfDb = new double[nRange];
            var peakPwr = new double[nRange];

            for (int r = 0; r < nRange; r++)
            {
                rAxis[r] = r * rRes;
                double maxP = 0.0;
                for (int d = 0; d < nChirps; d++)
                {
                    double p = (magTmp[d, r] / maxVal) * (magTmp[d, r] / maxVal);
                    if (p > maxP) maxP = p;
                    rdDb[d, r] = Math.Max(-55.0, 20.0 * Math.Log10(Math.Max(1e-5, magTmp[d, r] / maxVal)));
                }
                peakPwr[r] = maxP;
                rProfDb[r] = Math.Max(-55.0, 10.0 * Math.Log10(Math.Max(1e-12, maxP)));
            }
            for (int d = 0; d < nChirps; d++) vAxis[d] = ((double)d / nChirps - 0.5) * vUnamb;

            var cfarDb = new double[nRange];
            int det = 0; bool inPk = false;
            for (int r = 0; r < nRange; r++)
            {
                double sum = 0.0; int cnt = 0;
                for (int k = r - 10; k <= r + 10; k++)
                    if (k >= 0 && k < nRange && Math.Abs(k - r) > 2) { sum += peakPwr[k]; cnt++; }
                double alpha = cnt > 0 ? cnt * (Math.Pow(1e-4, -1.0 / cnt) - 1.0) : 12.0;
                cfarDb[r] = Math.Max(-55.0, Math.Min(0.0, 10.0 * Math.Log10(Math.Max(1e-12, (sum / Math.Max(1, cnt)) * alpha))));
                bool ab = rProfDb[r] > cfarDb[r];
                if (ab && !inPk) { det++; inPk = true; } else if (!ab) inPk = false;
            }

            return new FmcwRadarResult
            {
                RangeDopplerDb = rdDb,
                RangeAxisM = rAxis,
                VelocityAxisMps = vAxis,
                RangeProfileDb = rProfDb,
                CfarThreshDb = cfarDb,
                RangeResolutionM = rRes,
                VelocityResolutionMps = vRes,
                DetectedTargets = det,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "77 GHz FMCW 2D-FFT Radar (BW={0:F0}MHz, Tc={1:F0}µs): ΔR={2:F2}m, Δv={3:F2}m/s | CA-CFAR Targets={4}",
                    bwMhz, chirpUs, rRes, vRes, det)
            };
        }

        public static MemoryPolyDpdResult TrainMemoryPolynomialDpd(int polyOrderK = 5, int memoryDepthM = 3)
        {
            int kOrd = Math.Max(3, Math.Min(7, polyOrderK | 1));
            int mDep = Math.Max(1, Math.Min(4, memoryDepthM));
            const int n = 1024;
            var rng = new Random(909);

            // Generate centered wideband multi-carrier OFDM-like baseband signal (symmetric +/-39 bins around DC)
            var xRe = new double[n];
            var xIm = new double[n];
            for (int k = -39; k <= 39; k++)
            {
                if (k == 0) continue;
                double ph = rng.NextDouble() * 2.0 * Math.PI;
                for (int i = 0; i < n; i++)
                {
                    double a = 2.0 * Math.PI * k * i / n + ph;
                    xRe[i] += Math.Cos(a);
                    xIm[i] += Math.Sin(a);
                }
            }
            double rms = 0.0;
            for (int i = 0; i < n; i++) rms += xRe[i] * xRe[i] + xIm[i] * xIm[i];
            rms = Math.Sqrt(rms / n);
            for (int i = 0; i < n; i++) { xRe[i] *= 0.35 / rms; xIm[i] *= 0.35 / rms; }

            // Nonlinear PA with memory: y(n) = sum a_{k,m} x(n-m)|x(n-m)|^(k-1)
            Complex[] paBefore = ApplyMemoryPa(xRe, xIm);

            // Indirect Learning Architecture (ILA): regress basis(z_norm) -> x(n)
            int nTerms = ((kOrd + 1) / 2) * mDep;
            var phi = new Complex[n, nTerms];
            var target = new Complex[n];
            for (int i = mDep; i < n; i++)
            {
                target[i] = new Complex(xRe[i], xIm[i]);
                int col = 0;
                for (int m = 0; m < mDep; m++)
                {
                    Complex z = paBefore[i - m];
                    double zMag = z.Magnitude;
                    for (int k = 1; k <= kOrd; k += 2)
                        phi[i, col++] = z * Math.Pow(zMag, k - 1);
                }
            }

            Complex[] wDpd = SolveComplexRidge(phi, target, n, nTerms, 1e-6);

            // Apply DPD u = Phi(x) * wDpd, then pass u through nonlinear memory PA
            var uRe = (double[])xRe.Clone();
            var uIm = (double[])xIm.Clone();
            for (int i = mDep; i < n; i++)
            {
                Complex u = Complex.Zero;
                int col = 0;
                for (int m = 0; m < mDep; m++)
                {
                    Complex x = new Complex(xRe[i - m], xIm[i - m]);
                    double xm = x.Magnitude;
                    for (int k = 1; k <= kOrd; k += 2)
                        u += wDpd[col++] * x * Math.Pow(xm, k - 1);
                }
                uRe[i] = u.Real; uIm[i] = u.Imaginary;
            }
            Complex[] paAfter = ApplyMemoryPa(uRe, uIm);

            double[] fMhz, psdBef, psdAft;
            double acprBef = ComputeCenteredAcpr(paBefore, 20.0, out fMhz, out psdBef);
            double acprAft = ComputeCenteredAcpr(paAfter, 20.0, out fMhz, out psdAft);

            // Estimate bulk complex gain g = sum(conj(x)*y)/sum(|x|^2) before computing aligned EVM
            Complex numG = Complex.Zero;
            double denG = 0.0;
            for (int i = mDep + 10; i < n; i++)
            {
                Complex xC = new Complex(xRe[i], xIm[i]);
                numG += Complex.Conjugate(xC) * paAfter[i];
                denG += xRe[i] * xRe[i] + xIm[i] * xIm[i];
            }
            Complex gBulk = denG > 1e-12 ? (numG / denG) : Complex.One;
            if (gBulk.Magnitude < 1e-9) gBulk = Complex.One;

            double errP = 0.0, refP = 0.0;
            for (int i = mDep + 10; i < n; i++)
            {
                Complex aligned = paAfter[i] / gBulk;
                double ei = aligned.Real - xRe[i];
                double eq = aligned.Imaginary - xIm[i];
                errP += ei * ei + eq * eq;
                refP += xRe[i] * xRe[i] + xIm[i] * xIm[i];
            }
            double evmPct = 100.0 * Math.Sqrt(errP / Math.Max(1e-12, refP));

            return new MemoryPolyDpdResult
            {
                FreqMhz = fMhz,
                PaBeforePsdDb = psdBef,
                PaAfterDpdPsdDb = psdAft,
                AcprBeforeDb = acprBef,
                AcprAfterDb = acprAft,
                AcprImprovementDb = acprBef - acprAft,
                EvmAfterPct = evmPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Memory-Polynomial DPD (K={0}, M={1}, BW=20 MHz, gain-aligned): ACPR {2:F1} -> {3:F1} dBc (Gain={4:F1} dB) | EVM={5:F2}%",
                    kOrd, mDep, acprBef, acprAft, acprBef - acprAft, evmPct)
            };
        }

        public static CoherentDoaResult CompareEspritAndSpatialSmoothing(int mElements = 10, double snrDb = 18.0, double angle1Deg = -18.0, double angle2Deg = 22.0)
        {
            int m = Math.Max(6, Math.Min(16, mElements));
            const int nSnap = 200;
            var rng = new Random(314);
            double sigP = 1.0;
            double noiseStd = Math.Sqrt(sigP * Math.Pow(10.0, -snrDb / 10.0) * 0.5);

            // Coherent multipath sources (identical waveform!) -> Standard MUSIC merges/fails, FB-SS MUSIC + ESPRIT succeed
            var xSnap = new Complex[m, nSnap];
            double[] degs = { angle1Deg, angle2Deg };
            for (int n = 0; n < nSnap; n++)
            {
                double ph = 0.45 * n;
                Complex s0 = new Complex(Math.Cos(ph), Math.Sin(ph));
                Complex s1 = s0 * new Complex(0.85, 0.35); // coherent reflection!
                Complex[] s = { s0, s1 };
                for (int r = 0; r < m; r++)
                {
                    Complex val = Complex.Zero;
                    for (int k = 0; k < 2; k++)
                    {
                        double kd = Math.PI * r * Math.Sin(degs[k] * Math.PI / 180.0);
                        val += s[k] * new Complex(Math.Cos(kd), Math.Sin(kd));
                    }
                    xSnap[r, n] = val + new Complex(noiseStd * NextGaussian(rng), noiseStd * NextGaussian(rng));
                }
            }

            // Full covariance R (m x m)
            var rFull = BuildSampleCov(xSnap, 0, m, nSnap);
            // Forward-Backward Spatial Smoothing with subarray size pSub = m - 2
            int pSub = m - 2;
            var rSmooth = new Complex[pSub, pSub];
            int nSub = m - pSub + 1;
            for (int sub = 0; sub < nSub; sub++)
            {
                Complex[,] rSub = BuildSampleCov(xSnap, sub, pSub, nSnap);
                for (int i = 0; i < pSub; i++)
                    for (int j = 0; j < pSub; j++)
                        rSmooth[i, j] += (rSub[i, j] + Complex.Conjugate(rSub[pSub - 1 - i, pSub - 1 - j])) / (2.0 * nSub);
            }

            const int nAng = 181;
            var angAxis = new double[nAng];
            double[] musFull = ComputeMusicSpectrum(rFull, m, 2, angAxis);
            double[] musSmooth = ComputeMusicSpectrum(rSmooth, pSub, 2, angAxis);

            // 1D TLS/LS-ESPRIT on smoothed covariance top-2 signal eigenvectors
            double[] espritAngles = EstimateEspritAngles(rSmooth, pSub, 2);

            return new CoherentDoaResult
            {
                AnglesDeg = angAxis,
                StandardMusicDb = musFull,
                SmoothedMusicDb = musSmooth,
                EspritAnglesDeg = espritAngles,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Coherent Multipath DOA ({0:F0}°, {1:F0}°): FB-Spatial-Smoothing + ESPRIT=[{2:F1}°, {3:F1}°]",
                    angle1Deg, angle2Deg, espritAngles[0], espritAngles[1])
            };
        }

        // ---- Private RF Math Helpers ----
        private static LnaCirclePoint SampleSmithCircle(Complex center, double radius)
        {
            const int n = 65;
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n; i++)
            {
                double a = 2.0 * Math.PI * i / (n - 1);
                re[i] = center.Real + radius * Math.Cos(a);
                im[i] = center.Imaginary + radius * Math.Sin(a);
            }
            return new LnaCirclePoint { Re = re, Im = im };
        }

        private static double Erfc(double x)
        {
            // Abramowitz & Stegun 7.1.26 high-accuracy approximation
            double z = Math.Abs(x);
            double t = 1.0 / (1.0 + 0.3275911 * z);
            double poly = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429))));
            double res = poly * Math.Exp(-z * z);
            return x >= 0.0 ? res : (2.0 - res);
        }

        // Standard Gray-coded 4-PAM and 8-PAM mappings (bit label -> ordered amplitude index)
        private static readonly int[] Gray4Enc = { 0, 1, 3, 2 };          // 00->-3, 01->-1, 11->+1, 10->+3
        private static readonly int[] Gray4Dec = { 0, 1, 3, 2 };          // ordered level idx -> Gray symbol
        private static readonly int[] Gray8Enc = { 0, 1, 3, 2, 7, 6, 4, 5 }; // 000->-7, 001->-5, 011->-3, 010->-1, 110->+1, 111->+3, 101->+5, 100->+7
        private static readonly int[] Gray8Dec = { 0, 1, 3, 2, 6, 7, 5, 4 }; // ordered level idx {-7,-5,-3,-1,+1,+3,+5,+7} -> Gray symbol

        private static void MapSymbol(RfDigitalModScheme scheme, int sym, out double iVal, out double qVal)
        {
            if (scheme == RfDigitalModScheme.Bpsk) { iVal = sym == 0 ? -1.0 : 1.0; qVal = 0.0; return; }
            if (scheme == RfDigitalModScheme.Qpsk)
            {
                const double s = 0.70710678;
                iVal = (sym & 1) == 0 ? -s : s;
                qVal = (sym & 2) == 0 ? -s : s;
                return;
            }
            if (scheme == RfDigitalModScheme.Qam16)
            {
                int ix = sym & 3, qx = (sym >> 2) & 3;
                iVal = (-3.0 + 2.0 * Gray4Enc[ix]) / Math.Sqrt(10.0);
                qVal = (-3.0 + 2.0 * Gray4Enc[qx]) / Math.Sqrt(10.0);
                return;
            }
            int i6 = sym & 7, q6 = (sym >> 3) & 7;
            iVal = (-7.0 + 2.0 * Gray8Enc[i6]) / Math.Sqrt(42.0);
            qVal = (-7.0 + 2.0 * Gray8Enc[q6]) / Math.Sqrt(42.0);
        }

        private static int DemapSymbol(RfDigitalModScheme scheme, double iVal, double qVal)
        {
            if (scheme == RfDigitalModScheme.Bpsk) return iVal >= 0.0 ? 1 : 0;
            if (scheme == RfDigitalModScheme.Qpsk) return (iVal >= 0.0 ? 1 : 0) | (qVal >= 0.0 ? 2 : 0);
            if (scheme == RfDigitalModScheme.Qam16)
            {
                double sc = Math.Sqrt(10.0);
                return NearestGray4(iVal * sc) | (NearestGray4(qVal * sc) << 2);
            }
            double sc6 = Math.Sqrt(42.0);
            return NearestGray8(iVal * sc6) | (NearestGray8(qVal * sc6) << 3);
        }

        private static int NearestGray4(double v)
        {
            int levelIdx = v < -2.0 ? 0 : (v < 0.0 ? 1 : (v < 2.0 ? 2 : 3));
            return Gray4Dec[levelIdx];
        }

        private static int NearestGray8(double v)
        {
            int levelIdx = v < -6.0 ? 0
                : (v < -4.0 ? 1
                : (v < -2.0 ? 2
                : (v < 0.0 ? 3
                : (v < 2.0 ? 4
                : (v < 4.0 ? 5
                : (v < 6.0 ? 6 : 7))))));
            return Gray8Dec[levelIdx];
        }

        private static Complex[] ApplyMemoryPa(double[] xRe, double[] xIm)
        {
            int n = xRe.Length;
            var y = new Complex[n];
            for (int i = 0; i < n; i++)
            {
                Complex x0 = new Complex(xRe[i], xIm[i]);
                Complex x1 = i >= 1 ? new Complex(xRe[i - 1], xIm[i - 1]) : Complex.Zero;
                Complex x2 = i >= 2 ? new Complex(xRe[i - 2], xIm[i - 2]) : Complex.Zero;
                double m0 = x0.Magnitude, m1 = x1.Magnitude;
                y[i] = new Complex(1.0, 0.04) * x0 - new Complex(0.20, -0.06) * x0 * m0 * m0
                     + new Complex(0.035, -0.01) * x0 * m0 * m0 * m0 * m0
                     + new Complex(0.06, 0.02) * x1 - new Complex(0.02, 0.008) * x1 * m1 * m1
                     + new Complex(0.015, -0.005) * x2;
            }
            return y;
        }

        private static Complex[] SolveComplexRidge(Complex[,] phi, Complex[] target, int nRows, int nCols, double ridge)
        {
            var g = new Complex[nCols, nCols + 1];
            for (int r = 0; r < nCols; r++)
            {
                for (int c = 0; c < nCols; c++)
                {
                    Complex acc = Complex.Zero;
                    for (int i = 0; i < nRows; i++) acc += Complex.Conjugate(phi[i, r]) * phi[i, c];
                    g[r, c] = acc + (r == c ? new Complex(ridge, 0.0) : Complex.Zero);
                }
                Complex rhs = Complex.Zero;
                for (int i = 0; i < nRows; i++) rhs += Complex.Conjugate(phi[i, r]) * target[i];
                g[r, nCols] = rhs;
            }
            for (int col = 0; col < nCols; col++)
            {
                int piv = col;
                for (int r = col + 1; r < nCols; r++)
                    if (g[r, col].Magnitude > g[piv, col].Magnitude) piv = r;
                for (int c = col; c <= nCols; c++) { Complex t = g[col, c]; g[col, c] = g[piv, c]; g[piv, c] = t; }
                Complex diag = g[col, col].Magnitude < 1e-12 ? new Complex(1e-12, 0.0) : g[col, col];
                for (int r = col + 1; r < nCols; r++)
                {
                    Complex f = g[r, col] / diag;
                    for (int c = col; c <= nCols; c++) g[r, c] -= f * g[col, c];
                }
            }
            var w = new Complex[nCols];
            for (int r = nCols - 1; r >= 0; r--)
            {
                Complex s = g[r, nCols];
                for (int c = r + 1; c < nCols; c++) s -= g[r, c] * w[c];
                w[r] = s / (g[r, r].Magnitude < 1e-12 ? new Complex(1e-12, 0.0) : g[r, r]);
            }
            return w;
        }

        private static double ComputeCenteredAcpr(Complex[] sig, double bwMhz, out double[] fMhz, out double[] psdDb)
        {
            int n = sig.Length;
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (n - 1)));
                re[i] = sig[i].Real * w;
                im[i] = sig[i].Imaginary * w;
            }
            FftEngine.Forward(re, im);

            fMhz = new double[n];
            psdDb = new double[n];
            double inBand = 0.0, adjBand = 0.0;
            double maxP = 1e-18;
            var pShift = new double[n];
            int bIn = Math.Max(4, (int)Math.Round(0.045 * n));   // +/- 4.5% around DC (2*bIn + 1 bins)
            int bGuard = Math.Max(2, (int)Math.Round(0.015 * n));
            int bAdjEnd = Math.Min(n / 2 - 1, bIn + bGuard + (2 * bIn + 1)); // Equal channel BW for accurate ACPR (dBc)
            for (int k = 0; k < n; k++)
            {
                int src = (k + n / 2) % n;
                double p = re[src] * re[src] + im[src] * im[src];
                pShift[k] = p;
                if (p > maxP) maxP = p;
                fMhz[k] = ((double)k / n - 0.5) * bwMhz;
                int distFromDc = Math.Abs(src <= n / 2 ? src : src - n);
                if (distFromDc >= 1 && distFromDc <= bIn) inBand += p;
                else if (distFromDc > bIn + bGuard && distFromDc <= bAdjEnd) adjBand += p;
            }
            for (int k = 0; k < n; k++) psdDb[k] = Math.Max(-80.0, 10.0 * Math.Log10(Math.Max(1e-12, pShift[k] / maxP)));
            return 10.0 * Math.Log10(Math.Max(1e-15, adjBand) / Math.Max(1e-15, inBand));
        }

        private static Complex[,] BuildSampleCov(Complex[,] xSnap, int rowOff, int subSize, int nSnap)
        {
            var cov = new Complex[subSize, subSize];
            for (int r = 0; r < subSize; r++)
                for (int c = 0; c < subSize; c++)
                {
                    Complex acc = Complex.Zero;
                    for (int n = 0; n < nSnap; n++)
                        acc += xSnap[rowOff + r, n] * Complex.Conjugate(xSnap[rowOff + c, n]);
                    cov[r, c] = acc / nSnap;
                }
            return cov;
        }

        private static void HermitianEigen(Complex[,] h, int n, out double[] eigVals, out Complex[,] eigVecs)
        {
            // Embed Hermitian H into 2n x 2n real symmetric [[Re,-Im],[Im,Re]] and run Jacobi
            int dim = 2 * n;
            var a = new double[dim, dim];
            var v = new double[dim, dim];
            for (int i = 0; i < dim; i++) v[i, i] = 1.0;
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    a[r, c] = h[r, c].Real;
                    a[r + n, c + n] = h[r, c].Real;
                    a[r, c + n] = -h[r, c].Imaginary;
                    a[r + n, c] = h[r, c].Imaginary;
                }

            int maxIter = Math.Max(20 * dim, 4 * dim * dim);
            for (int it = 0; it < maxIter; it++)
            {
                int p = 0, q = 1; double maxOff = 0.0;
                for (int r = 0; r < dim; r++)
                    for (int c = r + 1; c < dim; c++)
                        if (Math.Abs(a[r, c]) > maxOff) { maxOff = Math.Abs(a[r, c]); p = r; q = c; }
                if (maxOff < 1e-12) break;
                double diff = a[q, q] - a[p, p];
                double phi = Math.Abs(diff) < 1e-14 ? (Math.PI * 0.25) : 0.5 * Math.Atan2(2.0 * a[p, q], diff);
                double cs = Math.Cos(phi), sn = Math.Sin(phi);
                double app = a[p, p], aqq = a[q, q], apq = a[p, q];
                a[p, p] = cs * cs * app - 2.0 * sn * cs * apq + sn * sn * aqq;
                a[q, q] = sn * sn * app + 2.0 * sn * cs * apq + cs * cs * aqq;
                a[p, q] = 0.0; a[q, p] = 0.0;
                for (int r = 0; r < dim; r++)
                {
                    if (r == p || r == q) continue;
                    double arp = a[r, p], arq = a[r, q];
                    a[r, p] = cs * arp - sn * arq; a[p, r] = a[r, p];
                    a[r, q] = sn * arp + cs * arq; a[q, r] = a[r, q];
                }
                for (int r = 0; r < dim; r++)
                {
                    double vrp = v[r, p], vrq = v[r, q];
                    v[r, p] = cs * vrp - sn * vrq;
                    v[r, q] = sn * vrp + cs * vrq;
                }
            }

            // Sort descending and deduplicate paired eigenvalues
            var order = new int[dim];
            for (int i = 0; i < dim; i++) order[i] = i;
            Array.Sort(order, delegate(int x, int y) { return a[y, y].CompareTo(a[x, x]); });

            eigVals = new double[n];
            eigVecs = new Complex[n, n];
            for (int k = 0; k < n; k++)
            {
                int col = order[2 * k];
                eigVals[k] = a[col, col];
                for (int r = 0; r < n; r++)
                    eigVecs[r, k] = new Complex(v[r, col], v[r + n, col]);
            }
        }

        private static double[] ComputeMusicSpectrum(Complex[,] cov, int m, int nSources, double[] angAxis)
        {
            double[] vals; Complex[,] vecs;
            HermitianEigen(cov, m, out vals, out vecs);

            var spec = new double[angAxis.Length];
            double maxDb = -100.0;
            for (int i = 0; i < angAxis.Length; i++)
            {
                double th = -90.0 + i;
                angAxis[i] = th;
                double s = Math.Sin(th * Math.PI / 180.0);
                double denom = 0.0;
                for (int col = nSources; col < m; col++)
                {
                    Complex proj = Complex.Zero;
                    for (int r = 0; r < m; r++)
                    {
                        double kd = Math.PI * r * s;
                        proj += Complex.Conjugate(vecs[r, col]) * new Complex(Math.Cos(kd), Math.Sin(kd));
                    }
                    denom += proj.Magnitude * proj.Magnitude;
                }
                double db = 10.0 * Math.Log10(1.0 / Math.Max(1e-8, denom));
                spec[i] = db;
                if (db > maxDb) maxDb = db;
            }
            for (int i = 0; i < spec.Length; i++) spec[i] = Math.Max(-45.0, spec[i] - maxDb);
            return spec;
        }

        private static double[] EstimateEspritAngles(Complex[,] cov, int m, int nSources)
        {
            double[] vals; Complex[,] vecs;
            HermitianEigen(cov, m, out vals, out vecs);

            // E1 = Us[0..m-2, 0..1], E2 = Us[1..m-1, 0..1]; Psi = (E1^H E1)^-1 (E1^H E2)
            int sub = m - 1;
            var e1 = new Complex[sub, 2];
            var e2 = new Complex[sub, 2];
            for (int r = 0; r < sub; r++)
                for (int c = 0; c < 2; c++) { e1[r, c] = vecs[r, c]; e2[r, c] = vecs[r + 1, c]; }

            Complex a00 = Complex.Zero, a01 = Complex.Zero, a10 = Complex.Zero, a11 = Complex.Zero;
            Complex b00 = Complex.Zero, b01 = Complex.Zero, b10 = Complex.Zero, b11 = Complex.Zero;
            for (int r = 0; r < sub; r++)
            {
                a00 += Complex.Conjugate(e1[r, 0]) * e1[r, 0];
                a01 += Complex.Conjugate(e1[r, 0]) * e1[r, 1];
                a10 += Complex.Conjugate(e1[r, 1]) * e1[r, 0];
                a11 += Complex.Conjugate(e1[r, 1]) * e1[r, 1];

                b00 += Complex.Conjugate(e1[r, 0]) * e2[r, 0];
                b01 += Complex.Conjugate(e1[r, 0]) * e2[r, 1];
                b10 += Complex.Conjugate(e1[r, 1]) * e2[r, 0];
                b11 += Complex.Conjugate(e1[r, 1]) * e2[r, 1];
            }
            Complex det = a00 * a11 - a01 * a10;
            if (det.Magnitude < 1e-12) return new[] { 0.0, 0.0 };
            Complex inv00 = a11 / det, inv01 = -a01 / det, inv10 = -a10 / det, inv11 = a00 / det;
            Complex p00 = inv00 * b00 + inv01 * b10;
            Complex p01 = inv00 * b01 + inv01 * b11;
            Complex p10 = inv10 * b00 + inv11 * b10;
            Complex p11 = inv10 * b01 + inv11 * b11;

            // Eigenvalues of 2x2 Psi: (tr +- sqrt(tr^2 - 4*detP)) / 2
            Complex tr = p00 + p11;
            Complex detP = p00 * p11 - p01 * p10;
            Complex disc = Complex.Sqrt(tr * tr - 4.0 * detP);
            Complex l1 = 0.5 * (tr + disc);
            Complex l2 = 0.5 * (tr - disc);

            double th1 = Math.Asin(Math.Max(-1.0, Math.Min(1.0, l1.Phase / Math.PI))) * 180.0 / Math.PI;
            double th2 = Math.Asin(Math.Max(-1.0, Math.Min(1.0, l2.Phase / Math.PI))) * 180.0 / Math.PI;
            var res = new[] { th1, th2 };
            Array.Sort(res);
            return res;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
