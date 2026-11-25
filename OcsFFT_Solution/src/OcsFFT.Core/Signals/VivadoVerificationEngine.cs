// =====================================================================
// ENF OcsFFT — Core / Signals / VivadoVerificationEngine.cs
// ---------------------------------------------------------------------
// DSP Lab Phase 2 & 3: Smart Vivado FPGA vs OcsFFT Golden Reference
// round-trip verification engine for BOTH:
//   1. FIR / IIR Digital Filters (latency auto-alignment, gain/scale
//      diagnostics, time-domain residual, spectrum comparison, cutoff
//      & stopband match, SQNR / ENOB / strengths & weaknesses)
//   2. FFT / IFFT IP Core (XFFT forward & inverse comparison, bit-
//      reversed natural-order unscrambling, 1/N scaling auto-detection,
//      Complex EVM %, Spectral SQNR, SFDR, Noise Floor, Peak Bin match)
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class VivadoFilterVerificationReport
    {
        public int AlignedLength;
        public int MeasuredLatencySamples;
        public double SnrDb;
        public double SqnrDb;
        public double EnobBits;
        public double Rmse;
        public double MaxAbsError;
        public double Correlation;
        public double GainScaleRatio;
        public double DcOffsetDelta;
        public double SpuriousPeakDbfs;
        public double SpuriousFreqHz;
        public double RefCutoff3DbHz = double.NaN;
        public double VivadoCutoff3DbHz = double.NaN;
        public double RefStopbandDb = double.NaN;
        public double VivadoStopbandDb = double.NaN;
        public VerdictStatus Verdict = VerdictStatus.Unknown;

        public double[] TimeSeconds = new double[0];
        public double[] AlignedInput = new double[0];
        public double[] AlignedRef = new double[0];
        public double[] AlignedQuantizedRef = new double[0];
        public double[] AlignedVivado = new double[0];
        public double[] ResidualError = new double[0];

        public double[] FreqHz = new double[0];
        public double[] InputSpectrumDb = new double[0];
        public double[] RefSpectrumDb = new double[0];
        public double[] VivadoSpectrumDb = new double[0];
        public double[] ErrorSpectrumDb = new double[0];
        public double[] RefTransferDb = new double[0];
        public double[] VivadoTransferDb = new double[0];

        public List<string> FaultTags = new List<string>();
        public List<string> Strengths = new List<string>();
        public List<string> Findings = new List<string>();
    }

    public sealed class VivadoFftVerificationReport
    {
        public bool IsInverse;
        public int Nfft;
        public double SampleRateHz;
        public double DetectedScaleFactor = 1.0;
        public bool UsedBitReverseUnscramble;
        public double SpectralSqnrDb;
        public double ComplexEvmPct;
        public double MagnitudeRmseDb;
        public double PhaseRmseDeg;
        public int RefPeakBin;
        public int VivadoPeakBin;
        public double RefPeakHz;
        public double VivadoPeakHz;
        public double RefSfdrDb;
        public double VivadoSfdrDb;
        public double RefNoiseFloorDb;
        public double VivadoNoiseFloorDb;
        public VerdictStatus Verdict = VerdictStatus.Unknown;

        public double[] FreqHz = new double[0];
        public double[] RefMagDb = new double[0];
        public double[] VivadoMagDb = new double[0];
        public double[] ErrorMagDb = new double[0];
        public double[] RefPhaseDeg = new double[0];
        public double[] VivadoPhaseDeg = new double[0];

        // Populated in Inverse IFFT mode (or time-domain display)
        public double[] TimeSeconds = new double[0];
        public double[] RefTimeRe = new double[0];
        public double[] VivadoTimeRe = new double[0];
        public double[] TimeError = new double[0];

        public List<string> Strengths = new List<string>();
        public List<string> Findings = new List<string>();
    }

    public static class VivadoVerificationEngine
    {
        public static VivadoFilterVerificationReport VerifyFilterWithVivado(
            double[] inputSignal,
            double[] referenceOutput,
            double[] vivadoOutput,
            double sampleRateHz,
            bool autoAlignLatency = true,
            double[] quantizedRefOutput = null,
            double expectedCutoffHz = 0.0,
            FilterPassType passType = FilterPassType.LowPass)
        {
            if (referenceOutput == null || referenceOutput.Length < 8)
                throw new ArgumentException("Reference output must have at least 8 samples.", "referenceOutput");
            if (vivadoOutput == null || vivadoOutput.Length < 8)
                throw new ArgumentException("Vivado output must have at least 8 samples.", "vivadoOutput");
            if (!(sampleRateHz > 0.0))
                throw new ArgumentOutOfRangeException("sampleRateHz");

            int nBase = Math.Min(referenceOutput.Length, vivadoOutput.Length);
            int lag = 0;
            if (autoAlignLatency)
            {
                int maxLag = Math.Min(512, Math.Max(16, nBase / 3));
                lag = FindBestCorrelationLag(referenceOutput, vivadoOutput, maxLag);
            }

            // If lag > 0, vivadoOutput[j + lag] aligns with referenceOutput[j] (Vivado is delayed by +lag samples).
            int startRef = lag < 0 ? -lag : 0;
            int startViv = lag > 0 ? lag : 0;
            int overlap = Math.Min(referenceOutput.Length - startRef, vivadoOutput.Length - startViv);
            if (overlap < 8)
            {
                lag = 0;
                startRef = 0;
                startViv = 0;
                overlap = nBase;
            }

            var alRef = new double[overlap];
            var alViv = new double[overlap];
            var alIn = new double[overlap];
            var alQ = quantizedRefOutput != null && quantizedRefOutput.Length >= startRef + overlap
                ? new double[overlap] : new double[0];
            var time = new double[overlap];
            var residual = new double[overlap];
            double dt = 1.0 / sampleRateHz;

            double sumR = 0.0, sumV = 0.0, sumR2 = 0.0, sumV2 = 0.0;
            for (int i = 0; i < overlap; i++)
            {
                double r = referenceOutput[startRef + i];
                double v = vivadoOutput[startViv + i];
                alRef[i] = r;
                alViv[i] = v;
                alIn[i] = (inputSignal != null && startRef + i < inputSignal.Length) ? inputSignal[startRef + i] : 0.0;
                if (alQ.Length == overlap) alQ[i] = quantizedRefOutput[startRef + i];
                time[i] = i * dt;
                residual[i] = v - r;
                sumR += r;
                sumV += v;
                sumR2 += r * r;
                sumV2 += v * v;
            }

            double rmsR = Math.Sqrt(sumR2 / overlap);
            double rmsV = Math.Sqrt(sumV2 / overlap);
            double gainRatio = rmsR > 1e-12 ? (rmsV / rmsR) : 1.0;
            double dcDelta = (sumV - sumR) / overlap;

            // Core comparison via FilterVerifier on the latency-aligned slice
            FilterVerificationResult coreCmp = FilterVerifier.Compare(alRef, alViv, sampleRateHz,
                new FilterVerificationOptions { MaxAcceptableDelayErrorSamples = autoAlignLatency ? overlap : 1 });

            double enob = !double.IsNaN(coreCmp.SqnrDb) && !double.IsInfinity(coreCmp.SqnrDb)
                ? Math.Max(0.0, (coreCmp.SqnrDb - 1.76) / 6.02)
                : (double.IsPositiveInfinity(coreCmp.SqnrDb) ? 24.0 : 0.0);

            // Compute comparable spectra (Input, Reference, Vivado, Error)
            int nFft = 1;
            while (nFft * 2 <= overlap && nFft < 8192) nFft <<= 1;
            if (nFft < 16) nFft = Math.Min(16, FftEngine.NextPowerOfTwo(overlap));
            int half = nFft / 2 + 1;
            var freqHz = new double[half];
            for (int k = 0; k < half; k++) freqHz[k] = k * sampleRateHz / nFft;

            double refScale = Math.Max(rmsR, 1e-12);
            double[] specIn = ComputeSpectrumDb(alIn, nFft, refScale);
            double[] specRef = ComputeSpectrumDb(alRef, nFft, refScale);
            double[] specViv = ComputeSpectrumDb(alViv, nFft, refScale);
            double[] specErr = ComputeSpectrumDb(residual, nFft, refScale);

            double[] refTfDb = ComputeTransferDbFromSpectra(specIn, specRef);
            double[] vivTfDb = ComputeTransferDbFromSpectra(specIn, specViv);

            double refFc = EstimateCutoffHz(freqHz, specRef, specIn, expectedCutoffHz, passType);
            double vivFc = EstimateCutoffHz(freqHz, specViv, specIn, expectedCutoffHz, passType);
            double refStop = EstimateStopbandFloorDb(freqHz, specRef, specIn, expectedCutoffHz, passType, sampleRateHz);
            double vivStop = EstimateStopbandFloorDb(freqHz, specViv, specIn, expectedCutoffHz, passType, sampleRateHz);

            var faultTags = new List<string>();
            var strengths = new List<string>();
            var findings = new List<string>(coreCmp.Findings);

            DetectVivadoFaults(alRef, alViv, gainRatio, dcDelta, rmsR, faultTags, findings);

            if (autoAlignLatency && lag != 0)
            {
                strengths.Add("Pipeline latency auto-aligned: " + lag.ToString(CultureInfo.InvariantCulture)
                    + " sample(s) (" + (lag * 1e6 / sampleRateHz).ToString("F2", CultureInfo.InvariantCulture) + " us).");
            }
            if (coreCmp.CorrelationCoeff >= 0.999)
                strengths.Add("Waveform correlation r = " + coreCmp.CorrelationCoeff.ToString("F6", CultureInfo.InvariantCulture) + " (excellent phase & shape agreement).");
            if (double.IsInfinity(coreCmp.SqnrDb) || coreCmp.SqnrDb >= 70.0)
                strengths.Add("High dynamic precision: SQNR = " + (double.IsInfinity(coreCmp.SqnrDb) ? ">140" : coreCmp.SqnrDb.ToString("F1", CultureInfo.InvariantCulture))
                    + " dB (ENOB ~ " + enob.ToString("F1", CultureInfo.InvariantCulture) + " bits).");
            if (!double.IsNaN(refFc) && !double.IsNaN(vivFc) && refFc > 0.0)
            {
                double fcDiffPct = Math.Abs(vivFc - refFc) / refFc * 100.0;
                if (fcDiffPct < 5.0)
                    strengths.Add("Measured cutoff matches reference within " + fcDiffPct.ToString("F1", CultureInfo.InvariantCulture) + "% (" + vivFc.ToString("F0", CultureInfo.InvariantCulture) + " Hz).");
                else
                    findings.Add("Cutoff frequency shifted: Ref ~ " + refFc.ToString("F0", CultureInfo.InvariantCulture) + " Hz vs Vivado ~ " + vivFc.ToString("F0", CultureInfo.InvariantCulture) + " Hz.");
            }
            if (Math.Abs(gainRatio - 1.0) > 0.05)
            {
                findings.Add("Amplitude scaling mismatch: Vivado RMS / Ref RMS = " + gainRatio.ToString("F4", CultureInfo.InvariantCulture)
                    + "x — check FPGA output bit-slice / Q-format fractional alignment.");
            }
            if (Math.Abs(dcDelta) > 0.01 * Math.Max(rmsR, 1e-6))
            {
                findings.Add("DC offset drift = " + dcDelta.ToString("G4", CultureInfo.InvariantCulture)
                    + " — check signed vs unsigned representation or truncation rounding bias.");
            }
            if (alQ.Length == overlap)
            {
                double qSumErr2 = 0.0;
                for (int i = 0; i < overlap; i++)
                {
                    double d = alViv[i] - alQ[i];
                    qSumErr2 += d * d;
                }
                double qRmse = Math.Sqrt(qSumErr2 / overlap);
                if (qRmse < coreCmp.Rmse * 0.5 + 1e-12)
                    strengths.Add("Vivado output matches the quantized fixed-point reference even closer (RMSE = " + qRmse.ToString("G4", CultureInfo.InvariantCulture) + "), confirming rounding/truncation behavior.");
            }

            VerdictStatus verdict = coreCmp.Verdict;
            if (autoAlignLatency && coreCmp.Findings.Count == 0)
            {
                if (!double.IsInfinity(coreCmp.SqnrDb) && coreCmp.SqnrDb < 45.0) verdict = VerdictStatus.Fail;
                else if (Math.Abs(gainRatio - 1.0) > 0.15) verdict = VerdictStatus.Fail;
            }

            return new VivadoFilterVerificationReport
            {
                AlignedLength = overlap,
                MeasuredLatencySamples = lag,
                SnrDb = coreCmp.SnrDb,
                SqnrDb = coreCmp.SqnrDb,
                EnobBits = enob,
                Rmse = coreCmp.Rmse,
                MaxAbsError = coreCmp.MaxAbsError,
                Correlation = coreCmp.CorrelationCoeff,
                GainScaleRatio = gainRatio,
                DcOffsetDelta = dcDelta,
                SpuriousPeakDbfs = coreCmp.SpuriousPeakDbfs,
                SpuriousFreqHz = coreCmp.SpuriousFreqHz,
                RefCutoff3DbHz = refFc,
                VivadoCutoff3DbHz = vivFc,
                RefStopbandDb = refStop,
                VivadoStopbandDb = vivStop,
                Verdict = verdict,
                TimeSeconds = time,
                AlignedInput = alIn,
                AlignedRef = alRef,
                AlignedQuantizedRef = alQ,
                AlignedVivado = alViv,
                ResidualError = residual,
                FreqHz = freqHz,
                InputSpectrumDb = specIn,
                RefSpectrumDb = specRef,
                VivadoSpectrumDb = specViv,
                ErrorSpectrumDb = specErr,
                RefTransferDb = refTfDb,
                VivadoTransferDb = vivTfDb,
                FaultTags = faultTags,
                Strengths = strengths,
                Findings = findings
            };
        }

        public static VivadoFftVerificationReport VerifyFftWithVivado(
            double[] inputRe,
            double[] inputIm,
            double[] vivadoOutRe,
            double[] vivadoOutIm,
            double sampleRateHz,
            bool isInverse = false,
            WindowKind window = WindowKind.Rect,
            bool unscrambleBitReversed = false,
            bool autoDetectScale = true)
        {
            if (inputRe == null || inputRe.Length < 4)
                throw new ArgumentException("Input must have at least 4 samples.", "inputRe");
            if (!(sampleRateHz > 0.0))
                throw new ArgumentOutOfRangeException("sampleRateHz");

            int n = FftEngine.IsPowerOfTwo(inputRe.Length) ? inputRe.Length : FftEngine.NextPowerOfTwo(inputRe.Length);
            if (vivadoOutRe == null || vivadoOutRe.Length != n)
                throw new ArgumentException("A measured DUT output with exactly N FFT samples is required; missing/short arrays cannot be verified.", "vivadoOutRe");
            if (inputIm != null && inputIm.Length != inputRe.Length)
                throw new ArgumentException("Imaginary input must match the real input length.", "inputIm");
            if (vivadoOutIm != null && vivadoOutIm.Length != n)
                throw new ArgumentException("Imaginary DUT output must contain exactly N samples (or be null for explicit magnitude-only mode).", "vivadoOutIm");
            bool lengthMismatch = false;
            bool hasNonFinite = false;
            for (int i = 0; i < inputRe.Length; i++)
                if (double.IsNaN(inputRe[i]) || double.IsInfinity(inputRe[i])) { hasNonFinite = true; break; }
            if (!hasNonFinite && inputIm != null)
                for (int i = 0; i < inputIm.Length; i++)
                    if (double.IsNaN(inputIm[i]) || double.IsInfinity(inputIm[i])) { hasNonFinite = true; break; }
            if (!hasNonFinite && vivadoOutRe != null)
                for (int i = 0; i < vivadoOutRe.Length; i++)
                    if (double.IsNaN(vivadoOutRe[i]) || double.IsInfinity(vivadoOutRe[i])) { hasNonFinite = true; break; }
            if (!hasNonFinite && vivadoOutIm != null)
                for (int i = 0; i < vivadoOutIm.Length; i++)
                    if (double.IsNaN(vivadoOutIm[i]) || double.IsInfinity(vivadoOutIm[i])) { hasNonFinite = true; break; }

            var refRe = new double[n];
            var refIm = new double[n];
            int copyIn = Math.Min(n, inputRe.Length);
            for (int i = 0; i < copyIn; i++)
            {
                double w = (!isInverse && window != WindowKind.Rect)
                    ? WindowFunctions.Value(window, i, n) : 1.0;
                refRe[i] = inputRe[i] * w;
                refIm[i] = (inputIm != null && i < inputIm.Length) ? (inputIm[i] * w) : 0.0;
            }

            if (isInverse) FftEngine.Inverse(refRe, refIm);
            else FftEngine.Forward(refRe, refIm);

            var vivRe = new double[n];
            var vivIm = new double[n];
            bool magOnly = vivadoOutIm == null || vivadoOutIm.Length == 0;
            if (vivadoOutRe != null)
            {
                int copyOut = Math.Min(n, vivadoOutRe.Length);
                for (int i = 0; i < copyOut; i++)
                {
                    int dst = unscrambleBitReversed ? BitReverse(i, n) : i;
                    vivRe[dst] = vivadoOutRe[i];
                    vivIm[dst] = (!magOnly && i < vivadoOutIm.Length) ? vivadoOutIm[i] : 0.0;
                }
            }

            // Detect common XFFT scaling (1, 1/N, N, 1/sqrt(N))
            double bestScale = 1.0;
            bool unsupportedGain = false;
            if (autoDetectScale && vivadoOutRe != null && vivadoOutRe.Length > 0)
            {
                double refNorm = 0.0, vivNorm = 0.0;
                for (int k = 0; k < n; k++)
                {
                    refNorm += refRe[k] * refRe[k] + refIm[k] * refIm[k];
                    vivNorm += vivRe[k] * vivRe[k] + vivIm[k] * vivIm[k];
                }
                if (vivNorm > 1e-24 && refNorm > 1e-24)
                {
                    double rawRatio = Math.Sqrt(refNorm / vivNorm);
                    double[] candidates = { 1.0, (double)n, 1.0 / n, Math.Sqrt(n), 1.0 / Math.Sqrt(n) };
                    double bestDist = double.PositiveInfinity;
                    for (int c = 0; c < candidates.Length; c++)
                    {
                        double d = Math.Abs(Math.Log(Math.Max(rawRatio, 1e-18) / candidates[c]));
                        if (d < bestDist) { bestDist = d; bestScale = candidates[c]; }
                    }
                    if (bestDist > 0.35) unsupportedGain = true;
                    for (int k = 0; k < n; k++) { vivRe[k] *= bestScale; vivIm[k] *= bestScale; }
                }
            }

            // Compute spectral and vector metrics
            double sumRefSq = 0.0, sumErrSq = 0.0;
            double maxMagRef = 0.0;
            int refPeakBin = 0, vivPeakBin = 0;
            double refPeakMag = -1.0, vivPeakMag = -1.0;
            int oneSided = isInverse ? n : (n / 2 + 1);

            for (int k = 0; k < n; k++)
            {
                double rm = Math.Sqrt(refRe[k] * refRe[k] + refIm[k] * refIm[k]);
                double vm = magOnly ? Math.Abs(vivRe[k]) : Math.Sqrt(vivRe[k] * vivRe[k] + vivIm[k] * vivIm[k]);
                if (rm > maxMagRef) maxMagRef = rm;
                if (k >= 0 && k < oneSided && rm > refPeakMag) { refPeakMag = rm; refPeakBin = k; }
                if (k >= 0 && k < oneSided && vm > vivPeakMag) { vivPeakMag = vm; vivPeakBin = k; }

                sumRefSq += rm * rm;
                if (magOnly)
                {
                    double dm = vm - rm;
                    sumErrSq += dm * dm;
                }
                else
                {
                    double er = vivRe[k] - refRe[k];
                    double ei = vivIm[k] - refIm[k];
                    sumErrSq += er * er + ei * ei;
                }
            }

            bool noReferenceEnergy = sumRefSq <= 1e-30;
            double sqnrDb = sumErrSq > 1e-30 ? 10.0 * Math.Log10(Math.Max(sumRefSq, 1e-30) / sumErrSq) : 160.0;
            double evmPct = noReferenceEnergy ? double.NaN : 100.0 * Math.Sqrt(sumErrSq / sumRefSq);

            var freqHz = new double[oneSided];
            var refMagDb = new double[oneSided];
            var vivMagDb = new double[oneSided];
            var errMagDb = new double[oneSided];
            var refPhaseDeg = new double[oneSided];
            var vivPhaseDeg = new double[oneSided];
            double normScale = Math.Max(maxMagRef, 1e-12);
            double sumMagDbErr2 = 0.0;
            double sumPhaseErr2 = 0.0;
            int phasePts = 0, magPts = 0;

            for (int k = 0; k < oneSided; k++)
            {
                freqHz[k] = isInverse ? (k / sampleRateHz) : (k * sampleRateHz / n);
                double rm = Math.Sqrt(refRe[k] * refRe[k] + refIm[k] * refIm[k]);
                double vm = magOnly ? Math.Abs(vivRe[k]) : Math.Sqrt(vivRe[k] * vivRe[k] + vivIm[k] * vivIm[k]);
                double rDb = rm > 1e-15 * normScale ? 20.0 * Math.Log10(rm / normScale) : -300.0;
                double vDb = vm > 1e-15 * normScale ? 20.0 * Math.Log10(vm / normScale) : -300.0;
                double diffMag = Math.Abs(vm - rm);
                double eDb = diffMag > 1e-15 * normScale ? 20.0 * Math.Log10(diffMag / normScale) : -300.0;

                refMagDb[k] = rDb;
                vivMagDb[k] = vDb;
                errMagDb[k] = eDb;

                if (rm > 1e-6 * normScale)
                {
                    double dd = vDb - rDb;
                    sumMagDbErr2 += dd * dd;
                    magPts++;
                }
                if (!magOnly && rm > 1e-3 * normScale)
                {
                    double rp = Math.Atan2(refIm[k], refRe[k]) * (180.0 / Math.PI);
                    double vp = Math.Atan2(vivIm[k], vivRe[k]) * (180.0 / Math.PI);
                    refPhaseDeg[k] = rp;
                    vivPhaseDeg[k] = vp;
                    double dp = vp - rp;
                    while (dp > 180.0) dp -= 360.0;
                    while (dp < -180.0) dp += 360.0;
                    sumPhaseErr2 += dp * dp;
                    phasePts++;
                }
            }

            double magRmseDb = magPts > 0 ? Math.Sqrt(sumMagDbErr2 / magPts) : double.NaN;
            double phaseRmseDeg = phasePts > 0 ? Math.Sqrt(sumPhaseErr2 / phasePts) : 0.0;
            double refSfdr = ComputeSfdrDb(refMagDb, refPeakBin);
            double vivSfdr = ComputeSfdrDb(vivMagDb, vivPeakBin);
            double refFloor = EstimateMedianDb(refMagDb);
            double vivFloor = EstimateMedianDb(vivMagDb);

            var timeSec = new double[n];
            var timeErr = new double[n];
            double dt = 1.0 / sampleRateHz;
            for (int i = 0; i < n; i++)
            {
                timeSec[i] = i * dt;
                timeErr[i] = vivRe[i] - refRe[i];
            }

            var strengths = new List<string>();
            var findings = new List<string>();
            VerdictStatus verdict = VerdictStatus.Pass;

            if (noReferenceEnergy)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Reference has no energy: relative EVM and spectral SQNR cannot verify a DUT (use an absolute noise-floor test instead).");
            }
            if (unsupportedGain)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("DUT gain does not match an allowed FFT scale (1, N, 1/N, sqrt(N), 1/sqrt(N)); arbitrary gain compensation is forbidden.");
            }
            if (hasNonFinite)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Non-finite sample (NaN or Infinity) detected in input or Vivado output.");
            }
            if (lengthMismatch)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Length mismatch: Reference N=" + n.ToString(CultureInfo.InvariantCulture)
                    + " vs Vivado output length=" + vivadoOutRe.Length.ToString(CultureInfo.InvariantCulture) + ".");
            }

            if (refPeakBin == vivPeakBin)
                strengths.Add("Peak bin exact match at bin " + refPeakBin.ToString(CultureInfo.InvariantCulture)
                    + " (" + (refPeakBin * sampleRateHz / n).ToString("F1", CultureInfo.InvariantCulture) + " Hz).");
            else
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Peak bin mismatch: Ref bin " + refPeakBin.ToString(CultureInfo.InvariantCulture)
                    + " vs Vivado bin " + vivPeakBin.ToString(CultureInfo.InvariantCulture) + " (check Bit-Reversed vs Natural Order!).");
            }
            if (sqnrDb >= 60.0)
                strengths.Add("High Spectral SQNR = " + sqnrDb.ToString("F1", CultureInfo.InvariantCulture)
                    + " dB (EVM = " + evmPct.ToString("F3", CultureInfo.InvariantCulture) + "%).");
            else if (sqnrDb >= 40.0)
            {
                if (verdict == VerdictStatus.Pass) verdict = VerdictStatus.Suspect;
                findings.Add("Moderate Spectral SQNR = " + sqnrDb.ToString("F1", CultureInfo.InvariantCulture)
                    + " dB — consider increasing XFFT twiddle/data width or switching to Scaled/Block-Floating-Point.");
            }
            else
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Low Spectral SQNR = " + sqnrDb.ToString("F1", CultureInfo.InvariantCulture)
                    + " dB (EVM = " + evmPct.ToString("F1", CultureInfo.InvariantCulture) + "%) — check Q-format, packing order {Im,Re}, or bit-reversal.");
            }
            if (Math.Abs(bestScale - 1.0) > 1e-6)
                findings.Add("Detected Vivado output scaling factor = " + bestScale.ToString("G5", CultureInfo.InvariantCulture) + "x relative to IEEE-754 reference.");
            if (vivFloor - refFloor > 12.0)
                findings.Add("Vivado noise floor is " + (vivFloor - refFloor).ToString("F1", CultureInfo.InvariantCulture)
                    + " dB higher than float64 reference (quantization/butterfly truncation noise).");

            return new VivadoFftVerificationReport
            {
                IsInverse = isInverse,
                Nfft = n,
                SampleRateHz = sampleRateHz,
                DetectedScaleFactor = bestScale,
                UsedBitReverseUnscramble = unscrambleBitReversed,
                SpectralSqnrDb = sqnrDb,
                ComplexEvmPct = evmPct,
                MagnitudeRmseDb = magRmseDb,
                PhaseRmseDeg = phaseRmseDeg,
                RefPeakBin = refPeakBin,
                VivadoPeakBin = vivPeakBin,
                RefPeakHz = isInverse ? 0.0 : (refPeakBin * sampleRateHz / n),
                VivadoPeakHz = isInverse ? 0.0 : (vivPeakBin * sampleRateHz / n),
                RefSfdrDb = refSfdr,
                VivadoSfdrDb = vivSfdr,
                RefNoiseFloorDb = refFloor,
                VivadoNoiseFloorDb = vivFloor,
                Verdict = verdict,
                FreqHz = freqHz,
                RefMagDb = refMagDb,
                VivadoMagDb = vivMagDb,
                ErrorMagDb = errMagDb,
                RefPhaseDeg = refPhaseDeg,
                VivadoPhaseDeg = vivPhaseDeg,
                TimeSeconds = timeSec,
                RefTimeRe = refRe,
                VivadoTimeRe = vivRe,
                TimeError = timeErr,
                Strengths = strengths,
                Findings = findings
            };
        }

        private static int FindBestCorrelationLag(double[] reference, double[] target, int maxLag)
        {
            int n = Math.Min(reference.Length, target.Length);
            double meanR = 0.0, meanT = 0.0;
            for (int i = 0; i < n; i++) { meanR += reference[i]; meanT += target[i]; }
            meanR /= n;
            meanT /= n;

            int bestLag = 0;
            double bestCorr = double.NegativeInfinity;
            for (int lag = -maxLag; lag <= maxLag; lag++)
            {
                double sum = 0.0, nr = 0.0, nt = 0.0;
                int count = 0;
                for (int i = 0; i < n; i++)
                {
                    int j = i + lag;
                    if (j >= 0 && j < target.Length)
                    {
                        double dr = reference[i] - meanR;
                        double dt = target[j] - meanT;
                        sum += dr * dt;
                        nr += dr * dr;
                        nt += dt * dt;
                        count++;
                    }
                }
                if (count < 8) continue;
                double c = (nr > 1e-24 && nt > 1e-24) ? (sum / Math.Sqrt(nr * nt)) : 0.0;
                if (c > bestCorr + 1e-12 || (Math.Abs(c - bestCorr) <= 1e-12 && Math.Abs(lag) < Math.Abs(bestLag)))
                {
                    bestCorr = c;
                    bestLag = lag;
                }
            }
            return bestLag;
        }

        private static double[] ComputeSpectrumDb(double[] samples, int nFft, double refScale)
        {
            int half = nFft / 2 + 1;
            var block = new double[nFft];
            Array.Copy(samples, 0, block, 0, Math.Min(samples.Length, nFft));
            double[] win = WindowFunctions.Apply(WindowKind.Hann, block);
            var re = new double[half];
            var im = new double[half];
            FftEngine.RealForward(win, re, im);
            double cg = WindowFunctions.CoherentGain(WindowKind.Hann);
            double scale = 1.0 / (nFft * cg);
            var db = new double[half];
            for (int k = 0; k < half; k++)
            {
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * scale * (k > 0 && k < nFft / 2 ? 2.0 : 1.0);
                db[k] = mag > 1e-15 * refScale ? 20.0 * Math.Log10(mag / refScale) : -240.0;
            }
            return db;
        }

        private static double EstimateCutoffHz(double[] freqs, double[] outDb, double[] inDb, double hintFc, FilterPassType passType)
        {
            if (freqs.Length < 4 || outDb.Length != freqs.Length) return double.NaN;
            // Compute empirical transfer magnitude where input has signal energy
            double peakIn = double.NegativeInfinity;
            for (int k = 0; k < inDb.Length; k++) if (inDb[k] > peakIn) peakIn = inDb[k];
            double minIn = peakIn - 50.0;

            var hDb = new double[freqs.Length];
            var valid = new bool[freqs.Length];
            double passPeak = double.NegativeInfinity;
            for (int k = 0; k < freqs.Length; k++)
            {
                if (inDb[k] > minIn)
                {
                    hDb[k] = outDb[k] - inDb[k];
                    valid[k] = true;
                    if (hDb[k] > passPeak) passPeak = hDb[k];
                }
            }
            if (double.IsNegativeInfinity(passPeak)) return double.NaN;
            double thresh = passPeak - 3.0103;

            if (passType == FilterPassType.LowPass)
            {
                for (int k = 1; k < freqs.Length; k++)
                    if (valid[k] && hDb[k] <= thresh) return freqs[k];
            }
            else if (passType == FilterPassType.HighPass)
            {
                for (int k = freqs.Length - 2; k >= 1; k--)
                    if (valid[k] && hDb[k] <= thresh) return freqs[k];
            }
            else if (hintFc > 0.0)
            {
                int bestIdx = -1;
                double bestDiff = double.PositiveInfinity;
                for (int k = 1; k < freqs.Length; k++)
                {
                    if (!valid[k]) continue;
                    if (Math.Abs(hDb[k] - thresh) < 2.0 && Math.Abs(freqs[k] - hintFc) < bestDiff)
                    {
                        bestDiff = Math.Abs(freqs[k] - hintFc);
                        bestIdx = k;
                    }
                }
                if (bestIdx >= 0) return freqs[bestIdx];
            }
            return double.NaN;
        }

        private static double EstimateStopbandFloorDb(double[] freqs, double[] outDb, double[] inDb, double hintFc, FilterPassType passType, double fs)
        {
            if (hintFc <= 0.0 || freqs.Length < 8) return double.NaN;
            double sum = 0.0;
            int cnt = 0;
            for (int k = 1; k < freqs.Length; k++)
            {
                bool inStop = (passType == FilterPassType.LowPass && freqs[k] > Math.Min(fs * 0.45, hintFc * 1.6))
                           || (passType == FilterPassType.HighPass && freqs[k] < hintFc * 0.6);
                if (inStop && inDb[k] > -120.0)
                {
                    sum += (outDb[k] - inDb[k]);
                    cnt++;
                }
            }
            return cnt > 0 ? (sum / cnt) : double.NaN;
        }

        private static int BitReverse(int x, int n)
        {
            int bits = 0;
            int m = n;
            while (m > 1) { bits++; m >>= 1; }
            int rev = 0;
            for (int i = 0; i < bits; i++)
            {
                rev = (rev << 1) | (x & 1);
                x >>= 1;
            }
            return rev;
        }

        private static double ComputeSfdrDb(double[] magDb, int peakBin)
        {
            if (magDb.Length < 4 || peakBin < 0 || peakBin >= magDb.Length) return 0.0;
            double peak = magDb[peakBin];
            double second = double.NegativeInfinity;
            for (int k = 1; k < magDb.Length; k++)
            {
                if (Math.Abs(k - peakBin) <= 2) continue;
                if (magDb[k] > second) second = magDb[k];
            }
            return double.IsNegativeInfinity(second) ? 160.0 : (peak - second);
        }

        private static double EstimateMedianDb(double[] magDb)
        {
            if (magDb.Length == 0) return -300.0;
            var sorted = (double[])magDb.Clone();
            Array.Sort(sorted);
            return sorted[sorted.Length / 2];
        }

        private static double[] ComputeTransferDbFromSpectra(double[] specInDb, double[] specOutDb)
        {
            int n = specInDb.Length;
            var tf = new double[n];
            double inPeak = double.NegativeInfinity;
            for (int i = 0; i < n; i++) if (specInDb[i] > inPeak) inPeak = specInDb[i];
            double thresh = inPeak - 45.0;

            var validIdx = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (specInDb[i] >= thresh)
                {
                    tf[i] = Math.Max(-100.0, Math.Min(30.0, specOutDb[i] - specInDb[i]));
                    validIdx.Add(i);
                }
            }
            if (validIdx.Count == 0) return tf;
            for (int i = 0; i < validIdx[0]; i++) tf[i] = tf[validIdx[0]];
            for (int v = 0; v + 1 < validIdx.Count; v++)
            {
                int a = validIdx[v], b = validIdx[v + 1];
                for (int i = a + 1; i < b; i++)
                {
                    double alpha = (double)(i - a) / (b - a);
                    tf[i] = tf[a] + alpha * (tf[b] - tf[a]);
                }
            }
            int last = validIdx[validIdx.Count - 1];
            for (int i = last + 1; i < n; i++) tf[i] = tf[last];
            return tf;
        }

        private static void DetectVivadoFaults(
            double[] alRef,
            double[] alViv,
            double gainRatio,
            double dcDelta,
            double rmsRef,
            List<string> faultTags,
            List<string> findings)
        {
            int n = Math.Min(alRef.Length, alViv.Length);
            if (n < 16) return;

            double rMin = double.PositiveInfinity, rMax = double.NegativeInfinity;
            double vMin = double.PositiveInfinity, vMax = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (alRef[i] < rMin) rMin = alRef[i];
                if (alRef[i] > rMax) rMax = alRef[i];
                if (alViv[i] < vMin) vMin = alViv[i];
                if (alViv[i] > vMax) vMax = alViv[i];
            }
            double rSpan = Math.Max(rMax - rMin, 1e-9);
            double vSpan = Math.Max(vMax - vMin, 1e-9);

            // 1. Saturation / Clipping check
            int clippedHigh = 0, clippedLow = 0;
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(alViv[i] - vMax) < 1e-6 * vSpan) clippedHigh++;
                if (Math.Abs(alViv[i] - vMin) < 1e-6 * vSpan) clippedLow++;
            }
            if ((clippedHigh > Math.Max(4, n / 25) && rMax > vMax * 1.02)
                || (clippedLow > Math.Max(4, n / 25) && rMin < vMin * 1.02))
            {
                faultTags.Add("SATURATION / CLIPPING");
                findings.Add("FPGA Saturation/Clipping detected: Vivado output hits a hard ceiling/floor ("
                    + clippedHigh + " high, " + clippedLow + " low samples) while reference exceeds it.");
            }

            // 2. Overflow wrap-around check (two's complement wrap jumps)
            int wrapJumps = 0;
            for (int i = 1; i < n; i++)
            {
                double dv = Math.Abs(alViv[i] - alViv[i - 1]);
                double dr = Math.Abs(alRef[i] - alRef[i - 1]);
                if (dv > 1.25 * rSpan && dr < 0.35 * rSpan) wrapJumps++;
            }
            if (wrapJumps >= 2)
            {
                faultTags.Add("OVERFLOW WRAP-AROUND");
                findings.Add("Two's-complement Overflow Wrap-Around suspected: " + wrapJumps
                    + " full-scale step jumps in Vivado output where reference waveform is smooth.");
            }

            // 3. Signed vs Unsigned representation check
            if (rMin < -0.05 * rSpan && vMin >= -1e-6)
            {
                double half = 0.5 * (vMax > 1.5
                    ? Math.Pow(2.0, Math.Ceiling(Math.Log(Math.Max(vMax, 1.0), 2.0)))
                    : 2.0);
                double full = 2.0 * half;
                double sumR = 0.0, sumU = 0.0, num = 0.0, denR = 0.0, denU = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double u = alViv[i] >= half ? (alViv[i] - full) : alViv[i];
                    sumR += alRef[i];
                    sumU += u;
                }
                double mR = sumR / n, mU = sumU / n;
                for (int i = 0; i < n; i++)
                {
                    double u = alViv[i] >= half ? (alViv[i] - full) : alViv[i];
                    double a = alRef[i] - mR, b = u - mU;
                    num += a * b; denR += a * a; denU += b * b;
                }
                double corrUnwrap = (denR > 1e-24 && denU > 1e-24) ? (num / Math.Sqrt(denR * denU)) : 0.0;
                if (corrUnwrap > 0.90)
                {
                    faultTags.Add("SIGNED/UNSIGNED MISMATCH");
                    findings.Add("Signed vs Unsigned format mismatch detected: unwrapping values >= "
                        + half.ToString("G4", CultureInfo.InvariantCulture) + " restores correlation to r = "
                        + corrUnwrap.ToString("F4", CultureInfo.InvariantCulture) + ".");
                }
            }

            if (Math.Abs(gainRatio - 1.0) > 0.05) faultTags.Add("SCALE MISMATCH");
            if (Math.Abs(dcDelta) > 0.02 * Math.Max(rmsRef, 1e-6)) faultTags.Add("DC BIAS");
        }
    }
}
