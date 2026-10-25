// =====================================================================
// ENF OcsFFT — Core / Signals / MsoSignalPeeler.cs
// ---------------------------------------------------------------------------
// R185 — ADAPTIVE PHASE-LOCKED SIGNAL PEELER, ZERO-PHASE FILTER, AND
//        MODULATION RECOVERY ENGINE FOR MIXED SIGNAL OSCILLOSCOPE (MSO).
//
// Solves the real-world composite de-mixing problem ("برگشت به گذشته"):
// given a composite capture x[n] = s_1[n] + s_2[n] + s_3[n] + w[n] where the
// operator only knows APPROXIMATE carrier / modulation parameters and NEVER
// knows the initial carrier phase, modulation phase, or exact amplitude,
// naive subtraction fails (phase mismatch causes constructive addition or
// waveform distortion). This engine locks exact frequency, phase, and
// complex envelope before subtracting or decoding:
//
//   1. PeelToneHarmonics  — coarse-to-fine Golden-Section spectral lock +
//                           exact 2x2 normal-equation [I, Q] Least-Squares
//                           projection across 1..H harmonics.
//   2. PeelAmLayer        — sub-Hz carrier lock + reflected zero-phase
//                           (filtfilt) complex-baseband envelope lock +
//                           exact passband reconstruction & subtraction.
//   3. PeelFmLayer        — reflected zero-phase complex-passband capture +
//                           instantaneous phase trajectory + 2x2 constant-
//                           envelope Least-Squares projection & subtraction.
//   4. CancelReference    — symmetric 13-tap Wiener / FIR Least-Squares
//                           cross-channel gain, polarity & delay/phase lock.
//   5. ZeroPhaseFilter    — reflected 4th-order (filtfilt) zero-phase
//                           Butterworth LPF / HPF / BandPass / BandStop.
//   6. Demodulate         — AM Envelope, FM Frequency Discriminator,
//                           BPSK Costas 2*theta Squaring-Loop Phase Lock,
//                           and ASK/OOK adaptive slicer with bit recovery.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum MsoPeelerMode
    {
        PeelToneHarmonics = 0,
        PeelAmLayer = 1,
        PeelFmLayer = 2,
        CancelReferenceChannel = 3,
        ZeroPhaseLowPass = 4,
        ZeroPhaseHighPass = 5,
        ZeroPhaseBandPass = 6,
        ZeroPhaseBandStop = 7,
        DemodAmEnvelope = 8,
        DemodFmDiscriminator = 9,
        DemodBpskCostas = 10,
        DemodAskOok = 11
    }

    public sealed class MsoPeelerRequest
    {
        public MsoPeelerMode Mode = MsoPeelerMode.PeelAmLayer;
        public double SampleRateHz = 200000.0;
        public double ApproxFreqHz = 20000.0;
        public double BandwidthOrModHz = 2500.0;
        public double SearchTolerancePct = 8.0;
        public int Harmonics = 1;
        public bool OutputExtractedLayer = false;
    }

    public sealed class MsoPeelerResult
    {
        public double[] OutputSamples;
        public double[] ExtractedComponent;
        public double LockedFrequencyHz;
        public double LockedPhaseDeg;
        public double LockedAmplitudeVolts;
        public double InputRmsVolts;
        public double OutputRmsVolts;
        public double SuppressionDb;
        public string DecodedBitsPreview;
        public string TelemetrySummary;
    }

    public static class MsoSignalPeeler
    {
        public static string ModeDisplayName(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelToneHarmonics: return "Peel Tone + Harmonics (Phase-Lock)";
                case MsoPeelerMode.PeelAmLayer: return "Peel AM Layer (Auto Fc/Phase/Env)";
                case MsoPeelerMode.PeelFmLayer: return "Peel FM Layer (Inst-Phase Lock)";
                case MsoPeelerMode.CancelReferenceChannel: return "Cancel Ref B (Wiener Phase/Gain)";
                case MsoPeelerMode.ZeroPhaseLowPass: return "Zero-Phase LPF (filtfilt 0\u00b0)";
                case MsoPeelerMode.ZeroPhaseHighPass: return "Zero-Phase HPF (filtfilt 0\u00b0)";
                case MsoPeelerMode.ZeroPhaseBandPass: return "Zero-Phase Band-Pass (0\u00b0)";
                case MsoPeelerMode.ZeroPhaseBandStop: return "Zero-Phase Notch / Band-Stop (0\u00b0)";
                case MsoPeelerMode.DemodAmEnvelope: return "Demod AM \u2192 Envelope Wave";
                case MsoPeelerMode.DemodFmDiscriminator: return "Demod FM \u2192 Freq Discriminator";
                case MsoPeelerMode.DemodBpskCostas: return "Decode BPSK (Costas Phase-Lock)";
                case MsoPeelerMode.DemodAskOok: return "Decode ASK / OOK \u2192 Bits";
                default: return mode.ToString();
            }
        }

        public static bool UsesReferenceChannel(MsoPeelerMode mode)
        {
            return mode == MsoPeelerMode.CancelReferenceChannel;
        }

        public static bool IsDemodMode(MsoPeelerMode mode)
        {
            return mode == MsoPeelerMode.DemodAmEnvelope
                || mode == MsoPeelerMode.DemodFmDiscriminator
                || mode == MsoPeelerMode.DemodBpskCostas
                || mode == MsoPeelerMode.DemodAskOok;
        }

        public static MsoPeelerResult Process(double[] input, double[] referenceB, MsoPeelerRequest req)
        {
            if (req == null) throw new ArgumentNullException("req");
            if (input == null || input.Length == 0)
            {
                return new MsoPeelerResult
                {
                    OutputSamples = new double[0],
                    ExtractedComponent = new double[0],
                    DecodedBitsPreview = "",
                    TelemetrySummary = "No samples available."
                };
            }

            int n = input.Length;
            double fs = req.SampleRateHz > 1.0 ? req.SampleRateHz : 1000.0;
            var cleanIn = new double[n];
            for (int i = 0; i < n; i++)
            {
                double v = input[i];
                cleanIn[i] = (double.IsNaN(v) || double.IsInfinity(v)) ? 0.0 : v;
            }

            double inRms = ComputeRmsAc(cleanIn);
            switch (req.Mode)
            {
                case MsoPeelerMode.PeelToneHarmonics:
                    return RunPeelToneHarmonics(cleanIn, fs, req, inRms);
                case MsoPeelerMode.PeelAmLayer:
                    return RunPeelAmLayer(cleanIn, fs, req, inRms);
                case MsoPeelerMode.PeelFmLayer:
                    return RunPeelFmLayer(cleanIn, fs, req, inRms);
                case MsoPeelerMode.CancelReferenceChannel:
                    return RunCancelReference(cleanIn, referenceB, fs, req, inRms);
                case MsoPeelerMode.ZeroPhaseLowPass:
                case MsoPeelerMode.ZeroPhaseHighPass:
                case MsoPeelerMode.ZeroPhaseBandPass:
                case MsoPeelerMode.ZeroPhaseBandStop:
                    return RunZeroPhaseFilter(cleanIn, fs, req, inRms);
                case MsoPeelerMode.DemodAmEnvelope:
                    return RunDemodAm(cleanIn, fs, req, inRms);
                case MsoPeelerMode.DemodFmDiscriminator:
                    return RunDemodFm(cleanIn, fs, req, inRms);
                case MsoPeelerMode.DemodBpskCostas:
                    return RunDemodBpsk(cleanIn, fs, req, inRms);
                case MsoPeelerMode.DemodAskOok:
                    return RunDemodAsk(cleanIn, fs, req, inRms);
                default:
                    return RunPeelToneHarmonics(cleanIn, fs, req, inRms);
            }
        }

        // ---- 1. Tone + Harmonics Exact VARPRO + Joint Gram Peeler ---------

        private static MsoPeelerResult RunPeelToneHarmonics(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.495 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 0.1, nyq);
            double tol = Clamp(req.SearchTolerancePct, 0.05, 45.0) * 0.01;
            double fLo = Math.Max(0.05, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi);

            int maxH = Math.Max(1, Math.Min(9, req.Harmonics));
            int activeH = 0;
            for (int h = 1; h <= maxH; h++)
            {
                if (h * fCoarse < nyq) activeH = h;
                else break;
            }
            if (activeH < 1) activeH = 1;

            // R186 VARPRO: refine fundamental fLock by maximizing exact joint multi-harmonic
            // projection energy over [fCoarse - 1.5*fs/N, fCoarse + 1.5*fs/N].
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, activeH, nyq);

            activeH = 0;
            for (int h = 1; h <= maxH; h++)
            {
                if (h * fLock < nyq) activeH = h;
                else break;
            }
            if (activeH < 1) activeH = 1;

            double[] coeffs = SolveHarmonicGramSystem(x, fs, fLock, activeH);
            // coeffs layout: [0]=DC, [2*(h-1)+1]=cos(h*w*n), [2*(h-1)+2]=sin(h*w*n)
            double a1 = coeffs[1];
            double b1 = coeffs[2];
            double fundAmp = Math.Sqrt(a1 * a1 + b1 * b1);
            double fundPhaseDeg = Math.Atan2(-b1, a1) * (180.0 / Math.PI);

            var extracted = new double[n];
            var cleaned = new double[n];
            double w0 = 2.0 * Math.PI * fLock / fs;
            for (int i = 0; i < n; i++)
            {
                double baseAng = w0 * i;
                double sumH = 0.0;
                for (int h = 1; h <= activeH; h++)
                {
                    double ang = h * baseAng;
                    sumH += coeffs[2 * h - 1] * Math.Cos(ang) + coeffs[2 * h] * Math.Sin(ang);
                }
                extracted[i] = sumH;
                cleaned[i] = x[i] - sumH;
            }

            return BuildPeelResult(req, cleaned, extracted, fLock, fundPhaseDeg, fundAmp, inRms,
                "VARPRO Tone Lock " + FormatHz(fLock) + " (H=" + activeH.ToString(CultureInfo.InvariantCulture) + ")");
        }

        // ---- 2. Adaptive 8th-Order Zero-Phase AM Layer Peeler -------------

        private static MsoPeelerResult RunPeelAmLayer(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 1.0, nyq);
            double tol = Clamp(req.SearchTolerancePct, 0.1, 40.0) * 0.01;
            double fLo = Math.Max(0.5, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi);
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, 1, nyq);
            double bwHz = Clamp(req.BandwidthOrModHz * 1.45, Math.Max(2.0, fs / n), Math.Min(0.42 * fs, 0.80 * fLock));

            double w = 2.0 * Math.PI * fLock / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }

            double[] iLp = FiltFiltButterworth4(iRaw, fs, bwHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, bwHz, false);

            // Synthesize in-phase & quadrature passband templates and solve exact 2x2 LS polish
            var uAm = new double[n];
            var vAm = new double[n];
            double meanI = 0.0, meanQ = 0.0;
            for (int i = 0; i < n; i++)
            {
                meanI += iLp[i];
                meanQ += qLp[i];
                double ang = w * i;
                double c = Math.Cos(ang);
                double s = Math.Sin(ang);
                uAm[i] = iLp[i] * c - qLp[i] * s;
                vAm[i] = iLp[i] * s + qLp[i] * c;
            }
            double gI, gQ;
            SolveTwoBasisLeastSquares(x, uAm, vAm, out gI, out gQ);
            if (Math.Abs(gI - 1.0) > 0.25 || Math.Abs(gQ) > 0.25)
            {
                gI = 1.0;
                gQ = 0.0;
            }

            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sAm = gI * uAm[i] + gQ * vAm[i];
                extracted[i] = sAm;
                cleaned[i] = x[i] - sAm;
            }
            meanI /= n;
            meanQ /= n;
            double scaleMag = Math.Sqrt(gI * gI + gQ * gQ);
            double carrierAmp = Math.Sqrt(meanI * meanI + meanQ * meanQ) * scaleMag;
            double carrierPhaseDeg = (Math.Atan2(meanQ, meanI) - Math.Atan2(gQ, gI)) * (180.0 / Math.PI);

            return BuildPeelResult(req, cleaned, extracted, fLock, carrierPhaseDeg, carrierAmp, inRms,
                "AM 8th-Ord Lock Fc=" + FormatHz(fLock) + ", EnvBW=" + FormatHz(bwHz));
        }

        // ---- 3. Centroid-Locked 2-Pass Iterative Constant-Envelope FM Peeler

        private static MsoPeelerResult RunPeelFmLayer(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double tolFrac = Clamp(req.SearchTolerancePct, 0.1, 35.0) * 0.01;
            double halfBw = Clamp(req.BandwidthOrModHz * 1.35, Math.Max(5.0, 2.0 * fs / n), Math.Min(0.42 * fs, 0.85 * fApprox));

            // Step A: Estimate energy-weighted FM carrier centroid inside search window
            double searchHalf = Clamp(halfBw + fApprox * tolFrac, halfBw, Math.Min(0.44 * fs, 0.90 * fApprox));
            double w0 = 2.0 * Math.PI * fApprox / fs;
            var iWide = new double[n];
            var qWide = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                iWide[i] = 2.0 * x[i] * Math.Cos(ang);
                qWide[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            iWide = FiltFiltButterworth4(iWide, fs, searchHalf, false);
            qWide = FiltFiltButterworth4(qWide, fs, searchHalf, false);
            double numDf = 0.0, denDf = 0.0;
            double scaleHz = fs / (2.0 * Math.PI);
            for (int i = 1; i < n; i++)
            {
                double re = iWide[i] * iWide[i - 1] + qWide[i] * qWide[i - 1];
                double im = qWide[i] * iWide[i - 1] - iWide[i] * qWide[i - 1];
                double pwr = iWide[i] * iWide[i] + qWide[i] * qWide[i];
                numDf += pwr * Math.Atan2(im, re) * scaleHz;
                denDf += pwr;
            }
            double dfCentroid = denDf > 1e-18
                ? Clamp(numDf / denDf, -fApprox * tolFrac, +fApprox * tolFrac)
                : 0.0;
            double fCenter = Clamp(fApprox + dfCentroid, 2.0, nyq);

            // Step B (Pass 1): Re-center at fCenter and filter with 8th-order zero-phase Butterworth
            double w = 2.0 * Math.PI * fCenter / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iBand = FiltFiltButterworth4(iRaw, fs, halfBw, false);
            double[] qBand = FiltFiltButterworth4(qRaw, fs, halfBw, false);

            var totPhase = new double[n];
            var uBasis = new double[n];
            var vBasis = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ph = w * i + Math.Atan2(qBand[i], iBand[i]);
                totPhase[i] = ph;
                uBasis[i] = Math.Cos(ph);
                vBasis[i] = Math.Sin(ph);
            }
            double alpha, beta;
            SolveTwoBasisLeastSquares(x, uBasis, vBasis, out alpha, out beta);
            double fmAmp = Math.Sqrt(alpha * alpha + beta * beta);

            // Step C (Pass 2): Quadrature residual phase refinement (cancels phase bias from adjacent carriers)
            if (fmAmp > 1e-9)
            {
                double carrierPsi = Math.Atan2(beta, alpha); // alpha*cos(ph)+beta*sin(ph) = fmAmp*cos(ph - carrierPsi)
                var qErrRaw = new double[n];
                double invAmp = 2.0 / fmAmp;
                for (int i = 0; i < n; i++)
                {
                    double est = alpha * uBasis[i] + beta * vBasis[i];
                    double res = x[i] - est;
                    // For s(t) = A cos(Phi), d s / d Phi = -A sin(Phi) -> quadrature error drives delta_Phi
                    double phiTrue = totPhase[i] - carrierPsi;
                    qErrRaw[i] = -res * Math.Sin(phiTrue) * invAmp;
                }
                double[] dPhi = FiltFiltButterworth4(qErrRaw, fs, halfBw, false);
                for (int i = 0; i < n; i++)
                {
                    double adj = Clamp(dPhi[i], -0.35, 0.35);
                    double ph2 = totPhase[i] + adj;
                    totPhase[i] = ph2;
                    uBasis[i] = Math.Cos(ph2);
                    vBasis[i] = Math.Sin(ph2);
                }
                SolveTwoBasisLeastSquares(x, uBasis, vBasis, out alpha, out beta);
                fmAmp = Math.Sqrt(alpha * alpha + beta * beta);
            }

            double initPhaseDeg = (totPhase[0] - Math.Atan2(beta, alpha)) * (180.0 / Math.PI);
            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sFm = alpha * uBasis[i] + beta * vBasis[i];
                extracted[i] = sFm;
                cleaned[i] = x[i] - sFm;
            }
            return BuildPeelResult(req, cleaned, extracted, fCenter, initPhaseDeg, fmAmp, inRms,
                "FM 2-Pass Lock Fc=" + FormatHz(fCenter) + ", \u00b1BW=" + FormatHz(halfBw));
        }

        // ---- 4. Cross-Channel 41-Tap Symmetric Wiener Reference Canceler --

        private static MsoPeelerResult RunCancelReference(double[] x, double[] refB, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            if (refB == null || refB.Length == 0)
            {
                return BuildPeelResult(req, (double[])x.Clone(), new double[n], 0.0, 0.0, 0.0, inRms,
                    "Ref B empty — select an active reference channel");
            }
            double[] b = MsoMathEngine.AlignAnalogLength(refB, n);
            const int halfTaps = 20; // 41 symmetric FIR taps (+-20 samples group-delay span) + 1 DC bias = 42 parameters
            const int dim = 2 * halfTaps + 2;

            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];

            for (int i = 0; i < n; i++)
            {
                for (int k = -halfTaps; k <= halfTaps; k++)
                {
                    int idx = i + k;
                    if (idx < 0) idx = 0;
                    else if (idx >= n) idx = n - 1;
                    row[k + halfTaps] = b[idx];
                }
                row[dim - 1] = 1.0;

                double xi = x[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++)
                    {
                        ata[r, c] += vr * row[c];
                    }
                }
            }
            double ridge = 1e-8 * Math.Max(1.0, ata[halfTaps, halfTaps] / n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }

            double[] weights = SolveLinearSystem(ata, atx, dim);
            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double pred = weights[dim - 1];
                for (int k = -halfTaps; k <= halfTaps; k++)
                {
                    int idx = i + k;
                    if (idx < 0) idx = 0;
                    else if (idx >= n) idx = n - 1;
                    pred += weights[k + halfTaps] * b[idx];
                }
                extracted[i] = pred;
                cleaned[i] = x[i] - pred;
            }
            double centerGain = weights[halfTaps];
            return BuildPeelResult(req, cleaned, extracted, 0.0, 0.0, Math.Abs(centerGain), inRms,
                "41-Tap Wiener Ref Lock (w0=" + centerGain.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + ")");
        }

        // ---- 5. Zero-Phase 8th-Order Surgical Filters (filtfilt 0 deg) ----

        private static MsoPeelerResult RunZeroPhaseFilter(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.485 * fs;
            double f1 = Clamp(req.ApproxFreqHz, 0.5, nyq);
            double bw = Clamp(req.BandwidthOrModHz, 1.0, nyq);
            double[] y;
            string label;

            if (req.Mode == MsoPeelerMode.ZeroPhaseLowPass)
            {
                y = FiltFiltButterworth4(x, fs, f1, false);
                label = "Zero-Phase 8th-Ord LPF Fc=" + FormatHz(f1);
            }
            else if (req.Mode == MsoPeelerMode.ZeroPhaseHighPass)
            {
                y = FiltFiltButterworth4(x, fs, f1, true);
                label = "Zero-Phase 8th-Ord HPF Fc=" + FormatHz(f1);
            }
            else
            {
                double fLo = Clamp(f1 - 0.5 * bw, 0.5, nyq * 0.96);
                double fHi = Clamp(f1 + 0.5 * bw, fLo + Math.Max(1.0, 0.002 * fs), nyq);
                double[] hp = FiltFiltButterworth4(x, fs, fLo, true);
                double[] bp = FiltFiltButterworth4(hp, fs, fHi, false);
                if (req.Mode == MsoPeelerMode.ZeroPhaseBandPass)
                {
                    y = bp;
                    label = "Zero-Phase 8th-Ord BPF [" + FormatHz(fLo) + " .. " + FormatHz(fHi) + "]";
                }
                else
                {
                    y = new double[n];
                    for (int i = 0; i < n; i++) y[i] = x[i] - bp[i];
                    label = "Zero-Phase 8th-Ord Notch [" + FormatHz(fLo) + " .. " + FormatHz(fHi) + "]";
                }
            }

            var removed = new double[n];
            for (int i = 0; i < n; i++) removed[i] = x[i] - y[i];
            return BuildPeelResult(req, y, removed, f1, 0.0, ComputeRmsAc(y), inRms, label);
        }

        // ---- 6. Baseband Signal Decoders (AM / FM / BPSK Costas / ASK) ----

        private static MsoPeelerResult RunDemodAm(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double tol = Clamp(req.SearchTolerancePct, 0.1, 40.0) * 0.01;
            double fApprox = Clamp(req.ApproxFreqHz, 1.0, nyq);
            double fLock = LockToneFrequencyHz(x, fs, Math.Max(0.5, fApprox * (1.0 - tol)), Math.Min(nyq, fApprox * (1.0 + tol)));
            double bwHz = Clamp(req.BandwidthOrModHz * 1.35, Math.Max(2.0, fs / n), Math.Min(0.42 * fs, 0.85 * fLock));

            double w = 2.0 * Math.PI * fLock / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iLp = FiltFiltButterworth4(iRaw, fs, bwHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, bwHz, false);

            var env = new double[n];
            double meanEnv = 0.0;
            for (int i = 0; i < n; i++)
            {
                env[i] = Math.Sqrt(iLp[i] * iLp[i] + qLp[i] * qLp[i]);
                meanEnv += env[i];
            }
            meanEnv /= n;
            for (int i = 0; i < n; i++) env[i] -= meanEnv;
            double outRms = ComputeRmsAc(env);
            return new MsoPeelerResult
            {
                OutputSamples = env,
                ExtractedComponent = env,
                LockedFrequencyHz = fLock,
                LockedAmplitudeVolts = meanEnv,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                DecodedBitsPreview = "",
                TelemetrySummary = "AM Envelope Demod · Fc=" + FormatHz(fLock)
                    + " · Carrier=" + meanEnv.ToString("0.000", CultureInfo.InvariantCulture)
                    + " V · Baseband Vrms=" + outRms.ToString("0.000", CultureInfo.InvariantCulture) + " V"
            };
        }

        private static MsoPeelerResult RunDemodFm(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fCenter = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double halfBw = Clamp(req.BandwidthOrModHz * 1.4, Math.Max(5.0, 2.0 * fs / n), Math.Min(0.42 * fs, 0.85 * fCenter));
            double w = 2.0 * Math.PI * fCenter / fs;

            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iBand = FiltFiltButterworth4(iRaw, fs, halfBw, false);
            double[] qBand = FiltFiltButterworth4(qRaw, fs, halfBw, false);

            var instHz = new double[n];
            double scaleHz = fs / (2.0 * Math.PI);
            for (int i = 1; i < n; i++)
            {
                // Conjugate product z[i] * conj(z[i-1]) avoids 2*pi phase unwrap glitches
                double re = iBand[i] * iBand[i - 1] + qBand[i] * qBand[i - 1];
                double im = qBand[i] * iBand[i - 1] - iBand[i] * qBand[i - 1];
                instHz[i] = Math.Atan2(im, re) * scaleHz;
            }
            if (n > 1) instHz[0] = instHz[1];

            double smoothCut = Clamp(0.45 * halfBw, Math.Max(2.0, fs / n), 0.42 * fs);
            double[] smoothHz = FiltFiltButterworth4(instHz, fs, smoothCut, false);
            double meanHz = ComputeMean(smoothHz);
            double normHz = Math.Max(1.0, req.BandwidthOrModHz);
            var outVolts = new double[n];
            for (int i = 0; i < n; i++)
            {
                outVolts[i] = (smoothHz[i] - meanHz) / normHz;
            }
            double outRms = ComputeRmsAc(outVolts);
            return new MsoPeelerResult
            {
                OutputSamples = outVolts,
                ExtractedComponent = outVolts,
                LockedFrequencyHz = fCenter + meanHz,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                DecodedBitsPreview = "",
                TelemetrySummary = "FM Discriminator · Fc=" + FormatHz(fCenter + meanHz)
                    + " · Scale 1V=" + FormatHz(normHz)
                    + " · Out Vrms=" + outRms.ToString("0.000", CultureInfo.InvariantCulture) + " V"
            };
        }

        private static MsoPeelerResult RunDemodBpsk(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double symRate = Clamp(req.BandwidthOrModHz, Math.Max(1.0, fs / n), 0.40 * fApprox);
            double lpfHz = Clamp(1.65 * symRate, Math.Max(2.0, fs / n), Math.Min(0.44 * fs, 0.85 * fApprox));

            // Mix down at fApprox and apply 8th-order zero-phase channel filter
            double w0 = 2.0 * Math.PI * fApprox / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iCh = FiltFiltButterworth4(iRaw, fs, lpfHz, false);
            double[] qCh = FiltFiltButterworth4(qRaw, fs, lpfHz, false);

            // Squaring-loop (Costas 2*theta): z^2[n] wipes +-1 BPSK modulation so 2*df and 2*phi0 stand as a pure complex tone!
            var sqRe = new double[n];
            var sqIm = new double[n];
            for (int i = 0; i < n; i++)
            {
                sqRe[i] = iCh[i] * iCh[i] - qCh[i] * qCh[i];
                sqIm[i] = 2.0 * iCh[i] * qCh[i];
            }
            double maxDf2 = 2.0 * fApprox * Clamp(req.SearchTolerancePct, 0.1, 25.0) * 0.01;
            double locked2DfHz, locked2PhiRad;
            LockComplexToneHz(sqRe, sqIm, fs, -maxDf2, +maxDf2, out locked2DfHz, out locked2PhiRad);

            double dfHz = 0.5 * locked2DfHz;
            double phi0 = 0.5 * locked2PhiRad;
            double dw = 2.0 * Math.PI * dfHz / fs;

            var baseband = new double[n];
            for (int i = 0; i < n; i++)
            {
                double rot = dw * i + phi0;
                double c = Math.Cos(rot);
                double s = Math.Sin(rot);
                baseband[i] = iCh[i] * c + qCh[i] * s;
            }
            double matchHz = Clamp(0.95 * symRate, Math.Max(2.0, fs / n), 0.42 * fs);
            double[] matched = FiltFiltButterworth4(baseband, fs, matchHz, false);
            string bits = SliceSymbolsToBits(matched, fs, symRate, 0.0);
            double outRms = ComputeRmsAc(matched);

            return new MsoPeelerResult
            {
                OutputSamples = matched,
                ExtractedComponent = matched,
                LockedFrequencyHz = fApprox + dfHz,
                LockedPhaseDeg = phi0 * (180.0 / Math.PI),
                LockedAmplitudeVolts = outRms,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                DecodedBitsPreview = bits,
                TelemetrySummary = "BPSK Costas Lock Fc=" + FormatHz(fApprox + dfHz)
                    + " (\u03c6=" + (phi0 * 180.0 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                    + "\u00b0) · Sym=" + FormatHz(symRate)
                    + (bits.Length > 0 ? (" · Bits: " + bits) : "")
            };
        }

        private static MsoPeelerResult RunDemodAsk(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double symRate = Clamp(req.BandwidthOrModHz, Math.Max(1.0, fs / n), 0.40 * fApprox);
            double lpfHz = Clamp(1.2 * symRate, Math.Max(2.0, fs / n), 0.42 * fs);
            double w = 2.0 * Math.PI * fApprox / fs;

            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iLp = FiltFiltButterworth4(iRaw, fs, lpfHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, lpfHz, false);

            var env = new double[n];
            double minE = double.PositiveInfinity, maxE = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double e = Math.Sqrt(iLp[i] * iLp[i] + qLp[i] * qLp[i]);
                env[i] = e;
                if (e < minE) minE = e;
                if (e > maxE) maxE = e;
            }
            double mid = 0.5 * (minE + maxE);
            string bits = SliceSymbolsToBits(env, fs, symRate, mid);
            return new MsoPeelerResult
            {
                OutputSamples = env,
                ExtractedComponent = env,
                LockedFrequencyHz = fApprox,
                LockedAmplitudeVolts = maxE - minE,
                InputRmsVolts = inRms,
                OutputRmsVolts = ComputeRmsAc(env),
                DecodedBitsPreview = bits,
                TelemetrySummary = "ASK/OOK Envelope · Fc=" + FormatHz(fApprox)
                    + " · Thr=" + mid.ToString("0.000", CultureInfo.InvariantCulture) + " V"
                    + (bits.Length > 0 ? (" · Bits: " + bits) : "")
            };
        }

        // ---- Showcase Composite Synthesizer (AM + FM + BPSK) --------------

        /// <summary>Synthesizes a realistic 3-layer composite waveform mixing an AM carrier
        /// (unknown phase +41 deg), an FM carrier (unknown phase -63 deg), and a BPSK data
        /// carrier (unknown phase +28 deg) so the operator can verify chained MSO peeling
        /// and Costas BPSK recovery in a single click.</summary>
        public static double[] SynthesizeCompositeAmFmBpsk(
            int sampleCount,
            double sampleRateHz,
            out int[] trueBpskBits,
            out double[] pureBpskLayer)
        {
            if (sampleCount < 64) sampleCount = 64;
            if (!(sampleRateHz > 1000.0)) sampleRateHz = 200000.0;
            trueBpskBits = new int[] { 1, 0, 1, 1, 0, 0, 1, 0, 1, 1, 1, 0, 0, 1, 0, 1 };
            var composite = new double[sampleCount];
            pureBpskLayer = new double[sampleCount];

            // Layer 1: AM @ Fc = 28,350 Hz (slightly off nominal 28 kHz!), Fm = 700 Hz, phi_c = +41 deg
            const double fcAm = 28350.0;
            const double fmAm = 700.0;
            double phiAm = 41.0 * Math.PI / 180.0;

            // Layer 2: FM @ Fc = 52,000 Hz, fm = 500 Hz, dev = 2,500 Hz, phi_fm = -63 deg
            const double fcFm = 52000.0;
            const double fmFm = 500.0;
            const double devFm = 2500.0;
            double phiFm0 = -63.0 * Math.PI / 180.0;

            // Layer 3: BPSK @ Fc = 12,120 Hz (slightly off nominal 12 kHz!), SymRate = 1,000 Bd, phi_bpsk = +28 deg
            const double fcBpsk = 12120.0;
            const double symBpsk = 1000.0;
            double phiBpsk = 28.0 * Math.PI / 180.0;

            // Smooth raised-cosine baseband pulse edges on BPSK
            var bBase = new double[sampleCount];
            double spb = sampleRateHz / symBpsk;
            for (int i = 0; i < sampleCount; i++)
            {
                int bitIdx = ((int)(i / spb)) % trueBpskBits.Length;
                bBase[i] = trueBpskBits[bitIdx] != 0 ? 0.55 : -0.55;
            }
            bBase = FiltFiltButterworth2(bBase, sampleRateHz, 1.8 * symBpsk, false);

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / sampleRateHz;
                double sAm = 0.75 * (1.0 + 0.60 * Math.Cos(2.0 * Math.PI * fmAm * t + 0.7))
                           * Math.Cos(2.0 * Math.PI * fcAm * t + phiAm);
                double sFm = 0.65 * Math.Cos(2.0 * Math.PI * fcFm * t
                           + (devFm / fmFm) * Math.Sin(2.0 * Math.PI * fmFm * t + 0.3) + phiFm0);
                double sBpsk = bBase[i] * Math.Cos(2.0 * Math.PI * fcBpsk * t + phiBpsk);
                pureBpskLayer[i] = sBpsk;
                composite[i] = sAm + sFm + sBpsk;
            }
            return composite;
        }

        // ---- Numerical Primitives -----------------------------------------

        private static MsoPeelerResult BuildPeelResult(
            MsoPeelerRequest req,
            double[] cleaned,
            double[] extracted,
            double lockedHz,
            double lockedPhaseDeg,
            double lockedAmpV,
            double inRms,
            string head)
        {
            double[] chosen = req.OutputExtractedLayer ? extracted : cleaned;
            double cleanRms = ComputeRmsAc(cleaned);
            double outRms = ComputeRmsAc(chosen);
            double suppDb = (inRms > 1e-12)
                ? (20.0 * Math.Log10(inRms / Math.Max(cleanRms, inRms * 1e-7)))
                : 0.0;
            return new MsoPeelerResult
            {
                OutputSamples = chosen,
                ExtractedComponent = extracted,
                LockedFrequencyHz = lockedHz,
                LockedPhaseDeg = lockedPhaseDeg,
                LockedAmplitudeVolts = lockedAmpV,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                SuppressionDb = suppDb,
                DecodedBitsPreview = "",
                TelemetrySummary = head
                    + (Math.Abs(lockedPhaseDeg) > 1e-6
                        ? (" · \u03c6=" + lockedPhaseDeg.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "\u00b0")
                        : "")
                    + " · Amp=" + lockedAmpV.ToString("0.000", CultureInfo.InvariantCulture) + " V"
                    + " · Supp=" + suppDb.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB"
                    + (req.OutputExtractedLayer ? " [Extracted Layer]" : " [Cleaned Residual]")
            };
        }

        private static double SampleCatmullRom(double[] y, double pos)
        {
            int n = y.Length;
            if (pos <= 0.0) return y[0];
            if (pos >= n - 1) return y[n - 1];
            int i1 = (int)Math.Floor(pos);
            double t = pos - i1;
            int i0 = i1 > 0 ? i1 - 1 : 0;
            int i2 = i1 + 1 < n ? i1 + 1 : n - 1;
            int i3 = i1 + 2 < n ? i1 + 2 : n - 1;
            double y0 = y[i0], y1 = y[i1], y2 = y[i2], y3 = y[i3];
            double t2 = t * t;
            double t3 = t2 * t;
            return 0.5 * ((2.0 * y1)
                + (-y0 + y2) * t
                + (2.0 * y0 - 5.0 * y1 + 4.0 * y2 - y3) * t2
                + (-y0 + 3.0 * y1 - 3.0 * y2 + y3) * t3);
        }

        private static string SliceSymbolsToBits(double[] wave, double fs, double symRate, double threshold)
        {
            if (wave == null || wave.Length < 8 || !(symRate > 0.0)) return "";
            double spb = fs / symRate;
            if (spb < 3.0) return "";

            // Fine 16-phase sub-sample Catmull-Rom eye-opening search + central 50%-eye integrate-and-dump
            const int phaseCandidates = 16;
            int bestSub = 0;
            double bestScore = -1.0;
            for (int p = 0; p < phaseCandidates; p++)
            {
                double offset = (p + 0.5) * spb / phaseCandidates;
                double score = 0.0;
                int cnt = 0;
                for (double pos = offset; pos < wave.Length - 1 && cnt < 64; pos += spb)
                {
                    double acc = 0.50 * (SampleCatmullRom(wave, pos) - threshold)
                               + 0.25 * (SampleCatmullRom(wave, pos - 0.18 * spb) - threshold)
                               + 0.25 * (SampleCatmullRom(wave, pos + 0.18 * spb) - threshold);
                    score += Math.Abs(acc);
                    cnt++;
                }
                if (cnt > 0 && (score / cnt) > bestScore)
                {
                    bestScore = score / cnt;
                    bestSub = p;
                }
            }

            double startPos = (bestSub + 0.5) * spb / phaseCandidates;
            var sb = new StringBuilder();
            const int maxBits = 24;
            for (double pos = startPos; pos < wave.Length - 1 && sb.Length < maxBits; pos += spb)
            {
                double acc = 0.50 * (SampleCatmullRom(wave, pos) - threshold)
                           + 0.25 * (SampleCatmullRom(wave, pos - 0.18 * spb) - threshold)
                           + 0.25 * (SampleCatmullRom(wave, pos + 0.18 * spb) - threshold);
                sb.Append(acc >= 0.0 ? '1' : '0');
            }
            return sb.ToString();
        }

        private static double LockToneFrequencyHz(double[] x, double fs, double fLo, double fHi)
        {
            int n = x.Length;
            if (fHi <= fLo || n < 8) return 0.5 * (fLo + fHi);
            double mean = ComputeMean(x);

            // Strided Hann-windowed spectral scan (fast O(N_sub * K) even for 65k samples)
            int stride = Math.Max(1, n / 4096);
            int m = (n + stride - 1) / stride;
            var xw = new double[m];
            for (int k = 0; k < m; k++)
            {
                int idx = k * stride;
                double hann = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * k / Math.Max(1, m - 1)));
                xw[k] = (x[idx] - mean) * hann;
            }
            double fsEff = fs / stride;
            double binHz = fsEff / Math.Max(16, m);
            double stepHz = Math.Max((fHi - fLo) / 160.0, 0.25 * binHz);
            int steps = (int)Math.Ceiling((fHi - fLo) / stepHz);
            if (steps < 8) steps = 8;
            if (steps > 320) steps = 320;

            double bestF = 0.5 * (fLo + fHi);
            double bestE = -1.0;
            for (int s = 0; s <= steps; s++)
            {
                double f = fLo + (fHi - fLo) * s / steps;
                double e = WindowedPowerAt(xw, fsEff, f);
                if (e > bestE)
                {
                    bestE = e;
                    bestF = f;
                }
            }

            // Golden-Section refinement on FULL resolution signal
            var xFullWin = new double[n];
            for (int i = 0; i < n; i++)
            {
                double hann = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / Math.Max(1, n - 1)));
                xFullWin[i] = (x[i] - mean) * hann;
            }
            double span = Math.Max(2.0 * (fHi - fLo) / steps, fs / n);
            double a = Math.Max(fLo, bestF - span);
            double b = Math.Min(fHi, bestF + span);
            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double ec = WindowedPowerAt(xFullWin, fs, cPt);
            double ed = WindowedPowerAt(xFullWin, fs, dPt);
            for (int it = 0; it < 28; it++)
            {
                if (ec >= ed)
                {
                    b = dPt;
                    dPt = cPt;
                    ed = ec;
                    cPt = b - invPhi * (b - a);
                    ec = WindowedPowerAt(xFullWin, fs, cPt);
                }
                else
                {
                    a = cPt;
                    cPt = dPt;
                    ec = ed;
                    dPt = a + invPhi * (b - a);
                    ed = WindowedPowerAt(xFullWin, fs, dPt);
                }
            }
            return 0.5 * (a + b);
        }

        private static double WindowedPowerAt(double[] xw, double fs, double freqHz)
        {
            int n = xw.Length;
            double w = 2.0 * Math.PI * freqHz / fs;
            double cosW = Math.Cos(w);
            double sinW = Math.Sin(w);
            double c = 1.0, s = 0.0;
            double re = 0.0, im = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = xw[i];
                re += v * c;
                im -= v * s;
                double nextC = c * cosW - s * sinW;
                s = s * cosW + c * sinW;
                c = nextC;
            }
            return re * re + im * im;
        }

        private static void LockComplexToneHz(
            double[] zRe,
            double[] zIm,
            double fs,
            double fLo,
            double fHi,
            out double lockedHz,
            out double lockedPhaseRad)
        {
            int n = zRe.Length;
            if (n < 4 || fHi <= fLo)
            {
                lockedHz = 0.0;
                lockedPhaseRad = 0.0;
                return;
            }
            int steps = 96;
            double bestF = 0.0;
            double bestMag = -1.0;
            for (int s = 0; s <= steps; s++)
            {
                double f = fLo + (fHi - fLo) * s / steps;
                double re, im;
                ComplexCorr(zRe, zIm, fs, f, out re, out im);
                double mag = re * re + im * im;
                if (mag > bestMag) { bestMag = mag; bestF = f; }
            }
            double span = Math.Max(2.0 * (fHi - fLo) / steps, fs / n);
            double a = Math.Max(fLo, bestF - span);
            double b = Math.Min(fHi, bestF + span);
            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double r1, i1, r2, i2;
            ComplexCorr(zRe, zIm, fs, cPt, out r1, out i1);
            ComplexCorr(zRe, zIm, fs, dPt, out r2, out i2);
            double ec = r1 * r1 + i1 * i1;
            double ed = r2 * r2 + i2 * i2;
            for (int it = 0; it < 24; it++)
            {
                if (ec >= ed)
                {
                    b = dPt; dPt = cPt; ed = ec;
                    cPt = b - invPhi * (b - a);
                    ComplexCorr(zRe, zIm, fs, cPt, out r1, out i1);
                    ec = r1 * r1 + i1 * i1;
                }
                else
                {
                    a = cPt; cPt = dPt; ec = ed;
                    dPt = a + invPhi * (b - a);
                    ComplexCorr(zRe, zIm, fs, dPt, out r2, out i2);
                    ed = r2 * r2 + i2 * i2;
                }
            }
            lockedHz = 0.5 * (a + b);
            double fRe, fIm;
            ComplexCorr(zRe, zIm, fs, lockedHz, out fRe, out fIm);
            lockedPhaseRad = Math.Atan2(fIm, fRe);
        }

        private static void ComplexCorr(double[] zRe, double[] zIm, double fs, double fHz, out double sumRe, out double sumIm)
        {
            int n = zRe.Length;
            double w = 2.0 * Math.PI * fHz / fs;
            double cosW = Math.Cos(w), sinW = Math.Sin(w);
            double c = 1.0, s = 0.0;
            sumRe = 0.0;
            sumIm = 0.0;
            for (int i = 0; i < n; i++)
            {
                // z[i] * exp(-j w i) = (zRe + j zIm)(c - j s)
                sumRe += zRe[i] * c + zIm[i] * s;
                sumIm += zIm[i] * c - zRe[i] * s;
                double nextC = c * cosW - s * sinW;
                s = s * cosW + c * sinW;
                c = nextC;
            }
        }

        private static void SolveTwoBasisLeastSquares(double[] x, double[] u, double[] v, out double alpha, out double beta)
        {
            int n = x.Length;
            double sUU = 0.0, sVV = 0.0, sUV = 0.0, sXU = 0.0, sXV = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ui = u[i];
                double vi = v[i];
                double xi = x[i];
                sUU += ui * ui;
                sVV += vi * vi;
                sUV += ui * vi;
                sXU += xi * ui;
                sXV += xi * vi;
            }
            double det = sUU * sVV - sUV * sUV;
            if (Math.Abs(det) < 1e-12)
            {
                alpha = 0.0;
                beta = 0.0;
                return;
            }
            alpha = (sVV * sXU - sUV * sXV) / det;
            beta = (sUU * sXV - sUV * sXU) / det;
        }

        private static double[] SolveHarmonicGramSystem(double[] x, double fs, double f0Hz, int harmonics)
        {
            int n = x.Length;
            int dim = 2 * harmonics + 1;
            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            double w0 = 2.0 * Math.PI * f0Hz / fs;
            double cosW0 = Math.Cos(w0);
            double sinW0 = Math.Sin(w0);
            double c1 = 1.0, s1 = 0.0;

            for (int i = 0; i < n; i++)
            {
                row[0] = 1.0;
                // Chebyshev recurrence across harmonics h = 1..harmonics
                double ch = c1, sh = s1;
                row[1] = ch;
                row[2] = sh;
                for (int h = 2; h <= harmonics; h++)
                {
                    double nextCh = ch * c1 - sh * s1;
                    sh = sh * c1 + ch * s1;
                    ch = nextCh;
                    row[2 * h - 1] = ch;
                    row[2 * h] = sh;
                }

                double xi = x[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++)
                    {
                        ata[r, c] += vr * row[c];
                    }
                }

                double nextC1 = c1 * cosW0 - s1 * sinW0;
                s1 = s1 * cosW0 + c1 * sinW0;
                c1 = nextC1;
                if ((i & 511) == 511)
                {
                    double ang = w0 * (i + 1);
                    c1 = Math.Cos(ang);
                    s1 = Math.Sin(ang);
                }
            }

            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            return SolveLinearSystem(ata, atx, dim);
        }

        private static double EvalVarproEnergy(double[] xAc, double fs, double f0Hz, int maxH, double nyq)
        {
            int activeH = 0;
            for (int h = 1; h <= maxH; h++)
            {
                if (h * f0Hz < nyq) activeH = h;
                else break;
            }
            if (activeH < 1) return 0.0;
            int n = xAc.Length;
            int dim = 2 * activeH;
            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            double w0 = 2.0 * Math.PI * f0Hz / fs;
            double cosW0 = Math.Cos(w0), sinW0 = Math.Sin(w0);
            double c1 = 1.0, s1 = 0.0;

            for (int i = 0; i < n; i++)
            {
                double ch = c1, sh = s1;
                row[0] = ch;
                row[1] = sh;
                for (int h = 2; h <= activeH; h++)
                {
                    double nextCh = ch * c1 - sh * s1;
                    sh = sh * c1 + ch * s1;
                    ch = nextCh;
                    row[2 * h - 2] = ch;
                    row[2 * h - 1] = sh;
                }
                double xi = xAc[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * row[c];
                }
                double nextC1 = c1 * cosW0 - s1 * sinW0;
                s1 = s1 * cosW0 + c1 * sinW0;
                c1 = nextC1;
                if ((i & 511) == 511)
                {
                    double ang = w0 * (i + 1);
                    c1 = Math.Cos(ang);
                    s1 = Math.Sin(ang);
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            double[] cVec = SolveLinearSystem(ata, atx, dim);
            double projEnergy = 0.0;
            for (int r = 0; r < dim; r++) projEnergy += cVec[r] * atx[r];
            return projEnergy;
        }

        private static double RefineVarproFundamentalHz(
            double[] x, double fs, double fInit, double fLo, double fHi, int maxH, double nyq)
        {
            int n = x.Length;
            if (n < 8) return fInit;
            double mean = ComputeMean(x);
            var xAc = new double[n];
            for (int i = 0; i < n; i++) xAc[i] = x[i] - mean;

            double halfSpan = Math.Max(1.5 * fs / n, 1e-4 * fInit);
            double a = Math.Max(fLo, fInit - halfSpan);
            double b = Math.Min(fHi, fInit + halfSpan);
            if (b <= a) return fInit;

            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double ec = EvalVarproEnergy(xAc, fs, cPt, maxH, nyq);
            double ed = EvalVarproEnergy(xAc, fs, dPt, maxH, nyq);
            for (int it = 0; it < 22; it++)
            {
                if (ec >= ed)
                {
                    b = dPt; dPt = cPt; ed = ec;
                    cPt = b - invPhi * (b - a);
                    ec = EvalVarproEnergy(xAc, fs, cPt, maxH, nyq);
                }
                else
                {
                    a = cPt; cPt = dPt; ec = ed;
                    dPt = a + invPhi * (b - a);
                    ed = EvalVarproEnergy(xAc, fs, dPt, maxH, nyq);
                }
            }
            return 0.5 * (a + b);
        }

        /// <summary>R186 Capture-Grade Zero-Phase 8th-Order Butterworth Filter:
        /// cascades two 2nd-order Butterworth sections (angles pi/8 and 3*pi/8) forward
        /// and backward (filtfilt) with pre-warped -3.0103 dB composite cutoff compensation
        /// and up to 4,096-sample odd-symmetric endpoint reflection (-48 dB/octave, 0.000 deg phase).</summary>
        public static double[] FiltFiltButterworth4(double[] x, double fs, double cutoffHz, bool highPass)
        {
            int n = x.Length;
            if (n < 4) return (double[])x.Clone();

            // Pre-scale prototype corner so |H_4(j*wc)|^2 = 1/sqrt(2) (-3.0103 dB after forward+backward!)
            const double filtfiltCornerScale = 1.1164830352627392; // (sqrt(2) - 1)^(-1/8)
            double fcReq = Clamp(cutoffHz, 0.0002 * fs, 0.485 * fs);
            double fcSec = !highPass
                ? Clamp(fcReq * filtfiltCornerScale, 0.0002 * fs, 0.488 * fs)
                : Clamp(fcReq / filtfiltCornerScale, 0.0002 * fs, 0.488 * fs);

            double ita = 1.0 / Math.Tan(Math.PI * fcSec / fs);
            const double d1 = 1.8477590650225735; // 2 * cos(pi / 8)
            const double d2 = 0.7653668647301795; // 2 * cos(3 * pi / 8)

            double b10, b11, b12, a11, a12;
            double b20, b21, b22, a21, a22;
            ComputeButterworthSection(ita, d1, highPass, out b10, out b11, out b12, out a11, out a12);
            ComputeButterworthSection(ita, d2, highPass, out b20, out b21, out b22, out a21, out a22);

            int pad = Math.Min(n - 1, Math.Max(24, (int)Math.Ceiling(4.0 * fs / fcReq)));
            if (pad > 4096) pad = Math.Min(n - 1, 4096);
            int total = n + 2 * pad;
            var work = new double[total];
            double left0 = x[0];
            double rightN = x[n - 1];
            for (int i = 0; i < pad; i++)
            {
                work[i] = 2.0 * left0 - x[pad - i];
            }
            Array.Copy(x, 0, work, pad, n);
            for (int i = 0; i < pad; i++)
            {
                work[pad + n + i] = 2.0 * rightN - x[n - 2 - i];
            }

            // Forward cascade (Section 1 -> Section 2), then Backward cascade (Section 2 -> Section 1)
            RunBiquadInPlace(work, b10, b11, b12, a11, a12, false);
            RunBiquadInPlace(work, b20, b21, b22, a21, a22, false);
            RunBiquadInPlace(work, b20, b21, b22, a21, a22, true);
            RunBiquadInPlace(work, b10, b11, b12, a11, a12, true);

            var res = new double[n];
            Array.Copy(work, pad, res, 0, n);
            return res;
        }

        private static void ComputeButterworthSection(
            double ita, double damp, bool highPass,
            out double b0, out double b1, out double b2, out double a1, out double a2)
        {
            double ita2 = ita * ita;
            double norm = 1.0 / (1.0 + damp * ita + ita2);
            if (!highPass)
            {
                b0 = norm;
                b1 = 2.0 * b0;
                b2 = b0;
            }
            else
            {
                b0 = ita2 * norm;
                b1 = -2.0 * b0;
                b2 = b0;
            }
            a1 = 2.0 * (1.0 - ita2) * norm;
            a2 = (1.0 - damp * ita + ita2) * norm;
        }

        /// <summary>Zero-phase forward-backward (filtfilt) 2nd-order Butterworth filter
        /// (effective 4th-order magnitude response, exact 0.0 deg phase shift) with
        /// odd-symmetric endpoint reflection to suppress edge transients.</summary>
        public static double[] FiltFiltButterworth2(double[] x, double fs, double cutoffHz, bool highPass)
        {
            int n = x.Length;
            if (n < 4) return (double[])x.Clone();
            double fc = Clamp(cutoffHz, 0.0002 * fs, 0.485 * fs);
            double ita = 1.0 / Math.Tan(Math.PI * fc / fs);
            const double sqrt2 = 1.4142135623730951;
            double b0, b1, b2, a1, a2;
            double norm = 1.0 / (1.0 + sqrt2 * ita + ita * ita);
            if (!highPass)
            {
                b0 = norm;
                b1 = 2.0 * b0;
                b2 = b0;
            }
            else
            {
                b0 = ita * ita * norm;
                b1 = -2.0 * b0;
                b2 = b0;
            }
            a1 = 2.0 * (1.0 - ita * ita) * norm;
            a2 = (1.0 - sqrt2 * ita + ita * ita) * norm;

            int pad = Math.Min(n - 1, Math.Max(12, (int)Math.Ceiling(2.5 * fs / fc)));
            if (pad > 1024) pad = Math.Min(n - 1, 1024);
            int total = n + 2 * pad;
            var work = new double[total];
            double left0 = x[0];
            double rightN = x[n - 1];
            for (int i = 0; i < pad; i++)
            {
                work[i] = 2.0 * left0 - x[pad - i];
            }
            Array.Copy(x, 0, work, pad, n);
            for (int i = 0; i < pad; i++)
            {
                work[pad + n + i] = 2.0 * rightN - x[n - 2 - i];
            }

            RunBiquadInPlace(work, b0, b1, b2, a1, a2, false);
            RunBiquadInPlace(work, b0, b1, b2, a1, a2, true);

            var res = new double[n];
            Array.Copy(work, pad, res, 0, n);
            return res;
        }

        private static void RunBiquadInPlace(double[] buf, double b0, double b1, double b2, double a1, double a2, bool reverse)
        {
            int n = buf.Length;
            double dcGain = (b0 + b1 + b2) / Math.Max(1e-12, 1.0 + a1 + a2);
            double x0 = reverse ? buf[n - 1] : buf[0];
            // Direct-Form II Transposed steady-state initialization
            double z1 = (b1 + b2 - (a1 + a2) * dcGain) * x0;
            double z2 = (b2 - a2 * dcGain) * x0;

            if (!reverse)
            {
                for (int i = 0; i < n; i++)
                {
                    double xi = buf[i];
                    double yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    buf[i] = yi;
                }
            }
            else
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    double xi = buf[i];
                    double yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    buf[i] = yi;
                }
            }
        }

        private static double[] SolveLinearSystem(double[,] a, double[] b, int dim)
        {
            var m = new double[dim, dim + 1];
            for (int r = 0; r < dim; r++)
            {
                for (int c = 0; c < dim; c++) m[r, c] = a[r, c];
                m[r, dim] = b[r];
            }
            for (int p = 0; p < dim; p++)
            {
                int maxRow = p;
                double maxVal = Math.Abs(m[p, p]);
                for (int r = p + 1; r < dim; r++)
                {
                    double v = Math.Abs(m[r, p]);
                    if (v > maxVal) { maxVal = v; maxRow = r; }
                }
                if (maxVal < 1e-18) continue;
                if (maxRow != p)
                {
                    for (int c = p; c <= dim; c++)
                    {
                        double tmp = m[p, c];
                        m[p, c] = m[maxRow, c];
                        m[maxRow, c] = tmp;
                    }
                }
                double piv = m[p, p];
                for (int c = p; c <= dim; c++) m[p, c] /= piv;
                for (int r = 0; r < dim; r++)
                {
                    if (r == p) continue;
                    double f = m[r, p];
                    if (Math.Abs(f) < 1e-18) continue;
                    for (int c = p; c <= dim; c++) m[r, c] -= f * m[p, c];
                }
            }
            var sol = new double[dim];
            for (int r = 0; r < dim; r++) sol[r] = m[r, dim];
            return sol;
        }

        private static double ComputeMean(double[] x)
        {
            if (x == null || x.Length == 0) return 0.0;
            double s = 0.0;
            for (int i = 0; i < x.Length; i++) s += x[i];
            return s / x.Length;
        }

        private static double ComputeRmsAc(double[] x)
        {
            if (x == null || x.Length == 0) return 0.0;
            double m = ComputeMean(x);
            double s = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double d = x[i] - m;
                s += d * d;
            }
            return Math.Sqrt(s / x.Length);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        private static string FormatHz(double hz)
        {
            double a = Math.Abs(hz);
            if (a >= 1e6) return (hz / 1e6).ToString("0.000", CultureInfo.InvariantCulture) + " MHz";
            if (a >= 1e3) return (hz / 1e3).ToString("0.000", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.00", CultureInfo.InvariantCulture) + " Hz";
        }
    }
}
