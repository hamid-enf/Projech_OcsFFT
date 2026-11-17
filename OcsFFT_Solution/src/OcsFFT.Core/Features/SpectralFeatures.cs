// =====================================================================
// ENF OcsFFT — Core / Features / SpectralFeatures.cs
// ---------------------------------------------------------------------
// LX-02 §2.2: One-sided PSD spectral features reusing the repo's own
// FftEngine + WindowFunctions (never duplicating FFT math).
// =====================================================================

using System;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Features
{
    internal static class SpectralFeatures
    {
        internal static void Compute(double[] x, int n, double fs, FeatureOptions opt, FeatureSet f)
        {
            if (n < 128 || !(fs > 0.0) || double.IsInfinity(fs))
            {
                AddInvalidAll(f);
                return;
            }

            int fftN = opt != null && opt.FftSize > 0 ? opt.FftSize : 0;
            if (fftN <= 0)
            {
                // Largest power of two <= n (min 128) so zero-padding does not
                // distort spectral flatness / rolloff unless caller explicitly asks.
                fftN = 128;
                while ((fftN << 1) <= n)
                {
                    fftN <<= 1;
                }
            }
            else
            {
                fftN = FftEngine.NextPowerOfTwo(Math.Max(128, fftN));
            }

            WindowKind wKind = opt != null ? opt.Window : WindowKind.Hann;
            var ones = new double[fftN];
            for (int i = 0; i < fftN; i++) ones[i] = 1.0;
            double[] winWeights = WindowFunctions.Apply(wKind, ones);
            double sumWSq = 0.0;
            for (int i = 0; i < fftN; i++) sumWSq += winWeights[i] * winWeights[i];
            if (sumWSq <= 0.0) sumWSq = fftN;

            int half = fftN / 2;
            int bins = half + 1;
            var psd = new double[bins];
            var freq = new double[bins];
            double df = fs / fftN;
            for (int k = 0; k < bins; k++) freq[k] = k * df;

            var block = new double[fftN];
            var re = new double[bins];
            var im = new double[bins];
            int hop = Math.Max(1, fftN / 2);
            int numSegments = n <= fftN ? 1 : ((n - fftN) / hop + 1);
            bool includeTail = n > fftN && ((numSegments - 1) * hop + fftN < n);
            int totalSegs = includeTail ? numSegments + 1 : numSegments;

            for (int seg = 0; seg < totalSegs; seg++)
            {
                int offset = (includeTail && seg == totalSegs - 1) ? (n - fftN) : (seg * hop);
                int copyLen = Math.Min(n - offset, fftN);
                Array.Clear(block, 0, fftN);
                double mean = 0.0;
                for (int i = 0; i < copyLen; i++) mean += x[offset + i];
                mean /= Math.Max(1, copyLen);
                for (int i = 0; i < copyLen; i++) block[i] = x[offset + i] - mean;

                double[] windowed = WindowFunctions.Apply(wKind, block);
                FftEngine.RealForward(windowed, re, im);

                for (int k = 0; k < bins; k++)
                {
                    double magSq = re[k] * re[k] + im[k] * im[k];
                    double twoSided = (k == 0 || k == half) ? 1.0 : 2.0;
                    psd[k] += twoSided * magSq / (fs * sumWSq);
                }
            }

            double totalPower = 0.0;
            for (int k = 0; k < bins; k++)
            {
                psd[k] /= totalSegs;
                if (k > 0) totalPower += psd[k];
            }

            if (totalPower <= 1e-36)
            {
                AddInvalidAll(f);
                return;
            }

            // Exclude DC bin (k = 0) for centroid/spread/rolloff/entropy/flatness
            int acBins = bins - 1;
            double sumFP = 0.0;
            double sumLogP = 0.0;
            int peakIdx = 1;
            double peakVal = psd[1];
            for (int k = 1; k < bins; k++)
            {
                double p = psd[k];
                sumFP += freq[k] * p;
                sumLogP += Math.Log(Math.Max(p, 1e-300));
                if (p > peakVal)
                {
                    peakVal = p;
                    peakIdx = k;
                }
            }

            double centroid = sumFP / totalPower;
            double varF = 0.0;
            for (int k = 1; k < bins; k++)
            {
                double d = freq[k] - centroid;
                varF += d * d * psd[k];
            }
            double spread = Math.Sqrt(varF / totalPower);

            double arithMean = totalPower / acBins;
            double geomMean = Math.Exp(sumLogP / acBins);
            double flatness = arithMean > 0.0 ? Math.Min(1.0, Math.Max(0.0, geomMean / arithMean)) : double.NaN;

            double target85 = 0.85 * totalPower;
            double cum = 0.0;
            double rolloff = freq[bins - 1];
            for (int k = 1; k < bins; k++)
            {
                cum += psd[k];
                if (cum >= target85)
                {
                    rolloff = freq[k];
                    break;
                }
            }

            // Normalized spectral entropy (bits)
            double specEntropy = 0.0;
            double invLog2 = 1.0 / Math.Log(2.0);
            for (int k = 1; k < bins; k++)
            {
                double prob = psd[k] / totalPower;
                if (prob > 1e-30)
                {
                    specEntropy -= prob * Math.Log(prob) * invLog2;
                }
            }

            // Spectral kurtosis across AC bins
            double meanP = arithMean;
            double pm2 = 0.0;
            double pm4 = 0.0;
            for (int k = 1; k < bins; k++)
            {
                double d = psd[k] - meanP;
                double d2 = d * d;
                pm2 += d2;
                pm4 += d2 * d2;
            }
            pm2 /= acBins;
            pm4 /= acBins;
            double specKurt = pm2 > 1e-36 ? (pm4 / (pm2 * pm2)) - 3.0 : double.NaN;

            // Dominant frequency with parabolic interpolation
            double domFreq = freq[peakIdx];
            if (peakIdx > 1 && peakIdx < bins - 1)
            {
                double yL = Math.Log(Math.Max(psd[peakIdx - 1], 1e-300));
                double yC = Math.Log(Math.Max(psd[peakIdx], 1e-300));
                double yR = Math.Log(Math.Max(psd[peakIdx + 1], 1e-300));
                double denom = yL - 2.0 * yC + yR;
                if (Math.Abs(denom) > 1e-12)
                {
                    double delta = 0.5 * (yL - yR) / denom;
                    if (delta >= -0.5 && delta <= 0.5)
                    {
                        domFreq = (peakIdx + delta) * df;
                    }
                }
            }

            // Median noise floor (dB relative to 1 unit^2/Hz)
            var sortedPsd = new double[acBins];
            Array.Copy(psd, 1, sortedPsd, 0, acBins);
            Array.Sort(sortedPsd);
            double medPsd = TimeDomainFeatures.PercentileSorted(sortedPsd, 0.5);
            double noiseFloorDb = 10.0 * Math.Log10(Math.Max(medPsd, 1e-30));

            f.Add("spectral_centroid", "Hz", centroid);
            f.Add("spectral_spread", "Hz", spread);
            f.Add("spectral_flatness", "", flatness);
            f.Add("spectral_rolloff_85", "Hz", rolloff);
            f.Add("spectral_entropy", "bits", specEntropy);
            f.Add("spectral_kurtosis", "", specKurt);
            f.Add("dominant_freq", "Hz", domFreq);

            if (n >= 256) f.Add("noise_floor_db", "dB/Hz", noiseFloorDb);
            else f.AddInvalid("noise_floor_db", "dB/Hz");

            // Harmonic THD (%) when n >= 1024 and dominant peak is clear
            if (n >= 1024 && peakIdx >= 2)
            {
                double fundPower = BandPower(psd, peakIdx, 2);
                if (fundPower > 0.0)
                {
                    double harmPower = 0.0;
                    for (int h = 2; h <= 7; h++)
                    {
                        int hBin = peakIdx * h;
                        if (hBin >= bins - 1) break;
                        harmPower += BandPower(psd, hBin, 2);
                    }
                    f.Add("thd_pct", "%", 100.0 * Math.Sqrt(harmPower / fundPower));
                }
                else
                {
                    f.AddInvalid("thd_pct", "%");
                }
            }
            else
            {
                f.AddInvalid("thd_pct", "%");
            }
        }

        private static double BandPower(double[] psd, int center, int radius)
        {
            int lo = Math.Max(1, center - radius);
            int hi = Math.Min(psd.Length - 1, center + radius);
            double sum = 0.0;
            for (int k = lo; k <= hi; k++) sum += psd[k];
            return sum;
        }

        private static void AddInvalidAll(FeatureSet f)
        {
            f.AddInvalid("spectral_centroid", "Hz");
            f.AddInvalid("spectral_spread", "Hz");
            f.AddInvalid("spectral_flatness", "");
            f.AddInvalid("spectral_rolloff_85", "Hz");
            f.AddInvalid("spectral_entropy", "bits");
            f.AddInvalid("spectral_kurtosis", "");
            f.AddInvalid("dominant_freq", "Hz");
            f.AddInvalid("noise_floor_db", "dB/Hz");
            f.AddInvalid("thd_pct", "%");
        }
    }
}
