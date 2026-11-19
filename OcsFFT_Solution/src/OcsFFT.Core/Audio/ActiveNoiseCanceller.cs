// =====================================================================
// ENF OcsFFT — Core / Audio / ActiveNoiseCanceller.cs
// ---------------------------------------------------------------------
// Comprehensive IEEE-Standard Active Noise Cancellation (ANC) &
// Audio Filter Chain Engine:
//   1. Widrow-Hoff LMS
//   2. Normalized LMS (NLMS)
//   3. Filtered-x LMS (FxLMS) with Secondary Acoustic Path S(z)
//   4. Leaky Filtered-x LMS (Leaky FxLMS)
//   5. Recursive Least Squares (RLS, O(L^2) Sherman-Morrison)
//   6. Affine Projection Algorithm (APA, P=4)
//   7. Kalman State-Space Adaptive Filter ANC
//   8. IEEE Spectral Subtraction / Ephraim-Malah Wiener Filter (Single-Mic)
// Plus seamless post-filtering using Tab 4 Designed Filters (FIR/SOS/Custom)
// or IEEE Audio Filter Presets (Bandpass, 50/60Hz Comb Notch, Subsonic HPF).
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Audio
{
    public enum AncAlgorithmKind
    {
        Lms = 0,
        Nlms = 1,
        FxLms = 2,
        LeakyFxLms = 3,
        Rls = 4,
        Apa = 5,
        KalmanAnc = 6,
        SpectralWiener = 7
    }

    public enum AncNoiseScenario
    {
        AddPowerHum50Hz = 0,
        AddBroadbandFanNoise = 1,
        AddSweptEngineChirp = 2,
        UseStereoRightAsReference = 3,
        SingleMicSelfDenoise = 4
    }

    public enum AncPostFilterKind
    {
        None = 0,
        DesignedFilterTab4 = 1,
        IeeeSpeechBandpass = 2,
        IeeeHumNotch50Hz = 3,
        IeeeSubsonicHpf80Hz = 4,
        IeeeVoiceLpf4kHz = 5
    }

    public sealed class AncProcessConfig
    {
        public AncAlgorithmKind Algorithm = AncAlgorithmKind.Nlms;
        public AncNoiseScenario Scenario = AncNoiseScenario.AddPowerHum50Hz;
        public AncPostFilterKind PostFilter = AncPostFilterKind.None;
        public int FilterOrder = 32;
        public double StepSizeMu = 0.08;
        public double ForgettingFactorLambda = 0.995;
        public double LeakageGamma = 0.002;
        public double NoiseSnrDb = 3.0;
        public double SampleRateHz = 48000.0;
        public int Seed = 2026;
    }

    public sealed class AncProcessResult
    {
        public double SampleRateHz;
        public double[] TimeSeconds = new double[0];
        public double[] CleanReference = new double[0];
        public double[] PrimaryNoisy = new double[0];
        public double[] ReferenceNoise = new double[0];
        public double[] NoiseEstimate = new double[0];
        public double[] CleanedOutput = new double[0];
        public double[] LearningCurveDb = new double[0];
        public double[] FreqHz = new double[0];
        public double[] PreSpecDb = new double[0];
        public double[] PostSpecDb = new double[0];
        public double[] FinalWeights = new double[0];
        public double PreSnrDb;
        public double PostSnrDb;
        public double NoiseReductionDb;
        public double ErleDb;
        public double SteadyStateMseDb;
        public string FilterAppliedDesc = "None";
        public string Summary = "";
    }

    public static class ActiveNoiseCanceller
    {
        // Realistic secondary acoustic path S(z) (speaker -> error mic)
        private static readonly double[] DefaultSecondaryPath = { 0.85, 0.32, -0.16, 0.07 };

        public static AncProcessResult Process(
            double[] audioLeft,
            double[] audioRight,
            AncProcessConfig cfg,
            double[] designedFirTaps,
            SosFilter designedSos,
            double[] designedCustomB,
            double[] designedCustomA)
        {
            if (cfg == null) cfg = new AncProcessConfig();
            double fs = cfg.SampleRateHz > 100.0 ? cfg.SampleRateHz : 48000.0;
            int n = (audioLeft != null && audioLeft.Length >= 64) ? audioLeft.Length : 4096;

            // 1. Prepare clean / primary / reference signals
            var sClean = new double[n];
            if (audioLeft != null && audioLeft.Length >= 64)
            {
                Array.Copy(audioLeft, sClean, n);
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    sClean[i] = 0.42 * Math.Sin(2.0 * Math.PI * 440.0 * t)
                              + 0.25 * Math.Sin(2.0 * Math.PI * 880.0 * t) * Math.Exp(-2.0 * ((t * 3.0) % 1.0));
                }
            }

            var primary = new double[n];
            var refMic = new double[n];
            var rng = new Random(cfg.Seed);

            double sigRms = ComputeRms(sClean);
            if (sigRms < 1e-6) sigRms = 0.25;
            double targetNoiseRms = sigRms / Math.Pow(10.0, cfg.NoiseSnrDb / 20.0);

            if (cfg.Scenario == AncNoiseScenario.UseStereoRightAsReference && audioRight != null && audioRight.Length == n)
            {
                Array.Copy(sClean, primary, n);
                Array.Copy(audioRight, refMic, n);
            }
            else if (cfg.Scenario == AncNoiseScenario.SingleMicSelfDenoise)
            {
                Array.Copy(sClean, primary, n);
                // Delayed correlated prediction reference for line enhancement / self-denoise
                for (int i = 0; i < n; i++) refMic[i] = i >= 1 ? primary[i - 1] : 0.0;
            }
            else
            {
                // Generate reference noise source x[n]
                var rawNoise = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    if (cfg.Scenario == AncNoiseScenario.AddPowerHum50Hz)
                    {
                        rawNoise[i] = 0.70 * Math.Sin(2.0 * Math.PI * 50.0 * t)
                                    + 0.45 * Math.Sin(2.0 * Math.PI * 150.0 * t + 0.4)
                                    + 0.25 * Math.Sin(2.0 * Math.PI * 250.0 * t + 1.1)
                                    + 0.08 * NextGaussian(rng);
                    }
                    else if (cfg.Scenario == AncNoiseScenario.AddBroadbandFanNoise)
                    {
                        double w = NextGaussian(rng);
                        double prev = i > 0 ? rawNoise[i - 1] : 0.0;
                        rawNoise[i] = 0.78 * prev + 0.38 * w; // colored pink-like fan noise
                    }
                    else // AddSweptEngineChirp
                    {
                        double fInst = 90.0 + 380.0 * (i / (double)n);
                        rawNoise[i] = 0.75 * Math.Sin(2.0 * Math.PI * fInst * t * 0.5)
                                    + 0.30 * Math.Sin(4.0 * Math.PI * fInst * t * 0.5)
                                    + 0.10 * NextGaussian(rng);
                    }
                }

                // Primary path P(z) transforms reference noise into correlated acoustic leakage d_noise[n]
                var primaryLeak = new double[n];
                double p0 = 0.90, p1 = -0.35, p2 = 0.18, p3 = -0.06;
                for (int i = 0; i < n; i++)
                {
                    double x0 = rawNoise[i];
                    double x1 = i >= 1 ? rawNoise[i - 1] : 0.0;
                    double x2 = i >= 2 ? rawNoise[i - 2] : 0.0;
                    double x3 = i >= 3 ? rawNoise[i - 3] : 0.0;
                    primaryLeak[i] = p0 * x0 + p1 * x1 + p2 * x2 + p3 * x3;
                }
                double nRms = Math.Max(1e-9, ComputeRms(primaryLeak));
                double scale = targetNoiseRms / nRms;
                for (int i = 0; i < n; i++)
                {
                    refMic[i] = rawNoise[i] * scale;
                    primary[i] = sClean[i] + primaryLeak[i] * scale;
                }
            }

            // 2. Execute selected IEEE ANC algorithm
            int order = Math.Max(4, Math.Min(128, cfg.FilterOrder));
            double mu = Math.Max(1e-5, Math.Min(1.5, cfg.StepSizeMu));
            double lambda = Math.Max(0.90, Math.Min(0.9999, cfg.ForgettingFactorLambda));
            double gamma = Math.Max(0.0, Math.Min(0.05, cfg.LeakageGamma));

            var yEst = new double[n];
            var eOut = new double[n];
            var mseDb = new double[n];
            var weights = new double[order];

            if (cfg.Algorithm == AncAlgorithmKind.SpectralWiener)
            {
                RunSpectralWiener(primary, yEst, eOut, fs);
                ComputeMseCurve(eOut, sClean, mseDb);
            }
            else if (cfg.Algorithm == AncAlgorithmKind.Rls)
            {
                int rlsOrder = Math.Min(48, order); // keep O(L^2) interactive even on huge WAVs
                weights = new double[rlsOrder];
                RunRls(primary, refMic, yEst, eOut, weights, rlsOrder, lambda);
                ComputeMseCurve(eOut, sClean, mseDb);
            }
            else if (cfg.Algorithm == AncAlgorithmKind.Apa)
            {
                RunApa(primary, refMic, yEst, eOut, weights, order, mu, 4);
                ComputeMseCurve(eOut, sClean, mseDb);
            }
            else if (cfg.Algorithm == AncAlgorithmKind.KalmanAnc)
            {
                RunKalmanAnc(primary, refMic, yEst, eOut, weights, order);
                ComputeMseCurve(eOut, sClean, mseDb);
            }
            else if (cfg.Algorithm == AncAlgorithmKind.FxLms || cfg.Algorithm == AncAlgorithmKind.LeakyFxLms)
            {
                double leak = cfg.Algorithm == AncAlgorithmKind.LeakyFxLms ? gamma : 0.0;
                RunFxLms(primary, refMic, yEst, eOut, weights, order, mu, leak);
                ComputeMseCurve(eOut, sClean, mseDb);
            }
            else if (cfg.Algorithm == AncAlgorithmKind.Lms)
            {
                RunLmsOrNlms(primary, refMic, yEst, eOut, weights, order, mu, false);
                ComputeMseCurve(eOut, sClean, mseDb);
            }
            else // Nlms
            {
                RunLmsOrNlms(primary, refMic, yEst, eOut, weights, order, mu, true);
                ComputeMseCurve(eOut, sClean, mseDb);
            }

            // 3. Apply Post-Filter (Tab 4 Designed Filter or IEEE Preset Bank)
            string filterDesc = "None";
            double[] finalOut = ApplySelectedPostFilter(
                eOut, fs, cfg.PostFilter,
                designedFirTaps, designedSos, designedCustomB, designedCustomA,
                out filterDesc);

            // Prevent explosive clipping if user sets unstable mu
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(finalOut[i]) || double.IsInfinity(finalOut[i])) finalOut[i] = 0.0;
                else if (finalOut[i] > 1.5) finalOut[i] = 1.5;
                else if (finalOut[i] < -1.5) finalOut[i] = -1.5;
            }

            // 4. Metrics & Pre/Post Welch/FFT Spectrum
            double preErrRms = ComputeRmsDiff(primary, sClean);
            double postErrRms = ComputeRmsDiff(finalOut, sClean);
            double preSnr = preErrRms > 1e-12 ? 20.0 * Math.Log10(Math.Max(1e-12, sigRms) / preErrRms) : 60.0;
            double postSnr = postErrRms > 1e-12 ? 20.0 * Math.Log10(Math.Max(1e-12, sigRms) / postErrRms) : 60.0;

            double prePwr = ComputeMeanSquare(primary);
            double postPwr = ComputeMeanSquare(finalOut);
            double nrDb = (cfg.Scenario == AncNoiseScenario.UseStereoRightAsReference || cfg.Scenario == AncNoiseScenario.SingleMicSelfDenoise)
                ? 10.0 * Math.Log10(Math.Max(1e-15, prePwr) / Math.Max(1e-15, postPwr))
                : (postSnr - preSnr);
            double erleDb = 10.0 * Math.Log10(Math.Max(1e-15, prePwr) / Math.Max(1e-15, postPwr));

            int tailStart = (int)(n * 0.75);
            double tailMse = 0.0;
            for (int i = tailStart; i < n; i++) tailMse += mseDb[i];
            double steadyMseDb = tailMse / Math.Max(1, n - tailStart);

            double[] specFreq, preSpec, postSpec;
            ComputeMagnitudeSpectrumDb(primary, finalOut, fs, out specFreq, out preSpec, out postSpec);

            var timeS = new double[n];
            for (int i = 0; i < n; i++) timeS[i] = i / fs;

            string summary = string.Format(CultureInfo.InvariantCulture,
                "Algorithm  : {0} (Order L={1}, fs={2:F0} Hz)\r\n" +
                "Scenario   : {1} | Post-Filter: {3}\r\n" +
                "Noise Red. : {4:+0.00;-0.00;0.00} dB | ERLE: {5:F2} dB\r\n" +
                "Pre SNR    : {6:F2} dB -> Post SNR: {7:F2} dB\r\n" +
                "Steady MSE : {8:F2} dB (Last 25% of buffer)",
                cfg.Algorithm, weights.Length, fs, filterDesc,
                nrDb, erleDb, preSnr, postSnr, steadyMseDb);

            return new AncProcessResult
            {
                SampleRateHz = fs,
                TimeSeconds = timeS,
                CleanReference = sClean,
                PrimaryNoisy = primary,
                ReferenceNoise = refMic,
                NoiseEstimate = yEst,
                CleanedOutput = finalOut,
                LearningCurveDb = mseDb,
                FreqHz = specFreq,
                PreSpecDb = preSpec,
                PostSpecDb = postSpec,
                FinalWeights = weights,
                PreSnrDb = preSnr,
                PostSnrDb = postSnr,
                NoiseReductionDb = nrDb,
                ErleDb = erleDb,
                SteadyStateMseDb = steadyMseDb,
                FilterAppliedDesc = filterDesc,
                Summary = summary
            };
        }

        private static void RunLmsOrNlms(double[] d, double[] x, double[] yEst, double[] eOut, double[] w, int order, double mu, bool normalize)
        {
            int n = d.Length;
            var xBuf = new double[order];
            double meanRefPwr = Math.Max(1e-3, ComputeMeanSquare(x));
            double safeLmsStep = Math.Min(mu * 0.5, 0.25 / Math.Max(1.0, order * meanRefPwr));
            for (int i = 0; i < n; i++)
            {
                for (int k = order - 1; k > 0; k--) xBuf[k] = xBuf[k - 1];
                xBuf[0] = x[i];

                double y = 0.0, normPwr = 1e-6;
                for (int k = 0; k < order; k++)
                {
                    y += w[k] * xBuf[k];
                    normPwr += xBuf[k] * xBuf[k];
                }
                double e = d[i] - y;
                double step = normalize ? (mu / normPwr) : safeLmsStep;
                for (int k = 0; k < order; k++) w[k] += step * e * xBuf[k];

                yEst[i] = y;
                eOut[i] = e;
            }
        }

        private static void RunFxLms(double[] d, double[] x, double[] yEst, double[] eOut, double[] w, int order, double mu, double leakGamma)
        {
            int n = d.Length;
            int sLen = DefaultSecondaryPath.Length;
            var xBuf = new double[order];
            var xfBuf = new double[order];
            var xRawHist = new double[sLen];
            var yHist = new double[sLen];

            for (int i = 0; i < n; i++)
            {
                for (int k = order - 1; k > 0; k--) xBuf[k] = xBuf[k - 1];
                xBuf[0] = x[i];

                for (int k = sLen - 1; k > 0; k--) xRawHist[k] = xRawHist[k - 1];
                xRawHist[0] = x[i];

                double xf = 0.0;
                for (int j = 0; j < sLen; j++) xf += DefaultSecondaryPath[j] * xRawHist[j];
                for (int k = order - 1; k > 0; k--) xfBuf[k] = xfBuf[k - 1];
                xfBuf[0] = xf;

                double yCtrl = 0.0;
                for (int k = 0; k < order; k++) yCtrl += w[k] * xBuf[k];

                // Secondary acoustic path output y_ac[n] = S(z) * yCtrl[n]
                for (int k = sLen - 1; k > 0; k--) yHist[k] = yHist[k - 1];
                yHist[0] = yCtrl;
                double yAc = 0.0;
                for (int j = 0; j < sLen; j++) yAc += DefaultSecondaryPath[j] * yHist[j];

                double e = d[i] - yAc;
                double pwr = 1e-4;
                for (int k = 0; k < order; k++) pwr += xfBuf[k] * xfBuf[k];
                double step = Math.Min(0.5, mu) / pwr;
                double decay = 1.0 - leakGamma * mu;
                for (int k = 0; k < order; k++) w[k] = decay * w[k] + step * e * xfBuf[k];

                yEst[i] = yAc;
                eOut[i] = e;
            }
        }

        private static void RunRls(double[] d, double[] x, double[] yEst, double[] eOut, double[] w, int order, double lambda)
        {
            int n = d.Length;
            var p = new double[order, order];
            double invDelta = 100.0;
            for (int i = 0; i < order; i++) p[i, i] = invDelta;

            var xBuf = new double[order];
            var px = new double[order];
            var kGain = new double[order];
            double invLam = 1.0 / lambda;

            for (int i = 0; i < n; i++)
            {
                for (int k = order - 1; k > 0; k--) xBuf[k] = xBuf[k - 1];
                xBuf[0] = x[i];

                double y = 0.0;
                for (int k = 0; k < order; k++) y += w[k] * xBuf[k];
                double e = d[i] - y;

                // Px = P * x
                double xPx = 0.0;
                for (int r = 0; r < order; r++)
                {
                    double acc = 0.0;
                    for (int c = 0; c < order; c++) acc += p[r, c] * xBuf[c];
                    px[r] = acc;
                    xPx += xBuf[r] * acc;
                }
                double denom = lambda + xPx;
                for (int r = 0; r < order; r++) kGain[r] = px[r] / Math.Max(1e-12, denom);
                for (int r = 0; r < order; r++) w[r] += kGain[r] * e;

                // P = (P - k * (Px)^T) / lambda + periodic symmetrization to prevent floating-point drift
                for (int r = 0; r < order; r++)
                {
                    double kr = kGain[r];
                    for (int c = 0; c < order; c++)
                        p[r, c] = (p[r, c] - kr * px[c]) * invLam;
                }
                if ((i & 15) == 0)
                {
                    for (int r = 0; r < order; r++)
                    {
                        p[r, r] = Math.Max(1e-9, p[r, r]);
                        for (int c = r + 1; c < order; c++)
                        {
                            double sym = 0.5 * (p[r, c] + p[c, r]);
                            p[r, c] = sym;
                            p[c, r] = sym;
                        }
                    }
                }

                yEst[i] = y;
                eOut[i] = d[i] - Dot(w, xBuf);
            }
        }

        private static void RunApa(double[] d, double[] x, double[] yEst, double[] eOut, double[] w, int order, double mu, int projOrder)
        {
            int n = d.Length;
            int pOrd = Math.Max(2, Math.Min(6, projOrder));
            var xMat = new double[order, pOrd]; // columns = recent input vectors
            var dHist = new double[pOrd];
            var eVec = new double[pOrd];
            var gMat = new double[pOrd, pOrd];
            var sol = new double[pOrd];

            for (int i = 0; i < n; i++)
            {
                // Shift columns right in X[order, pOrd] and dHist
                for (int c = pOrd - 1; c > 0; c--)
                {
                    dHist[c] = dHist[c - 1];
                    for (int r = 0; r < order; r++) xMat[r, c] = xMat[r, c - 1];
                }
                dHist[0] = d[i];
                for (int r = order - 1; r > 0; r--) xMat[r, 0] = xMat[r - 1, 0];
                xMat[0, 0] = x[i];

                // eVec = dHist - X^T * w
                for (int c = 0; c < pOrd; c++)
                {
                    double y = 0.0;
                    for (int r = 0; r < order; r++) y += w[r] * xMat[r, c];
                    eVec[c] = dHist[c] - y;
                    if (c == 0) { yEst[i] = y; eOut[i] = eVec[0]; }
                }

                // G = X^T * X + delta * I
                for (int r = 0; r < pOrd; r++)
                {
                    for (int c = 0; c < pOrd; c++)
                    {
                        double acc = 0.0;
                        for (int k = 0; k < order; k++) acc += xMat[k, r] * xMat[k, c];
                        gMat[r, c] = acc + (r == c ? 1e-3 : 0.0);
                    }
                }

                // Solve G * sol = eVec
                if (SolveSmallLinear(gMat, eVec, sol, pOrd))
                {
                    for (int k = 0; k < order; k++)
                    {
                        double deltaW = 0.0;
                        for (int c = 0; c < pOrd; c++) deltaW += xMat[k, c] * sol[c];
                        w[k] += mu * deltaW;
                    }
                }
            }
        }

        private static void RunKalmanAnc(double[] d, double[] x, double[] yEst, double[] eOut, double[] w, int order)
        {
            int n = d.Length;
            var xBuf = new double[order];
            var pDiag = new double[order];
            for (int k = 0; k < order; k++) pDiag[k] = 0.25;
            double qProc = 1e-6;
            double rMeas = Math.Max(0.15, ComputeMeanSquare(d));

            for (int i = 0; i < n; i++)
            {
                for (int k = order - 1; k > 0; k--) xBuf[k] = xBuf[k - 1];
                xBuf[0] = x[i];

                double y = 0.0;
                double sInn = rMeas;
                for (int k = 0; k < order; k++)
                {
                    pDiag[k] += qProc;
                    y += w[k] * xBuf[k];
                    sInn += xBuf[k] * pDiag[k] * xBuf[k];
                }
                double e = d[i] - y;
                double invS = 1.0 / Math.Max(1e-12, sInn);
                for (int k = 0; k < order; k++)
                {
                    double kg = pDiag[k] * xBuf[k] * invS;
                    w[k] += kg * e;
                    pDiag[k] = Math.Max(1e-8, (1.0 - kg * xBuf[k]) * pDiag[k]);
                }

                yEst[i] = y;
                eOut[i] = e;
            }
        }

        private static void RunSpectralWiener(double[] primary, double[] yEst, double[] eOut, double fs)
        {
            int n = primary.Length;
            int nfft = 512;
            int hop = 256;
            // Exact COLA Root-Hann (Sine) window for distortion-free 50% overlap-add
            var win = new double[nfft];
            for (int i = 0; i < nfft; i++) win[i] = Math.Sin(Math.PI * (i + 0.5) / nfft);

            int nFrames = Math.Max(1, (n - nfft) / hop + 1);
            var noisePsd = new double[nfft];
            var framePsds = new double[nFrames][];
            var framePwr = new double[nFrames];
            var re = new double[nfft];
            var im = new double[nfft];

            for (int f = 0; f < nFrames; f++)
            {
                int off = f * hop;
                for (int i = 0; i < nfft; i++)
                {
                    re[i] = (off + i < n) ? primary[off + i] * win[i] : 0.0;
                    im[i] = 0.0;
                }
                FftEngine.Forward(re, im);
                var pv = new double[nfft];
                double sumP = 0.0;
                for (int k = 0; k < nfft; k++)
                {
                    double p = re[k] * re[k] + im[k] * im[k];
                    pv[k] = p;
                    sumP += p;
                }
                framePsds[f] = pv;
                framePwr[f] = sumP;
            }

            // Quietest 25% of frames estimate the stationary noise floor PSD
            var order = new int[nFrames];
            for (int f = 0; f < nFrames; f++) order[f] = f;
            Array.Sort(order, delegate(int a, int b) { return framePwr[a].CompareTo(framePwr[b]); });
            int qCount = Math.Max(1, nFrames / 4);
            for (int q = 0; q < qCount; q++)
            {
                double[] pv = framePsds[order[q]];
                for (int k = 0; k < nfft; k++) noisePsd[k] += pv[k];
            }
            for (int k = 0; k < nfft; k++) noisePsd[k] /= qCount;

            var accOut = new double[n];
            var accWin = new double[n];
            for (int f = -1; f <= nFrames; f++)
            {
                int off = f * hop;
                for (int i = 0; i < nfft; i++)
                {
                    int idx = off + i;
                    re[i] = (idx >= 0 && idx < n) ? primary[idx] * win[i] : 0.0;
                    im[i] = 0.0;
                }
                FftEngine.Forward(re, im);
                for (int k = 0; k < nfft; k++)
                {
                    double pwr = re[k] * re[k] + im[k] * im[k];
                    double snrPost = Math.Max(0.0, pwr - 1.20 * noisePsd[k]);
                    double gain = Math.Max(0.10, snrPost / Math.Max(1e-18, pwr));
                    re[k] *= gain;
                    im[k] *= gain;
                }
                FftEngine.Inverse(re, im);
                for (int i = 0; i < nfft; i++)
                {
                    int idx = off + i;
                    if (idx >= 0 && idx < n)
                    {
                        accOut[idx] += re[i] * win[i];
                        accWin[idx] += win[i] * win[i];
                    }
                }
            }
            for (int i = 0; i < n; i++)
            {
                eOut[i] = accWin[i] > 0.05 ? accOut[i] / accWin[i] : primary[i];
                yEst[i] = primary[i] - eOut[i];
            }
        }

        private static double[] ApplySelectedPostFilter(
            double[] input, double fs, AncPostFilterKind kind,
            double[] firTaps, SosFilter sos, double[] customB, double[] customA,
            out string desc)
        {
            if (kind == AncPostFilterKind.DesignedFilterTab4)
            {
                if (firTaps != null && firTaps.Length > 0)
                {
                    desc = "Tab 4 FIR (" + firTaps.Length + " taps)";
                    return FilterVerifier.RunReference(firTaps, input);
                }
                if (sos != null && sos.SectionCount > 0)
                {
                    desc = "Tab 4 IIR SOS (" + sos.SectionCount + " biquads)";
                    return FilterVerifier.RunReference(sos, input);
                }
                if (customB != null && customB.Length > 0)
                {
                    desc = "Tab 4 Rational Filter";
                    return RationalFilter.Apply(input, customB, customA ?? new[] { 1.0 });
                }
                desc = "Tab 4 Filter (Not Designed)";
                return (double[])input.Clone();
            }
            if (kind == AncPostFilterKind.IeeeSpeechBandpass)
            {
                double lo = Math.Min(300.0, fs * 0.15);
                double hi = Math.Min(3400.0, fs * 0.45);
                SosFilter bp = ClassicFilterDesign.Butterworth(4, lo, fs, FilterPassType.BandPass, hi);
                desc = "IEEE Speech Bandpass (300-3400 Hz)";
                return FilterVerifier.RunReference(bp, input);
            }
            if (kind == AncPostFilterKind.IeeeHumNotch50Hz)
            {
                double[] cur = (double[])input.Clone();
                double[] freqs = { 50.0, 100.0, 150.0 };
                foreach (double f0 in freqs)
                {
                    if (f0 * 1.15 < fs * 0.48)
                    {
                        SosFilter notch = ClassicFilterDesign.Butterworth(2, f0 * 0.90, fs, FilterPassType.BandStop, f0 * 1.10);
                        cur = FilterVerifier.RunReference(notch, cur);
                    }
                }
                desc = "IEEE 50/100/150 Hz Hum Comb Notch";
                return cur;
            }
            if (kind == AncPostFilterKind.IeeeSubsonicHpf80Hz)
            {
                SosFilter hp = ClassicFilterDesign.Butterworth(4, Math.Min(80.0, fs * 0.2), fs, FilterPassType.HighPass, 0.0);
                desc = "IEEE Subsonic Rumble HPF (80 Hz)";
                return FilterVerifier.RunReference(hp, input);
            }
            if (kind == AncPostFilterKind.IeeeVoiceLpf4kHz)
            {
                SosFilter lp = ClassicFilterDesign.Butterworth(4, Math.Min(4000.0, fs * 0.45), fs, FilterPassType.LowPass, 0.0);
                desc = "IEEE Voice Anti-Aliasing LPF (4 kHz)";
                return FilterVerifier.RunReference(lp, input);
            }
            desc = "None (ANC Only)";
            return (double[])input.Clone();
        }

        private static void ComputeMseCurve(double[] eOut, double[] sClean, double[] mseDb)
        {
            double env = 1e-6;
            for (int i = 0; i < mseDb.Length; i++)
            {
                double err = eOut[i] - sClean[i];
                env = 0.97 * env + 0.03 * (err * err);
                mseDb[i] = 10.0 * Math.Log10(Math.Max(1e-12, env));
            }
        }

        private static void ComputeMagnitudeSpectrumDb(double[] pre, double[] post, double fs,
            out double[] freqHz, out double[] preDb, out double[] postDb)
        {
            int nfft = 1024;
            while (nfft < pre.Length && nfft < 4096) nfft <<= 1;
            int half = nfft / 2 + 1;
            freqHz = new double[half];
            preDb = new double[half];
            postDb = new double[half];
            var re1 = new double[nfft]; var im1 = new double[nfft];
            var re2 = new double[nfft]; var im2 = new double[nfft];

            int use = Math.Min(nfft, pre.Length);
            double wSum = 0.0;
            for (int i = 0; i < use; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / Math.Max(1, use - 1)));
                wSum += w;
                re1[i] = pre[i] * w;
                re2[i] = post[i] * w;
            }
            FftEngine.Forward(re1, im1);
            FftEngine.Forward(re2, im2);
            double norm = 2.0 / Math.Max(1e-9, wSum);
            for (int k = 0; k < half; k++)
            {
                freqHz[k] = k * fs / nfft;
                double m1 = Math.Sqrt(re1[k] * re1[k] + im1[k] * im1[k]) * norm;
                double m2 = Math.Sqrt(re2[k] * re2[k] + im2[k] * im2[k]) * norm;
                preDb[k] = 20.0 * Math.Log10(Math.Max(1e-8, m1));
                postDb[k] = 20.0 * Math.Log10(Math.Max(1e-8, m2));
            }
        }

        private static bool SolveSmallLinear(double[,] a, double[] b, double[] x, int n)
        {
            var m = new double[n, n + 1];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++) m[r, c] = a[r, c];
                m[r, n] = b[r];
            }
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                for (int r = col + 1; r < n; r++)
                    if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
                if (Math.Abs(m[piv, col]) < 1e-12) return false;
                if (piv != col)
                {
                    for (int c = col; c <= n; c++) { double t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t; }
                }
                double inv = 1.0 / m[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    double f = m[r, col] * inv;
                    for (int c = col; c <= n; c++) m[r, c] -= f * m[col, c];
                }
            }
            for (int r = n - 1; r >= 0; r--)
            {
                double s = m[r, n];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / m[r, r];
            }
            return true;
        }

        private static double Dot(double[] a, double[] b)
        {
            double s = 0.0;
            for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
            return s;
        }

        private static double ComputeMeanSquare(double[] x)
        {
            if (x == null || x.Length == 0) return 0.0;
            double s = 0.0;
            for (int i = 0; i < x.Length; i++) s += x[i] * x[i];
            return s / x.Length;
        }

        private static double ComputeRms(double[] x) { return Math.Sqrt(ComputeMeanSquare(x)); }

        private static double ComputeRmsDiff(double[] a, double[] b)
        {
            int n = Math.Min(a.Length, b.Length);
            if (n == 0) return 0.0;
            double s = 0.0;
            for (int i = 0; i < n; i++) { double d = a[i] - b[i]; s += d * d; }
            return Math.Sqrt(s / n);
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
