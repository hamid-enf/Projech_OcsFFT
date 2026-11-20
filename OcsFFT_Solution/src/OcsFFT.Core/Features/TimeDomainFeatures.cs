// =====================================================================
// ENF OcsFFT — Core / Features / TimeDomainFeatures.cs
// ---------------------------------------------------------------------
// LX-02 §2.1: Deterministic time-domain descriptors with documented
// minimum sample counts and numeric guards.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Features
{
    internal static class TimeDomainFeatures
    {
        internal static void Compute(double[] x, int n, double fs, string unit, FeatureOptions opt, FeatureSet f)
        {
            string u = unit ?? "";
            string uSq = u.Length == 0 ? "" : u + "\u00b2";

            if (n < 4)
            {
                AddInvalidAll(f, u, uSq);
                return;
            }

            double sum = 0.0;
            double sumSq = 0.0;
            double sumAbs = 0.0;
            double min = x[0];
            double max = x[0];
            for (int i = 0; i < n; i++)
            {
                double v = x[i];
                sum += v;
                sumSq += v * v;
                sumAbs += Math.Abs(v);
                if (v < min) min = v;
                if (v > max) max = v;
            }

            double mu = sum / n;
            double rms = Math.Sqrt(sumSq / n);
            double peak = Math.Max(Math.Abs(min), Math.Abs(max));
            double p2p = max - min;
            double meanAbs = sumAbs / n;

            // Second pass for central moments (numerical stability)
            double ss = 0.0;
            double m3Sum = 0.0;
            double m4Sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = x[i] - mu;
                double d2 = d * d;
                ss += d2;
                m3Sum += d2 * d;
                m4Sum += d2 * d2;
            }
            double varianceSample = ss / (n - 1);
            double std = Math.Sqrt(varianceSample);
            double m2 = ss / n;
            double m3 = m3Sum / n;
            double m4 = m4Sum / n;

            f.Add("mean", u, mu);
            f.Add("std", u, std);
            f.Add("rms", u, rms);
            f.Add("peak", u, peak);
            f.Add("p2p", u, p2p);

            if (rms > 0.0) f.Add("crest", "", peak / rms);
            else f.AddInvalid("crest", "");

            if (meanAbs > 0.0) f.Add("form_factor", "", rms / meanAbs);
            else f.AddInvalid("form_factor", "");

            if (n >= 8 && m2 > 1e-30)
            {
                f.Add("skewness", "", m3 / Math.Pow(m2, 1.5));
                f.Add("kurtosis_excess", "", (m4 / (m2 * m2)) - 3.0);
            }
            else
            {
                f.AddInvalid("skewness", "");
                f.AddInvalid("kurtosis_excess", "");
            }

            // Sorted copy for percentiles & MAD
            var sorted = new double[n];
            Array.Copy(x, sorted, n);
            Array.Sort(sorted);

            double p50 = PercentileSorted(sorted, 0.50);
            if (n >= 8)
            {
                var dev = new double[n];
                for (int i = 0; i < n; i++)
                {
                    dev[i] = Math.Abs(sorted[i] - p50);
                }
                Array.Sort(dev);
                f.Add("mad", u, PercentileSorted(dev, 0.50));
            }
            else
            {
                f.AddInvalid("mad", u);
            }

            if (n >= 20)
            {
                f.Add("p01", u, PercentileSorted(sorted, 0.01));
                f.Add("p05", u, PercentileSorted(sorted, 0.05));
                f.Add("p50", u, p50);
                f.Add("p95", u, PercentileSorted(sorted, 0.95));
                f.Add("p99", u, PercentileSorted(sorted, 0.99));
            }
            else
            {
                f.AddInvalid("p01", u);
                f.AddInvalid("p05", u);
                f.AddInvalid("p50", u);
                f.AddInvalid("p95", u);
                f.AddInvalid("p99", u);
            }

            // ZCR with hysteresis band around zero (relative to p2p)
            double hystRel = opt != null ? opt.ZcHysteresisRel : 0.05;
            if (double.IsNaN(hystRel) || hystRel < 0.0) hystRel = 0.0;
            double hyst = 0.5 * hystRel * p2p;
            int zc = 0;
            int state = 0;
            for (int i = 0; i < n; i++)
            {
                double v = x[i];
                if (state == 0)
                {
                    if (v > hyst) state = 1;
                    else if (v < -hyst) state = -1;
                }
                else if (state > 0)
                {
                    if (v < -hyst)
                    {
                        zc++;
                        state = -1;
                    }
                }
                else
                {
                    if (v > hyst)
                    {
                        zc++;
                        state = 1;
                    }
                }
            }
            if (fs > 0.0)
            {
                double durationSec = (n - 1) / fs;
                f.Add("zcr", "Hz", durationSec > 0.0 ? zc / durationSec : 0.0);
            }
            else
            {
                f.Add("zcr", "1/sample", (double)zc / (n - 1));
            }

            // Hjorth parameters (activity, mobility, complexity)
            if (n >= 8)
            {
                f.Add("hjorth_activity", uSq, varianceSample);
            }
            else
            {
                f.AddInvalid("hjorth_activity", uSq);
            }

            if (n >= 12 && varianceSample > 1e-30)
            {
                var dx = new double[n - 1];
                for (int i = 0; i < n - 1; i++)
                {
                    dx[i] = x[i + 1] - x[i];
                }
                double varDx = SampleVariance(dx, n - 1);
                double mobX = Math.Sqrt(varDx / varianceSample);
                double scaleFs = fs > 0.0 ? fs : 1.0;
                f.Add("hjorth_mobility", fs > 0.0 ? "rad/s" : "rad/sample", mobX * scaleFs);

                if (varDx > 1e-30)
                {
                    var ddx = new double[n - 2];
                    for (int i = 0; i < n - 2; i++)
                    {
                        ddx[i] = dx[i + 1] - dx[i];
                    }
                    double varDdx = SampleVariance(ddx, n - 2);
                    double mobDx = Math.Sqrt(varDdx / varDx);
                    f.Add("hjorth_complexity", "", mobDx / mobX);
                }
                else
                {
                    f.AddInvalid("hjorth_complexity", "");
                }
            }
            else
            {
                f.AddInvalid("hjorth_mobility", fs > 0.0 ? "rad/s" : "rad/sample");
                f.AddInvalid("hjorth_complexity", "");
            }

            // Shannon entropy using Freedman-Diaconis rule (N >= 30)
            if (n >= 30)
            {
                double q25 = PercentileSorted(sorted, 0.25);
                double q75 = PercentileSorted(sorted, 0.75);
                double iqr = q75 - q25;
                int bins = opt != null && opt.HistBins > 0 ? opt.HistBins : 0;
                if (bins <= 0)
                {
                    if (p2p <= 0.0)
                    {
                        bins = 1;
                    }
                    else if (iqr > 1e-30)
                    {
                        double h = 2.0 * iqr * Math.Pow(n, -1.0 / 3.0);
                        bins = h > 0.0 ? (int)Math.Ceiling(p2p / h) : (int)Math.Ceiling(Math.Sqrt(n));
                    }
                    else
                    {
                        bins = (int)Math.Ceiling(Math.Sqrt(n));
                    }
                    if (bins < 1) bins = 1;
                    if (bins > 256) bins = 256;
                }

                if (bins == 1 || p2p <= 0.0)
                {
                    f.Add("shannon_entropy", "bits", 0.0);
                }
                else
                {
                    var counts = new int[bins];
                    double invSpan = bins / p2p;
                    for (int i = 0; i < n; i++)
                    {
                        int b = (int)((x[i] - min) * invSpan);
                        if (b < 0) b = 0;
                        if (b >= bins) b = bins - 1;
                        counts[b]++;
                    }
                    double ent = 0.0;
                    double invN = 1.0 / n;
                    double invLog2 = 1.0 / Math.Log(2.0);
                    for (int b = 0; b < bins; b++)
                    {
                        if (counts[b] > 0)
                        {
                            double p = counts[b] * invN;
                            ent -= p * Math.Log(p) * invLog2;
                        }
                    }
                    f.Add("shannon_entropy", "bits", ent);
                }
            }
            else
            {
                f.AddInvalid("shannon_entropy", "bits");
            }

            // Autocorrelation first period peak >= 0.5 * r[0] (N >= 50)
            if (n >= 50 && fs > 0.0)
            {
                double periodSec = EstimateAutocorrPeriod(x, n, fs);
                if (!double.IsNaN(periodSec))
                {
                    f.Add("autocorr_period", "s", periodSec);
                }
                else
                {
                    f.AddInvalid("autocorr_period", "s");
                }
            }
            else
            {
                f.AddInvalid("autocorr_period", "s");
            }
        }

        private static double EstimateAutocorrPeriod(double[] x, int n, double fs)
        {
            double mean = 0.0;
            for (int i = 0; i < n; i++) mean += x[i];
            mean /= n;

            double r0 = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = x[i] - mean;
                r0 += d * d;
            }
            if (r0 <= 1e-30) return double.NaN;

            int maxLag = n / 2;
            if (maxLag < 4) return double.NaN;

            // Wiener-Khinchin O(N log N) autocorrelation via FftEngine
            int fftN = 1;
            while (fftN < 2 * n) fftN <<= 1;
            var bufRe = new double[fftN];
            var bufIm = new double[fftN];
            for (int i = 0; i < n; i++) bufRe[i] = x[i] - mean;
            FftEngine.Forward(bufRe, bufIm);
            for (int k = 0; k < fftN; k++)
            {
                bufRe[k] = bufRe[k] * bufRe[k] + bufIm[k] * bufIm[k];
                bufIm[k] = 0.0;
            }
            FftEngine.Inverse(bufRe, bufIm);

            var r = new double[maxLag];
            r[0] = 1.0;
            for (int k = 1; k < maxLag; k++)
            {
                r[k] = bufRe[k] / r0;
            }

            // Wait until normalized autocorr drops below 0.5 (leaving main lobe)
            int start = 1;
            while (start < maxLag && r[start] > 0.5)
            {
                start++;
            }
            if (start >= maxLag - 1) return double.NaN;

            // First local maximum after start with height >= 0.5
            for (int k = Math.Max(start, 2); k < maxLag - 1; k++)
            {
                if (r[k] >= 0.5 && r[k] >= r[k - 1] && r[k] >= r[k + 1])
                {
                    double denom = 2.0 * (r[k - 1] - 2.0 * r[k] + r[k + 1]);
                    double frac = Math.Abs(denom) > 1e-12 ? (r[k - 1] - r[k + 1]) / denom : 0.0;
                    if (frac < -0.5) frac = -0.5;
                    if (frac > 0.5) frac = 0.5;
                    return (k + frac) / fs;
                }
            }
            return double.NaN;
        }

        private static double SampleVariance(double[] a, int n)
        {
            if (n < 2) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < n; i++) sum += a[i];
            double mu = sum / n;
            double ss = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = a[i] - mu;
                ss += d * d;
            }
            return ss / (n - 1);
        }

        internal static double PercentileSorted(double[] sorted, double p)
        {
            int n = sorted.Length;
            if (n == 0) return double.NaN;
            if (n == 1) return sorted[0];
            double idx = p * (n - 1);
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            if (lo < 0) lo = 0;
            if (hi >= n) hi = n - 1;
            double frac = idx - lo;
            return sorted[lo] + frac * (sorted[hi] - sorted[lo]);
        }

        private static void AddInvalidAll(FeatureSet f, string u, string uSq)
        {
            string[] names =
            {
                "mean", "std", "rms", "peak", "p2p", "crest", "form_factor",
                "skewness", "kurtosis_excess", "mad", "p01", "p05", "p50", "p95", "p99",
                "zcr", "hjorth_activity", "hjorth_mobility", "hjorth_complexity",
                "shannon_entropy", "autocorr_period"
            };
            string[] units =
            {
                u, u, u, u, u, "", "",
                "", "", u, u, u, u, u, u,
                "Hz", uSq, "rad/s", "",
                "bits", "s"
            };
            for (int i = 0; i < names.Length; i++)
            {
                f.AddInvalid(names[i], units[i]);
            }
        }
    }
}
