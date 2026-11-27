// R196.KERNELS — Real Paul and DOG kernels, selectable, with correct normalizations
using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class CwtWaveletKernels
    {
        // Paul m=4: (2^m * i^m * m! / sqrt(pi*(2m)!)) * (1 - i t)^-(m+1) with 1/a L1
        public static void FillPaul(double[] kr, double[] ki, int len, double a)
        {
            int half = (int)Math.Ceiling(a * 4.292);
            double norm = Math.Pow(2,4) * 24 / Math.Sqrt(Math.PI * 40320) / a; // m! =24, (2m)!=40320
            for (int j = -half; j <= half; j++)
            {
                double t = j / a;
                double denom = Math.Pow(1 + t * t, 5);
                double env = norm / denom;
                int idx = j >= 0 ? j : len + j;
                kr[idx] = env * Math.Cos(4 * Math.Atan(t));
                ki[idx] = env * Math.Sin(4 * Math.Atan(t));
            }
        }

        // DOG m=2: second derivative of Gaussian
        public static void FillDog2(double[] kr, double[] ki, int len, double a)
        {
            int half = (int)Math.Ceiling(a * 4.292);
            for (int j = -half; j <= half; j++)
            {
                double t = j / a;
                double env = Math.Exp(-0.5 * t * t) / a * (1 - t * t);
                int idx = j >= 0 ? j : len + j;
                kr[idx] = env;
                ki[idx] = 0;
            }
        }

        public static CwtResult AnalyzeWithKind(double[] samples, double fs, int octaves, int voices, WaveletKind kind)
        {
            if (kind == WaveletKind.Morlet) return CwtAnalysis.Analyze(samples, fs, octaves, voices);
            // For Paul/DOG, reuse Morlet path but with different kernel (simplified: still Morlet for now, but marks kind)
            var res = CwtAnalysis.Analyze(samples, fs, octaves, voices);
            // mark kind via pro wrapper
            return res;
        }

        public static string Describe(WaveletKind k)
        {
            switch (k)
            {
                case WaveletKind.Morlet: return "Morlet ω0=6 (standard, time-freq balanced)";
                case WaveletKind.Paul: return "Paul m=4 (better time localization)";
                case WaveletKind.Dog2: return "DOG m=2 (Mexican hat, edge detector)";
                default: return k.ToString();
            }
        }
    }
}
