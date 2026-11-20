// =====================================================================
// ENF OcsFFT — Core / Audio / DigitalSignalMixer.cs
// ---------------------------------------------------------------------
// 4-Channel Digital Signal Mixer & Master DSP FX Bus for Tab 9F:
//   * Per-channel Gain (dB), Pan (-1..+1), Mute, Solo, Phase Invert (180°),
//     fractional/sample delay (ms), and built-in digital waveform generator
//     (Sine, Dual-Tone, Square, Sawtooth, Triangle, Log Chirp, Pink/White)
//   * Master DSP FX chain:
//       - Digital Ring Modulator / AM Multiplier (carrier Hz + depth)
//       - 3-Band Biquad Shelving / Peaking EQ (Low 120 Hz, Mid 1 kHz, High 6 kHz)
//       - Bitcrusher + Sample-Rate Decimation + Soft-Clip Saturation (tanh)
//       - Digital Feedback Delay / Echo Line
//       - Master Gain & -1 dBFS Soft Limiter / Normalizer
//   * Pre-Mix vs Post-Mix Hann-windowed FFT spectra, Stereo L/R Correlation,
//     Peak dBFS, RMS dBFS, Crest Factor.
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Audio
{
    public enum MixerWaveShape
    {
        Sine = 0,
        DualTone = 1,
        Square = 2,
        Sawtooth = 3,
        Triangle = 4,
        LogChirp = 5,
        PinkNoise = 6,
        WhiteNoise = 7
    }

    public sealed class MixerChannelConfig
    {
        public string Name = "CH";
        public bool Enabled = true;
        public bool Mute;
        public bool Solo;
        public bool PhaseInvert;
        public double GainDb;
        public double Pan;          // -1.0 (Full L) .. 0.0 (Center) .. +1.0 (Full R)
        public double DelayMs;      // 0 .. 50 ms
    }

    public sealed class MixerFxConfig
    {
        public bool RingModEnabled;
        public double RingModFreqHz = 220.0;
        public double RingModDepth = 0.65;

        public bool EqEnabled;
        public double LowShelfDb;
        public double MidPeakDb;
        public double HighShelfDb;

        public bool CrushEnabled;
        public int CrushBits = 8;
        public int DownsampleFactor = 4;
        public double SaturationDrive = 1.5;

        public bool EchoEnabled;
        public double EchoDelayMs = 85.0;
        public double EchoFeedback = 0.35;
        public double EchoMix = 0.30;

        public double MasterGainDb;
        public bool NormalizeMinus1Dbfs = true;
    }

    public sealed class MixerProcessResult
    {
        public double SampleRateHz;
        public double[] OutLeft = new double[0];
        public double[] OutRight = new double[0];
        public double[] PreMixMono = new double[0];
        public double[] SpecFreqHz = new double[0];
        public double[] PreSpecDb = new double[0];
        public double[] PostSpecDb = new double[0];
        public double PeakDbfs;
        public double RmsDbfs;
        public double CrestDb;
        public double StereoCorrelation;
        public int ActiveChannelCount;
        public bool Clipped;
        public string Summary = "";
    }

    public static class DigitalSignalMixer
    {
        public static double[] GenerateTestWave(MixerWaveShape shape, double freqHz, double freq2Hz,
            double amplitude, double fs, int length, int seed = 2026)
        {
            if (!(fs > 0.0)) fs = 48000.0;
            if (length < 64) length = 64;
            var y = new double[length];
            var rng = new Random(seed);
            double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;

            for (int n = 0; n < length; n++)
            {
                double t = n / fs;
                double val = 0.0;
                switch (shape)
                {
                    case MixerWaveShape.Sine:
                        val = Math.Sin(2.0 * Math.PI * freqHz * t);
                        break;
                    case MixerWaveShape.DualTone:
                        val = 0.55 * Math.Sin(2.0 * Math.PI * freqHz * t)
                            + 0.45 * Math.Sin(2.0 * Math.PI * freq2Hz * t);
                        break;
                    case MixerWaveShape.Square:
                        val = Math.Sin(2.0 * Math.PI * freqHz * t) >= 0.0 ? 1.0 : -1.0;
                        break;
                    case MixerWaveShape.Sawtooth:
                        {
                            double p = (freqHz * t) % 1.0;
                            if (p < 0.0) p += 1.0;
                            val = 2.0 * p - 1.0;
                            break;
                        }
                    case MixerWaveShape.Triangle:
                        {
                            double p = (freqHz * t) % 1.0;
                            if (p < 0.0) p += 1.0;
                            val = 1.0 - 4.0 * Math.Abs(p - 0.5);
                            break;
                        }
                    case MixerWaveShape.LogChirp:
                        {
                            double fStart = Math.Max(20.0, Math.Min(freqHz, freq2Hz));
                            double fEnd = Math.Max(fStart * 1.2, Math.Max(freqHz, freq2Hz));
                            double T = length / fs;
                            double k = Math.Log(fEnd / fStart);
                            double phase = 2.0 * Math.PI * fStart * T * (Math.Exp(k * t / T) - 1.0) / k;
                            val = Math.Sin(phase);
                            break;
                        }
                    case MixerWaveShape.PinkNoise:
                        {
                            double white = rng.NextDouble() * 2.0 - 1.0;
                            b0 = 0.99886 * b0 + white * 0.0555179;
                            b1 = 0.99332 * b1 + white * 0.0750759;
                            b2 = 0.96900 * b2 + white * 0.1538520;
                            b3 = 0.86650 * b3 + white * 0.3104856;
                            b4 = 0.55000 * b4 + white * 0.5329522;
                            b5 = -0.7616 * b5 - white * 0.0168980;
                            val = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.11;
                            b6 = white * 0.115926;
                            break;
                        }
                    case MixerWaveShape.WhiteNoise:
                        val = (rng.NextDouble() * 2.0 - 1.0) * 0.5;
                        break;
                }
                y[n] = amplitude * val;
            }
            return y;
        }

        public static MixerProcessResult ProcessMix(
            double[][] chLeft, double[][] chRight,
            MixerChannelConfig[] configs, MixerFxConfig fx, double fs)
        {
            if (!(fs > 0.0)) fs = 48000.0;
            if (chLeft == null || configs == null)
                throw new ArgumentNullException("chLeft");

            int chCount = Math.Min(chLeft.Length, configs.Length);
            int maxLen = 0;
            bool anySolo = false;
            for (int c = 0; c < chCount; c++)
            {
                if (configs[c] != null && configs[c].Enabled && !configs[c].Mute && configs[c].Solo)
                    anySolo = true;
                if (chLeft[c] != null && chLeft[c].Length > maxLen) maxLen = chLeft[c].Length;
                if (chRight != null && c < chRight.Length && chRight[c] != null && chRight[c].Length > maxLen)
                    maxLen = chRight[c].Length;
            }
            if (maxLen < 256) maxLen = 256;

            var preMono = new double[maxLen];
            var outL = new double[maxLen];
            var outR = new double[maxLen];
            int activeCount = 0;

            for (int c = 0; c < chCount; c++)
            {
                MixerChannelConfig cfg = configs[c];
                if (cfg == null || !cfg.Enabled || cfg.Mute) continue;
                if (anySolo && !cfg.Solo) continue;
                double[] srcL = chLeft[c];
                if (srcL == null || srcL.Length == 0) continue;
                double[] srcR = (chRight != null && c < chRight.Length && chRight[c] != null && chRight[c].Length > 0)
                    ? chRight[c] : srcL;

                activeCount++;
                double gain = Math.Pow(10.0, cfg.GainDb / 20.0) * (cfg.PhaseInvert ? -1.0 : 1.0);
                double pan = Math.Max(-1.0, Math.Min(1.0, cfg.Pan));
                // Constant-power pan law
                double angle = (pan + 1.0) * 0.25 * Math.PI;
                double gL = gain * Math.Cos(angle) * 1.41421356;
                double gR = gain * Math.Sin(angle) * 1.41421356;
                int dSamp = Math.Max(0, (int)Math.Round(Math.Max(0.0, cfg.DelayMs) * 0.001 * fs));

                for (int n = 0; n < maxLen; n++)
                {
                    int idx = n - dSamp;
                    if (idx < 0 || idx >= srcL.Length) continue;
                    double sl = srcL[idx];
                    double sr = idx < srcR.Length ? srcR[idx] : sl;
                    preMono[n] += 0.5 * (sl + sr) * gain;
                    outL[n] += sl * gL;
                    outR[n] += sr * gR;
                }
            }

            if (fx != null)
            {
                // 1) Ring Modulator / AM Multiplier
                if (fx.RingModEnabled && fx.RingModFreqHz > 0.0)
                {
                    double depth = Math.Max(0.0, Math.Min(1.0, fx.RingModDepth));
                    for (int n = 0; n < maxLen; n++)
                    {
                        double mod = (1.0 - depth) + depth * Math.Sin(2.0 * Math.PI * fx.RingModFreqHz * n / fs);
                        outL[n] *= mod;
                        outR[n] *= mod;
                    }
                }

                // 2) 3-Band Biquad EQ (Low Shelf 120 Hz, Mid Peak 1 kHz, High Shelf 6 kHz)
                if (fx.EqEnabled)
                {
                    if (Math.Abs(fx.LowShelfDb) > 0.05)
                    {
                        ApplyBiquad(outL, BiquadShelf(fs, 120.0, fx.LowShelfDb, false));
                        ApplyBiquad(outR, BiquadShelf(fs, 120.0, fx.LowShelfDb, false));
                    }
                    if (Math.Abs(fx.MidPeakDb) > 0.05)
                    {
                        ApplyBiquad(outL, BiquadPeak(fs, 1000.0, 1.0, fx.MidPeakDb));
                        ApplyBiquad(outR, BiquadPeak(fs, 1000.0, 1.0, fx.MidPeakDb));
                    }
                    if (Math.Abs(fx.HighShelfDb) > 0.05)
                    {
                        ApplyBiquad(outL, BiquadShelf(fs, 6000.0, fx.HighShelfDb, true));
                        ApplyBiquad(outR, BiquadShelf(fs, 6000.0, fx.HighShelfDb, true));
                    }
                }

                // 3) Bitcrusher / Downsampler / Soft-Clip Saturation
                if (fx.CrushEnabled)
                {
                    int bits = Math.Max(2, Math.Min(24, fx.CrushBits));
                    int dec = Math.Max(1, Math.Min(32, fx.DownsampleFactor));
                    double levels = Math.Pow(2.0, bits - 1);
                    double drive = Math.Max(0.2, Math.Min(10.0, fx.SaturationDrive));
                    double normTanh = Math.Tanh(drive);
                    double holdL = 0.0, holdR = 0.0;
                    for (int n = 0; n < maxLen; n++)
                    {
                        if (n % dec == 0)
                        {
                            double xl = Math.Tanh(outL[n] * drive) / normTanh;
                            double xr = Math.Tanh(outR[n] * drive) / normTanh;
                            holdL = Math.Round(xl * levels) / levels;
                            holdR = Math.Round(xr * levels) / levels;
                        }
                        outL[n] = holdL;
                        outR[n] = holdR;
                    }
                }

                // 4) Digital Feedback Echo / Delay
                if (fx.EchoEnabled && fx.EchoDelayMs >= 1.0)
                {
                    int dSamp = Math.Max(1, Math.Min(maxLen / 2, (int)Math.Round(fx.EchoDelayMs * 0.001 * fs)));
                    double fb = Math.Max(0.0, Math.Min(0.88, fx.EchoFeedback));
                    double wet = Math.Max(0.0, Math.Min(1.0, fx.EchoMix));
                    var dBufL = new double[maxLen];
                    var dBufR = new double[maxLen];
                    for (int n = 0; n < maxLen; n++)
                    {
                        double delayedL = n >= dSamp ? dBufL[n - dSamp] : 0.0;
                        double delayedR = n >= dSamp ? dBufR[n - dSamp] : 0.0;
                        dBufL[n] = outL[n] + fb * delayedL;
                        dBufR[n] = outR[n] + fb * delayedR;
                        outL[n] = outL[n] * (1.0 - 0.5 * wet) + delayedL * wet;
                        outR[n] = outR[n] * (1.0 - 0.5 * wet) + delayedR * wet;
                    }
                }

                // 5) Master Gain & Normalize/Soft-Limiter
                double mGain = Math.Pow(10.0, fx.MasterGainDb / 20.0);
                double peak = 0.0;
                for (int n = 0; n < maxLen; n++)
                {
                    outL[n] *= mGain;
                    outR[n] *= mGain;
                    double aL = Math.Abs(outL[n]);
                    double aR = Math.Abs(outR[n]);
                    if (aL > peak) peak = aL;
                    if (aR > peak) peak = aR;
                }
                if (fx.NormalizeMinus1Dbfs && peak > 1e-12)
                {
                    double target = 0.891250938; // -1.0 dBFS
                    double s = target / peak;
                    for (int n = 0; n < maxLen; n++) { outL[n] *= s; outR[n] *= s; }
                }
            }

            // Metrics & Pre/Post Spectra
            double peakOut = 0.0, sumSqL = 0.0, sumSqR = 0.0, sumLR = 0.0;
            bool clipped = false;
            for (int n = 0; n < maxLen; n++)
            {
                double l = outL[n], r = outR[n];
                if (Math.Abs(l) > 1.0 || Math.Abs(r) > 1.0) clipped = true;
                double a = Math.Max(Math.Abs(l), Math.Abs(r));
                if (a > peakOut) peakOut = a;
                sumSqL += l * l;
                sumSqR += r * r;
                sumLR += l * r;
            }
            double rms = Math.Sqrt(0.5 * (sumSqL + sumSqR) / maxLen);
            double peakDb = 20.0 * Math.Log10(Math.Max(1e-9, peakOut));
            double rmsDb = 20.0 * Math.Log10(Math.Max(1e-9, rms));
            double corr = (sumSqL > 1e-18 && sumSqR > 1e-18) ? (sumLR / Math.Sqrt(sumSqL * sumSqR)) : double.NaN;

            int nFft = 4096;
            while (nFft > maxLen && nFft > 256) nFft >>= 1;
            var postMono = new double[maxLen];
            for (int n = 0; n < maxLen; n++) postMono[n] = 0.5 * (outL[n] + outR[n]);

            double[] fHz, preDb, postDb;
            ComputeHannDbSpectrum(preMono, nFft, fs, out fHz, out preDb);
            ComputeHannDbSpectrum(postMono, nFft, fs, out _, out postDb);

            string summary = string.Format(CultureInfo.InvariantCulture,
                "Active Ch: {0} | Fs: {1:F0} Hz | N: {2} | Peak: {3:F2} dBFS | RMS: {4:F2} dBFS | Crest: {5:F2} dB | L/R Corr: {6:F3}{7}",
                activeCount, fs, maxLen, peakDb, rmsDb, peakDb - rmsDb, corr, clipped ? " [CLIPPED]" : "");

            return new MixerProcessResult
            {
                SampleRateHz = fs,
                OutLeft = outL,
                OutRight = outR,
                PreMixMono = preMono,
                SpecFreqHz = fHz,
                PreSpecDb = preDb,
                PostSpecDb = postDb,
                PeakDbfs = peakDb,
                RmsDbfs = rmsDb,
                CrestDb = peakDb - rmsDb,
                StereoCorrelation = corr,
                ActiveChannelCount = activeCount,
                Clipped = clipped,
                Summary = summary
            };
        }

        private static void ComputeHannDbSpectrum(double[] x, int nFft, double fs, out double[] freqHz, out double[] magDb)
        {
            var block = new double[nFft];
            double wSum = 0.0;
            for (int i = 0; i < nFft; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (nFft - 1));
                wSum += w;
                block[i] = (i < x.Length ? x[i] : 0.0) * w;
            }
            int bins = nFft / 2 + 1;
            var re = new double[bins];
            var im = new double[bins];
            FftEngine.RealForward(block, re, im);
            freqHz = new double[bins];
            magDb = new double[bins];
            double df = fs / nFft;
            double norm = Math.Max(1.0, wSum * 0.5);
            for (int k = 0; k < bins; k++)
            {
                freqHz[k] = k * df;
                double m = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / norm;
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-7, m));
            }
        }

        private struct BiquadCoeffs { public double b0, b1, b2, a1, a2; }

        private static BiquadCoeffs BiquadPeak(double fs, double f0, double q, double gainDb)
        {
            double a = Math.Pow(10.0, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * f0 / fs;
            double cosW = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * Math.Max(0.1, q));
            double b0 = 1.0 + alpha * a;
            double b1 = -2.0 * cosW;
            double b2 = 1.0 - alpha * a;
            double a0 = 1.0 + alpha / a;
            double a1 = -2.0 * cosW;
            double a2 = 1.0 - alpha / a;
            return new BiquadCoeffs { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };
        }

        private static BiquadCoeffs BiquadShelf(double fs, double f0, double gainDb, bool highShelf)
        {
            double a = Math.Pow(10.0, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * f0 / fs;
            double cosW = Math.Cos(w0);
            double sinW = Math.Sin(w0);
            double alpha = sinW * 0.5 * Math.Sqrt((a + 1.0 / a) * (1.0 / 0.9 - 1.0) + 2.0);
            double twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;
            double b0, b1, b2, a0, a1, a2;
            if (!highShelf)
            {
                b0 = a * ((a + 1.0) - (a - 1.0) * cosW + twoSqrtAAlpha);
                b1 = 2.0 * a * ((a - 1.0) - (a + 1.0) * cosW);
                b2 = a * ((a + 1.0) - (a - 1.0) * cosW - twoSqrtAAlpha);
                a0 = (a + 1.0) + (a - 1.0) * cosW + twoSqrtAAlpha;
                a1 = -2.0 * ((a - 1.0) + (a + 1.0) * cosW);
                a2 = (a + 1.0) + (a - 1.0) * cosW - twoSqrtAAlpha;
            }
            else
            {
                b0 = a * ((a + 1.0) + (a - 1.0) * cosW + twoSqrtAAlpha);
                b1 = -2.0 * a * ((a - 1.0) + (a + 1.0) * cosW);
                b2 = a * ((a + 1.0) + (a - 1.0) * cosW - twoSqrtAAlpha);
                a0 = (a + 1.0) - (a - 1.0) * cosW + twoSqrtAAlpha;
                a1 = 2.0 * ((a - 1.0) - (a + 1.0) * cosW);
                a2 = (a + 1.0) - (a - 1.0) * cosW - twoSqrtAAlpha;
            }
            return new BiquadCoeffs { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };
        }

        private static void ApplyBiquad(double[] x, BiquadCoeffs c)
        {
            double z1 = 0.0, z2 = 0.0;
            for (int n = 0; n < x.Length; n++)
            {
                double xn = x[n];
                double yn = c.b0 * xn + z1;
                z1 = c.b1 * xn - c.a1 * yn + z2;
                z2 = c.b2 * xn - c.a2 * yn;
                x[n] = yn;
            }
        }
    }
}
