// =====================================================================
// ENF OcsFFT — Core / Audio / AudioLabAdvancedEngine.cs
// ---------------------------------------------------------------------
// Phase-2 Deep Analog + Digital Audio Lab Engine:
//   9A: CCIR-468 (ITU-R 468) Weighting, AES17 Dynamic Range, 50/60 Hz
//       Mains Hum Inspector, SPL Calibration & .cal Mic Correction
//   9B: THD+N vs Level ("Hockey Curve"), Crosstalk/CMRR, Class-AB
//       Crossover Distortion vs Class-D PWM + Dead-Time + LC Filter
//   9C: 3D Waterfall CSD Heatmap, Octave-Band RT60, Room Modes (L/W/H),
//       STIPA (IEC 60268-16), and Kirkeby Regularized Auto-EQ Inverse
//   9D: Full Thiele-Small Added-Mass ID (Vas/Bl/Mms/Cms), Le Inductance,
//       and Sealed / Bass-Reflex Enclosure Simulator
//   9E: Dunn J-Test Jitter, ASRC & PPM Clock Drift, NLMS ANC/AEC
//       Adaptive Canceller, PDM MEMS (CIC+Comp+HB), and I2S Audio Bridge
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Audio
{
    public sealed class ExtendedAudioDiagnostics
    {
        public double Ccir468RmsDb;
        public double Aes17DynamicRangeDb;
        public double MainsFreqHz;
        public double[] MainsHarmonicsDbfs; // H1..H5
        public double SplDb;
        public string Summary;
    }

    public sealed class ThdNLevelResult
    {
        public double[] LevelsDbfs;
        public double[] ThdNPercent;
        public double[] ThdNDb;
        public double SweetSpotLevelDbfs;
        public double MinThdNPercent;
        public double[] FreqHz;
        public double[] CrosstalkDb;
        public double[] CmrrDb;
        public string Summary;
    }

    public sealed class ClassAbVsClassDResult
    {
        public double[] TimeSec;
        public double[] ClassAbOut;
        public double[] ClassDOut;
        public double[] IdealRef;
        public double[] FreqHz;
        public double[] ClassAbSpecDbc;
        public double[] ClassDSpecDbc;
        public double ClassAbThdPercent;
        public double ClassDThdPercent;
        public string Summary;
    }

    public sealed class RoomModeEntry
    {
        public int P;
        public int Q;
        public int R;
        public double FreqHz;
        public string Kind;
    }

    public sealed class AdvancedRoomResult
    {
        public double[] OctaveCentersHz;
        public double[] OctaveRt60Sec;
        public double SchroederFreqHz;
        public List<RoomModeEntry> Modes;
        public double Stipa;
        public double[,] CsdWaterfallDb; // [slices, freqBins]
        public double CsdTimeStepMs;
        public double CsdFreqStepHz;
        public double[] AutoEqFreqHz;
        public double[] RoomMagDb;
        public double[] AutoEqGainDb;
        public double[] CorrectedMagDb;
        public string Summary;
    }

    public sealed class FullThieleSmallResult
    {
        public double FsFreeHz;
        public double FsMassHz;
        public double MmsGrams;
        public double CmsMmPerN;
        public double VasLiters;
        public double BlTeslaMeters;
        public double Eta0Percent;
        public double[] FreqHz;
        public double[] ZMagOhms;
        public double[] ZPhaseDeg;
        public double[] BoxSplDb;
        public double[] SealedSplDb;
        public double BoxF3Hz;
        public double BoxQtcOrFb;
        public double PortLengthCm;
        public string Summary;
    }

    public sealed class JitterAsrcResult
    {
        public double[] JTestFreqHz;
        public double[] JTestSpecDbc;
        public double JitterSidebandPeakDbc;
        public double IntegratedJitterPs;
        public double[] AsrcFreqHz;
        public double[] AsrcSpecDb;
        public double AsrcImageSuppressionDb;
        public double ClockDriftPhaseDeg;
        public string Summary;
    }

    public sealed class AdaptiveFilterResult
    {
        public double[] TimeSec;
        public double[] MseCurveDb;
        public double[] PrimaryPlusNoise;
        public double[] ResidualError;
        public double CancellationDb;
        public string Summary;
    }

    public sealed class DigitalAudioBusResult
    {
        public double[] PdmTimeSec;
        public double[] PdmDecodedPcm;
        public double[] PdmFreqHz;
        public double[] PdmSpecDbfs;
        public double PdmSnrDb;
        public double[] I2sTimeSec;
        public double[] I2sLeftPcm;
        public double[] I2sRightPcm;
        public int I2sDecodedWords;
        public double I2sSnrDb;
        public string Summary;
    }

    public static class AudioLabAdvancedEngine
    {
        // ==================================================================
        // 9A: CCIR-468 WEIGHTING, AES17 DR, MAINS HUM & SPL CALIBRATION
        // ==================================================================
        /// <summary>ITU-R BS.468-4 (CCIR-468) noise weighting gain in dB (0 dB @ 1 kHz, +12.2 dB @ 6.3 kHz).</summary>
        public static double Ccir468GainDb(double freqHz)
        {
            if (freqHz <= 0.0) return -160.0;
            // Exact rational polynomial approximation of ITU-R 468-4 (h1, h2 poles/zeros normalized at 1 kHz)
            double f = freqHz;
            double f2 = f * f;
            double f4 = f2 * f2;
            double f6 = f4 * f2;
            double h1 = -4.737338981378384e-24 * f6
                      + 2.043828333606125e-15 * f4
                      - 1.363894795463638e-7 * f2
                      + 1.0;
            double h2 = 1.306612257412824e-19 * f4 * f
                      - 2.118150887518656e-11 * f2 * f
                      + 5.559488023498642e-4 * f;
            double rI = 1.246332637532143e-4 * f / Math.Sqrt(h1 * h1 + h2 * h2);
            double db = 18.2 + 20.0 * Math.Log10(Math.Max(1e-12, rI));
            return db;
        }

        public static double[] ParseAndInterpolateMicCal(string calText, double[] targetFreqsHz)
        {
            var ptsFreq = new List<double>();
            var ptsDb = new List<double>();
            if (!string.IsNullOrWhiteSpace(calText))
            {
                string[] lines = calText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln.StartsWith("*") || ln.StartsWith("#") || ln.StartsWith(";")) continue;
                    string[] tok = ln.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                    double f, db;
                    if (tok.Length >= 2
                        && double.TryParse(tok[0], NumberStyles.Float, CultureInfo.InvariantCulture, out f)
                        && double.TryParse(tok[1], NumberStyles.Float, CultureInfo.InvariantCulture, out db)
                        && f > 0.0)
                    {
                        ptsFreq.Add(f);
                        ptsDb.Add(db);
                    }
                }
            }
            var outDb = new double[targetFreqsHz.Length];
            if (ptsFreq.Count < 2) return outDb;

            for (int i = 0; i < targetFreqsHz.Length; i++)
            {
                double f = targetFreqsHz[i];
                if (f <= ptsFreq[0]) { outDb[i] = ptsDb[0]; continue; }
                if (f >= ptsFreq[ptsFreq.Count - 1]) { outDb[i] = ptsDb[ptsDb.Count - 1]; continue; }
                for (int k = 1; k < ptsFreq.Count; k++)
                {
                    if (f <= ptsFreq[k])
                    {
                        double t = Math.Log(f / ptsFreq[k - 1]) / Math.Log(ptsFreq[k] / ptsFreq[k - 1]);
                        outDb[i] = ptsDb[k - 1] + t * (ptsDb[k] - ptsDb[k - 1]);
                        break;
                    }
                }
            }
            return outDb;
        }

        public static ExtendedAudioDiagnostics AnalyzeExtendedDiagnostics(
            double[] samples,
            double sampleRateHz,
            double mainsHz = 50.0,
            double splOffsetDb = 94.0)
        {
            if (samples == null || samples.Length < 64)
                throw new ArgumentException("Need at least 64 samples.");
            if (sampleRateHz <= 0.0) sampleRateHz = 48000.0;

            int nfft = NextPow2AtMost(Math.Min(16384, samples.Length));
            if (nfft < 256) nfft = NextPow2AtMost(samples.Length);
            double[] win = new double[nfft];
            double wSum = 0.0, wSqSum = 0.0;
            double mean = 0.0;
            for (int i = 0; i < nfft; i++) mean += samples[i];
            mean /= nfft;
            for (int i = 0; i < nfft; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (nfft - 1)));
                win[i] = (samples[i] - mean) * w;
                wSum += w;
                wSqSum += w * w;
            }
            var re = new double[nfft];
            var im = new double[nfft];
            FftEngine.RealForward(win, re, im);

            double ccirPow = 0.0;
            double flatPow = 0.0;
            double binHz = sampleRateHz / nfft;
            int half = nfft / 2;
            var binPow = new double[half];
            int peakBin = 1;
            double maxBinP = 0.0;
            for (int k = 1; k < half; k++)
            {
                double f = k * binHz;
                if (f < 20.0 || f > 20000.0) continue;
                double p = 2.0 * (re[k] * re[k] + im[k] * im[k]) / (nfft * wSqSum);
                binPow[k] = p;
                if (p > maxBinP) { maxBinP = p; peakBin = k; }
                flatPow += p;
                double g468 = Math.Pow(10.0, Ccir468GainDb(f) / 10.0);
                ccirPow += p * g468;
            }
            double ccirDb = ccirPow > 1e-18 ? 10.0 * Math.Log10(ccirPow) : -140.0;

            // Noise floor excluding the dominant test tone lobe (+/- 4 bins) & its low-order harmonics for AES17 DR
            double noisePow = 0.0;
            for (int k = 1; k < half; k++)
            {
                double f = k * binHz;
                if (f < 20.0 || f > 20000.0) continue;
                if (Math.Abs(k - peakBin) <= 4) continue;
                bool isHarm = false;
                for (int h = 2; h <= 5; h++)
                {
                    if (Math.Abs(k - h * peakBin) <= 2) { isHarm = true; break; }
                }
                if (!isHarm) noisePow += binPow[k];
            }
            double noiseDb = noisePow > 1e-18 ? 10.0 * Math.Log10(noisePow) : -140.0;
            double flatDb = flatPow > 1e-18 ? 10.0 * Math.Log10(flatPow) : -140.0;

            // Mains hum harmonics H1..H5
            var mainsHarm = new double[5];
            for (int h = 1; h <= 5; h++)
            {
                double fh = mainsHz * h;
                int b = (int)Math.Round(fh / binHz);
                if (b >= 1 && b < half)
                {
                    double a = 2.0 * Math.Sqrt(re[b] * re[b] + im[b] * im[b]) / wSum;
                    mainsHarm[h - 1] = 20.0 * Math.Log10(Math.Max(1e-8, a));
                }
                else
                {
                    mainsHarm[h - 1] = -140.0;
                }
            }

            // AES17 Dynamic Range relative to full scale (using residual noise floor outside carrier)
            double aes17Dr = Math.Max(0.0, Math.Min(144.0, -noiseDb));
            double splDb = flatDb + splOffsetDb;

            return new ExtendedAudioDiagnostics
            {
                Ccir468RmsDb = ccirDb,
                Aes17DynamicRangeDb = aes17Dr,
                MainsFreqHz = mainsHz,
                MainsHarmonicsDbfs = mainsHarm,
                SplDb = splDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "CCIR-468={0:F1} dBFS | AES17 Est. DR={1:F1} dB | Cal SPL={2:F1} dB SPL | {3:F0}Hz Hum H1={4:F1} dBFS, H2={5:F1} dBFS",
                    ccirDb, aes17Dr, splDb, mainsHz, mainsHarm[0], mainsHarm[1])
            };
        }

        // ==================================================================
        // 9B: THD+N HOCKEY CURVE, CROSSTALK/CMRR, CLASS-AB vs CLASS-D
        // ==================================================================
        public static ThdNLevelResult AnalyzeThdNHockeyAndCrosstalk(
            double sampleRateHz = 48000.0,
            double noiseFloorDbfs = -94.0,
            double a2 = 0.004,
            double a3 = 0.015,
            double strayCapPf = 45.0,
            double resistorMismatchPct = 0.25)
        {
            if (sampleRateHz < 32000.0) sampleRateHz = 48000.0;
            const int n = 4096;
            const int nSteps = 22;
            var levels = new double[nSteps];
            var thdNPct = new double[nSteps];
            var thdNDb = new double[nSteps];
            var rng = new Random(901);
            double noiseRms = Math.Pow(10.0, noiseFloorDbfs / 20.0);
            double f0 = Math.Round(997.0 * n / sampleRateHz) * sampleRateHz / n;

            double minThdN = double.PositiveInfinity;
            double sweetLvl = -10.0;

            for (int s = 0; s < nSteps; s++)
            {
                double lvlDb = -75.0 + s * (75.0 / (nSteps - 1));
                levels[s] = lvlDb;
                double amp = Math.Pow(10.0, lvlDb / 20.0);

                var y = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double x = amp * Math.Sin(2.0 * Math.PI * f0 * i / sampleRateHz);
                    double nl = x + a2 * x * x + a3 * x * x * x;
                    // Soft-clip saturation above 0.85 FS
                    if (Math.Abs(nl) > 0.85)
                        nl = Math.Sign(nl) * (0.85 + 0.15 * Math.Tanh((Math.Abs(nl) - 0.85) / 0.15));
                    y[i] = nl + noiseRms * (rng.NextDouble() * 2.0 - 1.0) * 1.732;
                }
                AudioSignalMetrics m = AudioLabEngine.AnalyzeSignalMetrics(y, sampleRateHz);
                thdNPct[s] = m.ThdPlusNoisePercent;
                thdNDb[s] = 20.0 * Math.Log10(Math.Max(1e-7, m.ThdPlusNoisePercent / 100.0));
                if (m.ThdPlusNoisePercent < minThdN)
                {
                    minThdN = m.ThdPlusNoisePercent;
                    sweetLvl = lvlDb;
                }
            }

            // Crosstalk (capacitive coupling C_stray across Z_src=600 Ohm) & CMRR (resistor bridge mismatch)
            const int fPts = 120;
            var freqHz = new double[fPts];
            var xtalkDb = new double[fPts];
            var cmrrDb = new double[fPts];
            double cStray = Math.Max(1.0, strayCapPf) * 1e-12;
            double zSrc = 600.0;
            double dcCmrr = 20.0 * Math.Log10(Math.Max(1e-5, (resistorMismatchPct * 0.01) * 0.5)); // negative dB

            for (int i = 0; i < fPts; i++)
            {
                double f = 20.0 * Math.Pow(20000.0 / 20.0, (double)i / (fPts - 1));
                freqHz[i] = f;
                double w = 2.0 * Math.PI * f;
                double xc = 1.0 / (w * cStray);
                double xt = zSrc / Math.Sqrt(zSrc * zSrc + xc * xc);
                xtalkDb[i] = Math.Max(-130.0, 20.0 * Math.Log10(Math.Max(1e-7, xt)));
                // CMRR degrades above ~2 kHz due to op-amp common-mode pole
                double hfDeg = 20.0 * Math.Log10(Math.Sqrt(1.0 + Math.Pow(f / 3500.0, 2.0)));
                cmrrDb[i] = Math.Min(-10.0, dcCmrr + hfDeg);
            }

            return new ThdNLevelResult
            {
                LevelsDbfs = levels,
                ThdNPercent = thdNPct,
                ThdNDb = thdNDb,
                SweetSpotLevelDbfs = sweetLvl,
                MinThdNPercent = minThdN,
                FreqHz = freqHz,
                CrosstalkDb = xtalkDb,
                CmrrDb = cmrrDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Sweet-Spot THD+N={0:F4}% @ {1:F1} dBFS | 10 kHz Crosstalk={2:F1} dB | 10 kHz CMRR={3:F1} dB",
                    minThdN, sweetLvl, xtalkDb[fPts - 15], cmrrDb[fPts - 15])
            };
        }

        public static ClassAbVsClassDResult SimulateClassAbVsClassD(
            double toneHz = 1000.0,
            double ampVolts = 4.0,
            double classAbDeadZoneV = 0.28,
            double classDDeadTimeNs = 35.0,
            double classDSwitchKHz = 300.0)
        {
            const double audioFs = 48000.0;
            const int audioN = 2048;
            const int osr = 16; // 768 kHz internal PWM step rate
            double simFs = audioFs * osr;
            double fTone = Math.Round(toneHz * audioN / audioFs) * audioFs / audioN;

            var timeSec = new double[audioN];
            var abOut = new double[audioN];
            var dOut = new double[audioN];
            var refOut = new double[audioN];

            double vBus = 12.0;
            double fSw = Math.Max(150.0, Math.Min(600.0, classDSwitchKHz)) * 1000.0;
            double deadFrac = Math.Max(0.0, Math.Min(0.15, classDDeadTimeNs * 1e-9 * fSw));

            // 2nd-order LC output filter @ fc = 28 kHz, Q = 0.707 driving 8-Ohm speaker
            double lH = 22e-6, cF = 1.5e-6, rLoad = 8.0;
            double dt = 1.0 / simFs;
            double iL = 0.0, vC = 0.0;

            for (int n = 0; n < audioN; n++)
            {
                double tAudio = n / audioFs;
                timeSec[n] = tAudio;
                double vIn = ampVolts * Math.Sin(2.0 * Math.PI * fTone * tAudio);
                refOut[n] = vIn;

                // Class-AB push-pull crossover distortion (dead zone around 0V)
                double dz = Math.Max(0.0, classAbDeadZoneV);
                double ab = 0.0;
                if (vIn > dz) ab = vIn - dz * (1.0 - Math.Exp(-(vIn - dz) / 0.15));
                else if (vIn < -dz) ab = vIn + dz * (1.0 - Math.Exp(-(-vIn - dz) / 0.15));
                else ab = vIn * 0.08;
                abOut[n] = Math.Max(-vBus, Math.Min(vBus, ab));

                // Class-D oversampled PWM + dead-time zero-crossing nonlinearity + LC filter
                double vAccum = 0.0;
                for (int sub = 0; sub < osr; sub++)
                {
                    double tSub = (n * osr + sub) * dt;
                    double vMod = ampVolts * Math.Sin(2.0 * Math.PI * fTone * tSub);
                    double duty = 0.5 + 0.5 * (vMod / vBus);
                    // Dead-time voltage error depends on inductor current polarity
                    double signI = iL >= 0.0 ? 1.0 : -1.0;
                    double effDuty = Math.Max(0.0, Math.Min(1.0, duty - signI * deadFrac));
                    double triPhase = (tSub * fSw) % 1.0;
                    double vBridge = (triPhase < effDuty ? vBus : -vBus);

                    double dI = (vBridge - vC) / lH;
                    double dV = (iL - vC / rLoad) / cF;
                    iL += dt * dI;
                    vC += dt * dV;
                    vAccum += vC;
                }
                dOut[n] = vAccum / osr;
            }

            // Compute spectra & THD on steady-state second half
            int nSpec = 1024;
            var abTail = new double[nSpec];
            var dTail = new double[nSpec];
            Array.Copy(abOut, audioN - nSpec, abTail, 0, nSpec);
            Array.Copy(dOut, audioN - nSpec, dTail, 0, nSpec);

            double[] fGrid;
            double[] abSpec = ComputeDbcSpectrum(abTail, audioFs, out fGrid);
            double[] dSpec = ComputeDbcSpectrum(dTail, audioFs, out fGrid);
            double abThd = AudioLabEngine.AnalyzeSignalMetrics(abTail, audioFs).ThdPercent;
            double dThd = AudioLabEngine.AnalyzeSignalMetrics(dTail, audioFs).ThdPercent;

            return new ClassAbVsClassDResult
            {
                TimeSec = timeSec,
                ClassAbOut = abOut,
                ClassDOut = dOut,
                IdealRef = refOut,
                FreqHz = fGrid,
                ClassAbSpecDbc = abSpec,
                ClassDSpecDbc = dSpec,
                ClassAbThdPercent = abThd,
                ClassDThdPercent = dThd,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Class-AB (dead={0:F2}V) THD={1:F3}% | Class-D ({2:F0}kHz, td={3:F0}ns, LC) THD={4:F3}%",
                    classAbDeadZoneV, abThd, classDSwitchKHz, classDDeadTimeNs, dThd)
            };
        }

        // ==================================================================
        // 9C: WATERFALL CSD, OCTAVE RT60, ROOM MODES, STIPA & AUTO-EQ
        // ==================================================================
        public static AdvancedRoomResult AnalyzeAdvancedRoom(
            double[] ir,
            double sampleRateHz,
            double roomLenM = 5.2,
            double roomWidthM = 4.1,
            double roomHeightM = 2.8,
            double stiSnrDb = 12.0)
        {
            if (ir == null || ir.Length < 256) throw new ArgumentException("IR needs at least 256 samples.");
            if (sampleRateHz <= 0.0) sampleRateHz = 48000.0;

            // 1. Octave-Band RT60 (125..4000 Hz) via FFT bandpass filter + Schroeder EDC
            double[] octCenters = { 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0 };
            var octRt60 = new double[octCenters.Length];
            int nFftIr = FftEngine.NextPowerOfTwo(ir.Length);
            var irRe = new double[nFftIr];
            var irIm = new double[nFftIr];
            Array.Copy(ir, irRe, ir.Length);
            FftEngine.Forward(irRe, irIm);

            double binHz = sampleRateHz / nFftIr;
            for (int b = 0; b < octCenters.Length; b++)
            {
                double fc = octCenters[b];
                double fLo = fc / 1.41421356;
                double fHi = fc * 1.41421356;
                var bpRe = new double[nFftIr];
                var bpIm = new double[nFftIr];
                for (int k = 1; k < nFftIr / 2; k++)
                {
                    double f = k * binHz;
                    if (f >= fLo && f <= fHi)
                    {
                        bpRe[k] = irRe[k]; bpIm[k] = irIm[k];
                        bpRe[nFftIr - k] = irRe[nFftIr - k]; bpIm[nFftIr - k] = irIm[nFftIr - k];
                    }
                }
                FftEngine.Inverse(bpRe, bpIm);
                var bandIr = new double[ir.Length];
                Array.Copy(bpRe, bandIr, ir.Length);
                RoomAcousticsResult rr = RoomAcoustics.Analyze(bandIr, sampleRateHz);
                octRt60[b] = double.IsNaN(rr.Rt60Seconds) ? rr.EdtSeconds : rr.Rt60Seconds;
            }

            // 2. Room Axial / Tangential / Oblique Modes up to 250 Hz + Schroeder Freq
            double L = Math.Max(1.0, roomLenM), W = Math.Max(1.0, roomWidthM), H = Math.Max(1.0, roomHeightM);
            const double cSound = 343.0;
            var modes = new List<RoomModeEntry>();
            for (int p = 0; p <= 4; p++)
            {
                for (int q = 0; q <= 4; q++)
                {
                    for (int r = 0; r <= 3; r++)
                    {
                        if (p == 0 && q == 0 && r == 0) continue;
                        double f = 0.5 * cSound * Math.Sqrt((p / L) * (p / L) + (q / W) * (q / W) + (r / H) * (r / H));
                        if (f <= 250.0)
                        {
                            int nz = (p > 0 ? 1 : 0) + (q > 0 ? 1 : 0) + (r > 0 ? 1 : 0);
                            string kind = nz == 1 ? "Axial" : (nz == 2 ? "Tangential" : "Oblique");
                            modes.Add(new RoomModeEntry { P = p, Q = q, R = r, FreqHz = f, Kind = kind });
                        }
                    }
                }
            }
            modes.Sort((a, b) => a.FreqHz.CompareTo(b.FreqHz));
            double avgRt = double.IsNaN(octRt60[2]) ? 0.45 : octRt60[2];
            double vol = L * W * H;
            double fSchroeder = 2000.0 * Math.Sqrt(Math.Max(0.05, avgRt) / vol);

            // 3. STIPA (14 paired modulation points across 7 bands)
            double m = SpeechIntelligibility.MFromSnr(stiSnrDb);
            var stipaMtf = new double[7][];
            for (int b = 0; b < 7; b++)
            {
                stipaMtf[b] = new double[14];
                for (int k = 0; k < 14; k++) stipaMtf[b][k] = m;
            }
            double stipa = SpeechIntelligibility.Analyze(stipaMtf).Sti;

            // 4. 3D Waterfall / Cumulative Spectral Decay (CSD) Heatmap
            const int nSlices = 36;
            const int csdNfft = 512;
            const int csdBins = csdNfft / 2;
            var csdDb = new double[nSlices, csdBins];
            double stepMs = 4.0;
            int stepSamples = Math.Max(1, (int)(stepMs * 1e-3 * sampleRateHz));
            double peakMag = 1e-12;
            var rawSlices = new double[nSlices, csdBins];

            for (int s = 0; s < nSlices; s++)
            {
                int startIdx = s * stepSamples;
                var seg = new double[csdNfft];
                for (int i = 0; i < csdNfft && startIdx + i < ir.Length; i++)
                {
                    double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (csdNfft - 1)));
                    seg[i] = ir[startIdx + i] * w;
                }
                var sr = new double[csdNfft];
                var si = new double[csdNfft];
                FftEngine.RealForward(seg, sr, si);
                for (int k = 0; k < csdBins; k++)
                {
                    double mag = Math.Sqrt(sr[k] * sr[k] + si[k] * si[k]);
                    rawSlices[s, k] = mag;
                    if (s == 0 && mag > peakMag) peakMag = mag;
                }
            }
            for (int s = 0; s < nSlices; s++)
            {
                for (int k = 0; k < csdBins; k++)
                {
                    double db = 20.0 * Math.Log10(Math.Max(1e-5, rawSlices[s, k] / peakMag));
                    csdDb[s, k] = Math.Max(-75.0, Math.Min(0.0, db));
                }
            }

            // 5. Kirkeby Regularized Inverse Auto-EQ (on 128 frequency points 20..16000 Hz)
            const int eqPts = 128;
            var eqF = new double[eqPts];
            var roomDb = new double[eqPts];
            var eqGain = new double[eqPts];
            var corrDb = new double[eqPts];
            double reg = 0.04; // regularization lambda
            for (int i = 0; i < eqPts; i++)
            {
                double f = 20.0 * Math.Pow(16000.0 / 20.0, (double)i / (eqPts - 1));
                eqF[i] = f;
                int k = Math.Max(1, Math.Min(nFftIr / 2 - 1, (int)Math.Round(f / binHz)));
                Complex h = new Complex(irRe[k], irIm[k]);
                double mag = Math.Max(1e-4, h.Magnitude);
                // Kirkeby inverse: H_eq = conj(H) / (|H|^2 + reg)
                Complex hEq = Complex.Conjugate(h) / (mag * mag + reg);
                Complex hCorr = h * hEq;

                roomDb[i] = 20.0 * Math.Log10(mag);
                eqGain[i] = Math.Max(-12.0, Math.Min(12.0, 20.0 * Math.Log10(Math.Max(1e-4, hEq.Magnitude))));
                corrDb[i] = 20.0 * Math.Log10(Math.Max(1e-4, hCorr.Magnitude));
            }

            return new AdvancedRoomResult
            {
                OctaveCentersHz = octCenters,
                OctaveRt60Sec = octRt60,
                SchroederFreqHz = fSchroeder,
                Modes = modes,
                Stipa = stipa,
                CsdWaterfallDb = csdDb,
                CsdTimeStepMs = stepMs,
                CsdFreqStepHz = sampleRateHz / csdNfft,
                AutoEqFreqHz = eqF,
                RoomMagDb = roomDb,
                AutoEqGainDb = eqGain,
                CorrectedMagDb = corrDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Schroeder fS={0:F0} Hz | Modes<=250Hz={1} (1st Axial={2:F1} Hz) | STIPA={3:F3} | Oct RT60(1k)={4:F2}s",
                    fSchroeder, modes.Count, modes.Count > 0 ? modes[0].FreqHz : 0.0, stipa,
                    double.IsNaN(octRt60[3]) ? avgRt : octRt60[3])
            };
        }

        // ==================================================================
        // 9D: FULL THIELE-SMALL (Vas, Bl, Mms, Cms, Le) + ENCLOSURE SIM
        // ==================================================================
        public static FullThieleSmallResult AnalyzeFullSpeakerAndBox(
            double reOhms = 6.4,
            double fsHz = 42.0,
            double qms = 4.2,
            double qes = 0.48,
            double leMh = 0.45,
            double addedMassGrams = 20.0,
            double sdCm2 = 135.0,
            double boxVolLiters = 22.0,
            double portTuneHz = 38.0,
            double portDiamCm = 5.0)
        {
            reOhms = Math.Max(1.0, reOhms);
            fsHz = Math.Max(15.0, fsHz);
            qms = Math.Max(0.5, qms);
            qes = Math.Max(0.1, qes);
            double leH = Math.Max(0.0, leMh) * 1e-3;
            double mAddKg = Math.Max(1.0, addedMassGrams) * 1e-3;
            double sdM2 = Math.Max(10.0, sdCm2) * 1e-4;
            double vbM3 = Math.Max(1.0, boxVolLiters) * 1e-3;

            // Default physical driver estimate to synthesize shifted mass-loaded fs_m realistically
            // Typical 6.5" woofer Mms ~ 16g -> fs_m = fs * sqrt(Mms / (Mms + mAdd))
            double mmsKgNominal = 0.016;
            double fsMassHz = fsHz * Math.Sqrt(mmsKgNominal / (mmsKgNominal + mAddKg));

            // Identify Mms, Cms, Vas, Bl from free-air fs vs mass-loaded fs_m (Small's Added-Mass Eq)
            double ratioSq = (fsHz / fsMassHz) * (fsHz / fsMassHz);
            double mmsKg = mAddKg / Math.Max(0.05, ratioSq - 1.0);
            double ws = 2.0 * Math.PI * fsHz;
            double cms = 1.0 / (ws * ws * mmsKg); // m/N
            const double rhoAir = 1.18;
            const double cSound = 343.0;
            double vasM3 = rhoAir * cSound * cSound * sdM2 * sdM2 * cms;
            double vasLiters = vasM3 * 1000.0;
            double bl = Math.Sqrt(ws * mmsKg * reOhms / qes);
            double qts = (qms * qes) / (qms + qes);
            double eta0Pct = 100.0 * (4.0 * Math.PI * Math.PI / (cSound * cSound * cSound)) * (fsHz * fsHz * fsHz * vasM3 / qes);

            // Sweep |Z(f)| & theta_Z(f) WITH Le voice-coil inductance + Sealed & Vented Box SPL
            const int nPts = 220;
            var freq = new double[nPts];
            var zMag = new double[nPts];
            var zPh = new double[nPts];
            var sealedSpl = new double[nPts];
            var ventedSpl = new double[nPts];

            // Sealed box params
            double alpha = vasLiters / Math.Max(0.5, boxVolLiters);
            double fcb = fsHz * Math.Sqrt(1.0 + alpha);
            double qtc = qts * Math.Sqrt(1.0 + alpha);

            // Vented box params
            double fb = Math.Max(15.0, portTuneHz);
            double h = fb / fsHz;
            double aVent = h * h;
            double bVent = h / qts + (h * h) / qms;
            double cVent = 1.0 + alpha + h * h + h / (qts * qms);
            double dVent = 1.0 / qms + h / qts;

            double boxF3 = fcb;
            bool foundF3 = false;

            for (int i = 0; i < nPts; i++)
            {
                double f = 15.0 * Math.Pow(10000.0 / 15.0, (double)i / (nPts - 1));
                freq[i] = f;
                double w = 2.0 * Math.PI * f;
                Complex s = new Complex(0.0, w);

                // Impedance with Le: Z = Re + j*w*Le + Rem*(j*nu/Qms)/(1 - nu^2 + j*nu/Qms)
                double rem = reOhms * qms / qes;
                double nu = f / fsHz;
                Complex zMot = (rem * new Complex(0.0, nu / qms)) / new Complex(1.0 - nu * nu, nu / qms);
                Complex zTot = new Complex(reOhms, w * leH) + zMot;
                zMag[i] = zTot.Magnitude;
                zPh[i] = zTot.Phase * 180.0 / Math.PI;

                // Sealed box 2nd-order normalized highpass transfer
                Complex sSeal = new Complex(0.0, f / fcb);
                Complex hSeal = (sSeal * sSeal) / (sSeal * sSeal + sSeal / qtc + 1.0);
                sealedSpl[i] = 20.0 * Math.Log10(Math.Max(1e-5, hSeal.Magnitude));

                // Vented (Bass-Reflex) 4th-order highpass transfer
                Complex sn = new Complex(0.0, f / fsHz);
                Complex sn2 = sn * sn;
                Complex sn3 = sn2 * sn;
                Complex sn4 = sn2 * sn2;
                Complex hVent = sn4 / (sn4 + dVent * sn3 + cVent * sn2 + bVent * sn + aVent);
                ventedSpl[i] = 20.0 * Math.Log10(Math.Max(1e-5, hVent.Magnitude));

                if (!foundF3 && ventedSpl[i] >= -3.01)
                {
                    boxF3 = f;
                    foundF3 = true;
                }
            }

            // Port length formula (Helmholtz resonator): Lv = (c^2 * Av) / (4*pi^2 * fb^2 * Vb) - 0.732 * d_port
            double rPortM = Math.Max(0.005, portDiamCm * 0.005);
            double aPortM2 = Math.PI * rPortM * rPortM;
            double portLenM = (cSound * cSound * aPortM2) / (4.0 * Math.PI * Math.PI * fb * fb * vbM3) - 1.464 * rPortM;
            double portLenCm = Math.Max(1.0, portLenM * 100.0);

            return new FullThieleSmallResult
            {
                FsFreeHz = fsHz,
                FsMassHz = fsMassHz,
                MmsGrams = mmsKg * 1000.0,
                CmsMmPerN = cms * 1000.0,
                VasLiters = vasLiters,
                BlTeslaMeters = bl,
                Eta0Percent = eta0Pct,
                FreqHz = freq,
                ZMagOhms = zMag,
                ZPhaseDeg = zPh,
                SealedSplDb = sealedSpl,
                BoxSplDb = ventedSpl,
                BoxF3Hz = boxF3,
                BoxQtcOrFb = qtc,
                PortLengthCm = portLenCm,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Mms={0:F1}g | Vas={1:F1}L | Bl={2:F2} T·m | Sealed Qtc={3:F2} (Fcb={4:F1}Hz) | Vented Fb={5:F0}Hz F3={6:F1}Hz (Port L={7:F1}cm)",
                    mmsKg * 1000.0, vasLiters, bl, qtc, fcb, fb, boxF3, portLenCm)
            };
        }

        // ==================================================================
        // 9E: J-TEST JITTER, ASRC & CLOCK DRIFT, NLMS ANC/AEC, PDM & I2S
        // ==================================================================
        public static JitterAsrcResult SimulateJTestAndAsrc(
            double jitterPsRms = 120.0,
            double clockDriftPpm = 50.0)
        {
            const double fs = 48000.0;
            const int nfft = 8192;
            // Dunn J-Test: fs/4 (12 kHz) @ -3 dBFS + fs/192 (250 Hz) square modulation
            double fMain = fs * 0.25;
            double fMod = fs / 192.0; // 250 Hz
            double jSec = Math.Max(0.0, jitterPsRms) * 1e-12;
            var rng = new Random(409);

            var x = new double[nfft];
            for (int i = 0; i < nfft; i++)
            {
                double t = i / fs;
                double sq = Math.Sin(2.0 * Math.PI * fMod * t) >= 0.0 ? 1.0 : -1.0;
                double dtJitter = jSec * (1.25 * sq + 0.35 * (rng.NextDouble() * 2.0 - 1.0));
                x[i] = 0.707 * Math.Sin(2.0 * Math.PI * fMain * (t + dtJitter));
            }

            double[] jFreq;
            double[] jSpec = ComputeDbcSpectrum(x, fs, out jFreq);

            // Find worst J-Test sideband peak within +/- 2 kHz of fs/4 (excluding main lobe)
            double peakSideDbc = -160.0;
            for (int k = 1; k < jFreq.Length; k++)
            {
                double df = Math.Abs(jFreq[k] - fMain);
                if (df > 120.0 && df < 2500.0 && jSpec[k] > peakSideDbc)
                    peakSideDbc = jSpec[k];
            }

            // ASRC (44.1 kHz -> 48 kHz windowed-sinc polyphase resampling of 19 kHz tone) + Clock Drift
            const double fsSrc = 44100.0;
            const int nSrc = 4096;
            var src = new double[nSrc];
            for (int i = 0; i < nSrc; i++)
                src[i] = 0.8 * Math.Sin(2.0 * Math.PI * 19000.0 * i / fsSrc);

            const int nDst = 4096;
            var dst = new double[nDst];
            double ratio = fsSrc / fs;
            const int halfTaps = 16;
            for (int m = 0; m < nDst; m++)
            {
                double pos = m * ratio;
                int center = (int)Math.Floor(pos);
                double acc = 0.0, wSum = 0.0;
                for (int k = center - halfTaps + 1; k <= center + halfTaps; k++)
                {
                    if (k < 0 || k >= nSrc) continue;
                    double dx = pos - k;
                    double sinc = Math.Abs(dx) < 1e-9 ? 1.0 : Math.Sin(Math.PI * 0.90 * dx) / (Math.PI * 0.90 * dx);
                    double win = 0.54 + 0.46 * Math.Cos(Math.PI * dx / halfTaps);
                    double h = sinc * win;
                    acc += src[k] * h;
                    wSum += h;
                }
                dst[m] = wSum > 1e-9 ? acc / wSum : 0.0;
            }

            double[] asrcF;
            double[] asrcSpec = ComputeDbcSpectrum(dst, fs, out asrcF);
            // Measure imaging rejection above 21 kHz
            double maxImg = -160.0;
            for (int k = 0; k < asrcF.Length; k++)
            {
                if (asrcF[k] >= 21000.0 && asrcSpec[k] > maxImg) maxImg = asrcSpec[k];
            }
            double driftDeg = 360.0 * 1000.0 * (clockDriftPpm * 1e-6) * 1.0; // phase walk of 1 kHz tone over 1s

            return new JitterAsrcResult
            {
                JTestFreqHz = jFreq,
                JTestSpecDbc = jSpec,
                JitterSidebandPeakDbc = peakSideDbc,
                IntegratedJitterPs = jitterPsRms,
                AsrcFreqHz = asrcF,
                AsrcSpecDb = asrcSpec,
                AsrcImageSuppressionDb = -maxImg,
                ClockDriftPhaseDeg = driftDeg,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "J-Test ({0:F0} ps rms): Worst Sideband={1:F1} dBc | ASRC 44.1->48k Image Rej={2:F1} dB | {3:F0}ppm Drift={4:F1} deg/s @ 1kHz",
                    jitterPsRms, peakSideDbc, -maxImg, clockDriftPpm, driftDeg)
            };
        }

        public static AdaptiveFilterResult SimulateAdaptiveNlms(
            double sampleRateHz = 16000.0,
            double stepMu = 0.35,
            int filterTaps = 32)
        {
            if (sampleRateHz < 8000.0) sampleRateHz = 16000.0;
            filterTaps = Math.Max(8, Math.Min(128, filterTaps));
            stepMu = Math.Max(0.01, Math.Min(1.5, stepMu));

            const int n = 2400;
            var time = new double[n];
            var mseDb = new double[n];
            var primary = new double[n];
            var error = new double[n];

            // Unknown room/noise coupling path h_true (8 taps decaying)
            double[] hTrue = { 0.72, -0.42, 0.25, -0.14, 0.08, -0.04, 0.02, -0.01 };
            var xHist = new double[filterTaps];
            var w = new double[filterTaps];
            var rng = new Random(555);
            double emaMse = 1.0;

            double pInTail = 0.0, pErrTail = 0.0;
            for (int i = 0; i < n; i++)
            {
                time[i] = i / sampleRateHz;
                // Reference noise (bandlimited colored hum + white)
                double refNoise = 0.55 * Math.Sin(2.0 * Math.PI * 320.0 * time[i])
                                + 0.35 * (rng.NextDouble() * 2.0 - 1.0);
                for (int k = filterTaps - 1; k > 0; k--) xHist[k] = xHist[k - 1];
                xHist[0] = refNoise;

                // Correlated interference at primary mic d(n)
                double d = 0.0;
                for (int k = 0; k < hTrue.Length && k < filterTaps; k++) d += hTrue[k] * xHist[k];
                primary[i] = d;

                // Adaptive FIR prediction y(n) = w^T * x
                double y = 0.0;
                double xNorm = 1e-6;
                for (int k = 0; k < filterTaps; k++)
                {
                    y += w[k] * xHist[k];
                    xNorm += xHist[k] * xHist[k];
                }
                double e = d - y;
                error[i] = e;

                // NLMS weight update
                double step = stepMu / xNorm;
                for (int k = 0; k < filterTaps; k++) w[k] += step * e * xHist[k];

                emaMse = 0.96 * emaMse + 0.04 * (e * e);
                mseDb[i] = 10.0 * Math.Log10(Math.Max(1e-9, emaMse));

                if (i >= n / 2)
                {
                    pInTail += d * d;
                    pErrTail += e * e;
                }
            }
            double cancelDb = pErrTail > 1e-18 && pInTail > 1e-18 ? 10.0 * Math.Log10(pInTail / pErrTail) : 60.0;

            return new AdaptiveFilterResult
            {
                TimeSec = time,
                MseCurveDb = mseDb,
                PrimaryPlusNoise = primary,
                ResidualError = error,
                CancellationDb = cancelDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "NLMS Adaptive ANC/AEC ({0} taps, mu={1:F2}): Steady-State Cancellation = {2:F1} dB",
                    filterTaps, stepMu, cancelDb)
            };
        }

        public static DigitalAudioBusResult SimulatePdmAndI2sAudioBridge(bool philipsI2sFormat = true)
        {
            // 1. PDM MEMS Mic: 1-bit 2nd-order Sigma-Delta Modulator @ 3.072 MHz (64x OSR for 48 kHz)
            //    -> 4-stage CIC decimator (R=32) -> Halfband FIR (R=2) -> 48 kHz PCM
            const double pcmFs = 48000.0;
            const int pcmSamples = 1024;
            const int specLen = 512;
            const int cicR = 32;
            const int hbR = 2;
            const int osr = cicR * hbR; // 64
            double pdmFs = pcmFs * osr; // 3.072 MHz
            int nPdm = pcmSamples * osr;
            double fTonePdm = Math.Round(1000.0 * specLen / pcmFs) * pcmFs / specLen;

            // 2nd-order Sigma-Delta modulator
            double int1 = 0.0, int2 = 0.0, fb = 0.0;
            var cicStageBuf = new double[pcmSamples * hbR];
            double[] combPrev = new double[4];
            double i1 = 0, i2 = 0, i3 = 0, i4 = 0;
            int cicIdx = 0;

            for (int n = 0; n < nPdm; n++)
            {
                double x = 0.45 * Math.Sin(2.0 * Math.PI * fTonePdm * n / pdmFs);
                int1 += (x - fb);
                int2 += (int1 - fb);
                double bit = int2 >= 0.0 ? 1.0 : -1.0;
                fb = bit;

                // 4 integrators @ pdmFs
                i1 += bit;
                i2 += i1;
                i3 += i2;
                i4 += i3;

                if ((n + 1) % cicR == 0)
                {
                    double c1 = i4 - combPrev[0]; combPrev[0] = i4;
                    double c2 = c1 - combPrev[1]; combPrev[1] = c1;
                    double c3 = c2 - combPrev[2]; combPrev[2] = c2;
                    double c4 = c3 - combPrev[3]; combPrev[3] = c3;
                    cicStageBuf[cicIdx++] = c4 / Math.Pow(cicR, 4);
                }
            }

            // Halfband decimation by 2 (using Core Halfband FIR)
            HalfbandFirResult hb = FpgaMixedSignalEngine.DesignHalfbandFir(22);
            double[] hbTaps = hb.Taps;
            var pcmOut = new double[pcmSamples];
            var pdmTime = new double[pcmSamples];
            int halfT = hbTaps.Length / 2;
            for (int m = 0; m < pcmSamples; m++)
            {
                pdmTime[m] = m / pcmFs;
                int center = m * 2;
                double acc = 0.0;
                for (int k = 0; k < hbTaps.Length; k++)
                {
                    int idx = center + k - halfT;
                    if (idx >= 0 && idx < cicStageBuf.Length) acc += cicStageBuf[idx] * hbTaps[k];
                }
                pcmOut[m] = acc;
            }
            // Trim initial filter transient (first 64 samples) for SNR & spectrum
            var pdmTail = new double[specLen];
            Array.Copy(pcmOut, pcmSamples - specLen, pdmTail, 0, specLen);
            double[] pdmF;
            double[] pdmSpec = ComputeDbcSpectrum(pdmTail, pcmFs, out pdmF);
            double pdmSnr = AudioLabEngine.AnalyzeSignalMetrics(pdmTail, pcmFs).SinadDb;

            // 2. I2S Bus Generation + Real Core I2sDecoder Extraction -> Audio Reconstruction
            const int wordBits = 16;
            const int numFrames = 256; // 256 L + 256 R words
            const int osrBus = 2;      // 2 logic samples per SCK clock (low, high)
            int totalClocks = numFrames * 2 * wordBits + 2;
            var words = new uint[totalClocks * osrBus];

            double fToneI2s = Math.Round(1500.0 * numFrames / pcmFs) * pcmFs / numFrames;
            var refLeft = new double[numFrames];
            for (int f = 0; f < numFrames; f++)
                refLeft[f] = 0.75 * Math.Sin(2.0 * Math.PI * fToneI2s * f / pcmFs);

            int ptr = 0;
            for (int f = 0; f < numFrames; f++)
            {
                for (int ch = 0; ch < 2; ch++)
                {
                    double amp = ch == 0 ? refLeft[f] : -refLeft[f];
                    short q = (short)Math.Round(amp * 32767.0);
                    ushort uq = (ushort)q;
                    int wsLevel = philipsI2sFormat ? ch : (1 - ch);

                    for (int b = 0; b < wordBits; b++)
                    {
                        int bitIndex = philipsI2sFormat
                            ? (b == 0 ? -1 : wordBits - b) // 1-clock delay in Philips mode
                            : (wordBits - 1 - b);
                        int sdBit = 0;
                        if (bitIndex >= 0 && bitIndex < wordBits)
                            sdBit = (uq >> bitIndex) & 1;
                        else if (philipsI2sFormat && b == 0 && f > 0 && ch == 1)
                        {
                            short prevQ = (short)Math.Round(refLeft[f] * 32767.0);
                            sdBit = ((ushort)prevQ) & 1;
                        }
                        else if (philipsI2sFormat && b == 0 && f > 0 && ch == 0)
                        {
                            short prevQ = (short)Math.Round(-refLeft[f - 1] * 32767.0);
                            sdBit = ((ushort)prevQ) & 1;
                        }

                        uint wLow = (0u << 0) | ((uint)wsLevel << 1) | ((uint)sdBit << 2);
                        uint wHigh = (1u << 0) | ((uint)wsLevel << 1) | ((uint)sdBit << 2);
                        words[ptr++] = wLow;
                        words[ptr++] = wHigh;
                    }
                }
            }
            // Trailing clock edge with flipped WS so final Philips I2S LSB closes cleanly
            int tailWs = philipsI2sFormat ? 0 : 1;
            short lastR = (short)Math.Round(-refLeft[numFrames - 1] * 32767.0);
            uint tailSd = (uint)(((ushort)lastR) & 1);
            words[ptr++] = (0u << 0) | ((uint)tailWs << 1) | (tailSd << 2);
            words[ptr++] = (1u << 0) | ((uint)tailWs << 1) | (tailSd << 2);
            words[ptr++] = (0u << 0) | ((uint)tailWs << 1);
            words[ptr++] = (1u << 0) | ((uint)tailWs << 1);

            var cap = new LogicCapture(words, pcmFs * wordBits * 2.0 * osrBus, 3);
            var cfg = new DecoderConfig();
            cfg.MapPin(I2sDecoder.SckPin, 0);
            cfg.MapPin(I2sDecoder.WsPin, 1);
            cfg.MapPin(I2sDecoder.SdPin, 2);
            cfg.SetOption(I2sDecoder.FormatOption, philipsI2sFormat ? "i2s" : "left");
            cfg.SetOption(I2sDecoder.WordBitsOption, "16");

            DecoderResult dec = new I2sDecoder().Decode(cap, cfg);
            var lList = new List<double>();
            var rList = new List<double>();
            for (int i = 0; i < dec.Rows.Count; i++)
            {
                string txt = dec.Rows[i].Text;
                int hexPos = txt.IndexOf("0x", StringComparison.Ordinal);
                if (hexPos < 0) continue;
                int spPos = txt.IndexOf(' ', hexPos);
                string hexStr = spPos > hexPos ? txt.Substring(hexPos + 2, spPos - (hexPos + 2)) : txt.Substring(hexPos + 2);
                ushort rawU16;
                if (!ushort.TryParse(hexStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rawU16)) continue;
                double norm = ((short)rawU16) / 32768.0;
                if (txt.StartsWith("L ", StringComparison.Ordinal)) lList.Add(norm);
                else if (txt.StartsWith("R ", StringComparison.Ordinal)) rList.Add(norm);
            }
            int minCh = Math.Min(lList.Count, rList.Count);
            var i2sT = new double[minCh];
            for (int i = 0; i < minCh; i++) i2sT[i] = i / pcmFs;
            double[] lArr = lList.GetRange(0, minCh).ToArray();
            double[] rArr = rList.GetRange(0, minCh).ToArray();
            double i2sSnr = minCh >= 64 ? AudioLabEngine.AnalyzeSignalMetrics(lArr, pcmFs).SinadDb : 0.0;

            return new DigitalAudioBusResult
            {
                PdmTimeSec = pdmTime,
                PdmDecodedPcm = pcmOut,
                PdmFreqHz = pdmF,
                PdmSpecDbfs = pdmSpec,
                PdmSnrDb = pdmSnr,
                I2sTimeSec = i2sT,
                I2sLeftPcm = lArr,
                I2sRightPcm = rArr,
                I2sDecodedWords = dec.Rows.Count,
                I2sSnrDb = i2sSnr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "PDM MEMS (3.072MHz->48kHz CIC4+HB) SINAD={0:F1} dB | I2S ({1}) Decoded={2} words (L/R={3}), SINAD={4:F1} dB",
                    pdmSnr, philipsI2sFormat ? "Philips" : "Left-Just", dec.Rows.Count, minCh, i2sSnr)
            };
        }

        private static double[] ComputeDbcSpectrum(double[] x, double fs, out double[] freqHz)
        {
            int nfft = x.Length;
            var wBuf = new double[nfft];
            double wSum = 0.0;
            for (int i = 0; i < nfft; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (nfft - 1)));
                wBuf[i] = x[i] * w;
                wSum += w;
            }
            var re = new double[nfft];
            var im = new double[nfft];
            FftEngine.RealForward(wBuf, re, im);
            int half = nfft / 2;
            freqHz = new double[half];
            var db = new double[half];
            double maxA = 1e-12;
            var amps = new double[half];
            for (int k = 0; k < half; k++)
            {
                freqHz[k] = k * fs / nfft;
                double a = (k == 0 ? 1.0 : 2.0) * Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / wSum;
                amps[k] = a;
                if (k >= 1 && a > maxA) maxA = a;
            }
            for (int k = 0; k < half; k++)
                db[k] = 20.0 * Math.Log10(Math.Max(1e-8, amps[k] / maxA));
            return db;
        }

        private static int NextPow2AtMost(int n)
        {
            int p = 1;
            while (p * 2 <= n) p *= 2;
            return p;
        }
    }
}
