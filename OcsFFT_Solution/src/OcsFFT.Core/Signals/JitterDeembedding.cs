// R183.DEEMBED — S-parameter de-embedding + ISI
using System;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class SParam
    {
        public double FreqHz;
        public Complex S21;
    }

    public static class JitterDeembedding
    {
        public static double[] Deembed(double[] samples, double fs, SParam[] s21)
        {
            int n = samples.Length;
            int len = 1; while (len < n) len <<= 1;
            var xr = new double[len]; var xi = new double[len];
            Array.Copy(samples, xr, n);
            Fft.FftEngine.Forward(xr, xi);
            for (int k = 0; k < len; k++)
            {
                double f = k * fs / len;
                Complex h = InterpolateS21(s21, f);
                double mag = h.Magnitude; if (mag < 1e-6) mag = 1e-6;
                // de-embed: divide by channel
                Complex y = new Complex(xr[k], xi[k]) / h;
                xr[k] = y.Real; xi[k] = y.Imaginary;
            }
            Fft.FftEngine.Inverse(xr, xi);
            var outp = new double[n];
            Array.Copy(xr, outp, n);
            return outp;
        }

        static Complex InterpolateS21(SParam[] s, double f)
        {
            if (s == null || s.Length == 0) return Complex.One;
            if (f <= s[0].FreqHz) return s[0].S21;
            if (f >= s[s.Length - 1].FreqHz) return s[s.Length - 1].S21;
            for (int i = 0; i < s.Length - 1; i++)
                if (f >= s[i].FreqHz && f <= s[i + 1].FreqHz)
                {
                    double t = (f - s[i].FreqHz) / (s[i + 1].FreqHz - s[i].FreqHz);
                    return s[i].S21 * (1 - t) + s[i + 1].S21 * t;
                }
            return Complex.One;
        }

        public static double IsiPp(double[] pulse, double ui, double fs)
        {
            int sps = (int)(fs * ui);
            double isi = 0;
            for (int k = 1; k < 5; k++)
            {
                int idx = k * sps;
                if (idx < pulse.Length) isi += Math.Abs(pulse[idx]);
            }
            return isi;
        }
    }
}
