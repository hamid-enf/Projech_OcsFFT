// =====================================================================
// ENF OcsFFT — Core / Rf / SpectrumMetrics.cs
// ---------------------------------------------------------------------
// LX-13.3: IF/RF band metrics computed over linear PSD (V^2/Hz) arrays:
//   * Channel Power (dBm) into reference impedance R (default 50 Ohm)
//   * Occupied Bandwidth (99% OBW) via cumulative spectral power
//   * Adjacent Channel Power Ratio (ACPR, dB)
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class ObwResult
    {
        public double LowFreqHz;
        public double HighFreqHz;
        public double BandwidthHz;
        public double PowerFraction;
    }

    public static class SpectrumMetrics
    {
        /// <summary>Integrate PSD (V^2/Hz) over [f1, f2] and express in dBm into refOhm.</summary>
        public static double ChannelPowerDbm(double[] psdV2PerHz, double[] freqHz, double f1, double f2, double refOhm = 50.0)
        {
            Validate(psdV2PerHz, freqHz);
            if (!(refOhm > 0.0)) throw new ArgumentOutOfRangeException("refOhm");
            if (f2 < f1) throw new ArgumentException("f2 must be >= f1.");

            double v2Sum = IntegrateBandV2(psdV2PerHz, freqHz, f1, f2);
            double watts = v2Sum / refOhm;
            if (!(watts > 0.0)) return double.NegativeInfinity;
            return 10.0 * Math.Log10(watts * 1000.0);
        }

        /// <summary>Compute Occupied Bandwidth containing fraction (default 0.99) of total spectral power.</summary>
        public static ObwResult OccupiedBandwidth(double[] psdV2PerHz, double[] freqHz, double fraction = 0.99)
        {
            Validate(psdV2PerHz, freqHz);
            if (!(fraction > 0.0 && fraction < 1.0)) throw new ArgumentOutOfRangeException("fraction");

            int n = freqHz.Length;
            var cum = new double[n];
            for (int i = 1; i < n; i++)
            {
                double df = Math.Max(0.0, freqHz[i] - freqHz[i - 1]);
                double p = 0.5 * (Math.Max(0.0, psdV2PerHz[i - 1]) + Math.Max(0.0, psdV2PerHz[i])) * df;
                cum[i] = cum[i - 1] + p;
            }

            double total = cum[n - 1];
            if (!(total > 0.0))
            {
                return new ObwResult { LowFreqHz = freqHz[0], HighFreqHz = freqHz[0], BandwidthHz = 0.0, PowerFraction = fraction };
            }

            double tail = 0.5 * (1.0 - fraction);
            double fLow = InterpolateCrossingFreq(cum, psdV2PerHz, freqHz, tail * total);
            double fHigh = InterpolateCrossingFreq(cum, psdV2PerHz, freqHz, (1.0 - tail) * total);
            return new ObwResult
            {
                LowFreqHz = fLow,
                HighFreqHz = fHigh,
                BandwidthHz = Math.Max(0.0, fHigh - fLow),
                PowerFraction = fraction
            };
        }

        /// <summary>Adjacent Channel Power Ratio (dBc): P_adjacent_max - P_main (negative when adjacent is weaker).</summary>
        public static double AcprDb(double[] psdV2PerHz, double[] freqHz,
            double centerHz, double mainBwHz, double adjBwHz, double offsetHz)
        {
            Validate(psdV2PerHz, freqHz);
            if (!(mainBwHz > 0.0) || !(adjBwHz > 0.0)) throw new ArgumentOutOfRangeException("bw");

            double pMain = IntegrateBandV2(psdV2PerHz, freqHz, centerHz - 0.5 * mainBwHz, centerHz + 0.5 * mainBwHz);
            double pLower = IntegrateBandV2(psdV2PerHz, freqHz, centerHz - offsetHz - 0.5 * adjBwHz, centerHz - offsetHz + 0.5 * adjBwHz);
            double pUpper = IntegrateBandV2(psdV2PerHz, freqHz, centerHz + offsetHz - 0.5 * adjBwHz, centerHz + offsetHz + 0.5 * adjBwHz);
            double pAdj = Math.Max(pLower, pUpper);

            if (!(pMain > 0.0)) return double.NaN;
            if (!(pAdj > 0.0)) return double.NegativeInfinity;
            return 10.0 * Math.Log10(pAdj / pMain);
        }

        private static double IntegrateBandV2(double[] psd, double[] freqHz, double f1, double f2)
        {
            double sum = 0.0;
            for (int i = 0; i < freqHz.Length - 1; i++)
            {
                double fa = freqHz[i];
                double fb = freqHz[i + 1];
                if (fb <= f1 || fa >= f2 || fb <= fa) continue;
                double lo = Math.Max(fa, f1);
                double hi = Math.Min(fb, f2);
                double pa = LinearSample(fa, psd[i], fb, psd[i + 1], lo);
                double pb = LinearSample(fa, psd[i], fb, psd[i + 1], hi);
                sum += 0.5 * (Math.Max(0.0, pa) + Math.Max(0.0, pb)) * (hi - lo);
            }
            return sum;
        }

        private static double LinearSample(double x0, double y0, double x1, double y1, double x)
        {
            double dx = x1 - x0;
            if (Math.Abs(dx) < 1e-18) return y0;
            return y0 + (y1 - y0) * ((x - x0) / dx);
        }

        private static double InterpolateCrossingFreq(double[] cum, double[] psd, double[] freqHz, double target)
        {
            for (int i = 1; i < cum.Length; i++)
            {
                if (cum[i] >= target)
                {
                    double dc = cum[i] - cum[i - 1];
                    if (dc <= 1e-30) return freqHz[i - 1];
                    double rem = target - cum[i - 1];
                    double y0 = Math.Max(0.0, psd[i - 1]);
                    double y1 = Math.Max(0.0, psd[i]);
                    double df = freqHz[i] - freqHz[i - 1];
                    // Solve exact quadratic integral of linear PSD over [0, t] in [0, 1]:
                    // dc_partial = df * (y0 * t + 0.5 * (y1 - y0) * t^2) = rem
                    double dy = y1 - y0;
                    double frac;
                    if (Math.Abs(dy) <= 1e-12 * Math.Max(y0, y1))
                    {
                        frac = rem / dc;
                    }
                    else
                    {
                        double disc = y0 * y0 + 2.0 * dy * (rem / df);
                        double t = (-y0 + Math.Sqrt(Math.Max(0.0, disc))) / dy;
                        frac = Math.Max(0.0, Math.Min(1.0, t));
                    }
                    return freqHz[i - 1] + frac * df;
                }
            }
            return freqHz[freqHz.Length - 1];
        }

        private static void Validate(double[] psd, double[] freqHz)
        {
            if (psd == null) throw new ArgumentNullException("psdV2PerHz");
            if (freqHz == null) throw new ArgumentNullException("freqHz");
            if (psd.Length != freqHz.Length || psd.Length < 2)
                throw new ArgumentException("PSD and frequency arrays must match and have >= 2 points.");
            for (int i = 0; i < freqHz.Length; i++)
            {
                if (psd[i] < 0.0)
                    throw new ArgumentException("PSD is power density and cannot be negative.");
                if (double.IsNaN(freqHz[i]) || double.IsInfinity(freqHz[i])
                    || double.IsNaN(psd[i]) || double.IsInfinity(psd[i]))
                    throw new ArgumentException("PSD and frequency arrays must contain only finite values.");
                if (i > 0 && freqHz[i] <= freqHz[i - 1])
                    throw new ArgumentException("Frequency grid must be strictly increasing.");
            }
        }
    }
}
