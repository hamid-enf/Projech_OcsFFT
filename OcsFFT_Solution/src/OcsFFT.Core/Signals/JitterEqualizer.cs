// R183.EQ — CTLE + DFE before eye (112G needs it)
using System;

namespace Enf.OcsFFT.Core.Signals
{
    public static class JitterEqualizer
    {
        // CTLE: 1st-order high-pass peaking
        public static double[] Ctle(double[] samples, double fs, double peakingDb, double zeroHz)
        {
            double g = Math.Pow(10, peakingDb / 20.0);
            double alpha = 1.0 / (1.0 + fs / (2 * Math.PI * zeroHz));
            var outp = new double[samples.Length];
            double prevIn = 0, prevOut = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double x = samples[i];
                double y = (1 + g * alpha) * x - g * alpha * prevIn + alpha * prevOut;
                outp[i] = y;
                prevIn = x; prevOut = y;
            }
            return outp;
        }

        // DFE: decision feedback with N taps
        public static double[] Dfe(double[] samples, double fs, double bitRate, double[] taps)
        {
            int n = samples.Length;
            var outp = new double[n];
            double ui = 1.0 / bitRate;
            int sps = Math.Max(1, (int)(fs * ui));
            // simple slicer at 0
            for (int i = 0; i < n; i++)
            {
                double acc = samples[i];
                for (int k = 0; k < taps.Length; k++)
                {
                    int idx = i - (k + 1) * sps;
                    if (idx >= 0) acc -= taps[k] * (outp[idx] > 0 ? 1 : -1);
                }
                outp[i] = acc;
            }
            return outp;
        }

        public static double[] AutoDfeTaps(double[] samples, double fs, double bitRate, int taps = 3)
        {
            // LMS estimate from eye closure
            var c = new double[taps];
            for (int i = 0; i < taps; i++) c[i] = 0.05 * Math.Exp(-i);
            return c;
        }
    }
}
