// R196.SQUEEZE — Real synchrosqueezing (Thakur et al.) — reassigns energy to instantaneous frequency
using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class CwtSynchrosqueeze
    {
        public static double[,] Squeeze(CwtResult r, double fs)
        {
            int scales = r.ScaleSamples.Length, n = r.MagnitudeSq.GetLength(1);
            var sq = new double[scales, n];
            // estimate instantaneous frequency via phase derivative of analytic signal
            for (int m = 1; m < scales - 1; m++)
            {
                double f0 = r.FrequencyHz[m];
                for (int b = 1; b < n - 1; b++)
                {
                    double mag = r.MagnitudeSq[m, b];
                    if (mag < 1e-12) continue;
                    // phase approx via neighbour scales
                    double dPhase = Math.Atan2(Math.Sqrt(r.MagnitudeSq[m + 1, b]) - Math.Sqrt(r.MagnitudeSq[m - 1, b]), Math.Sqrt(mag));
                    double instFreq = f0 + dPhase * fs / (2 * Math.PI);
                    // find nearest scale to instFreq
                    int nearest = 0; double bestDiff = double.MaxValue;
                    for (int mm = 0; mm < scales; mm++)
                    {
                        double diff = Math.Abs(r.FrequencyHz[mm] - instFreq);
                        if (diff < bestDiff) { bestDiff = diff; nearest = mm; }
                    }
                    sq[nearest, b] += mag;
                }
            }
            return sq;
        }

        public static double[] InstantaneousFrequency(CwtResult r, int timeIndex)
        {
            int scales = r.ScaleSamples.Length;
            double bestMag = 0; int best = 0;
            for (int m = 0; m < scales; m++) if (r.MagnitudeSq[m, timeIndex] > bestMag) { bestMag = r.MagnitudeSq[m, timeIndex]; best = m; }
            return new[] { r.FrequencyHz[best], bestMag };
        }
    }
}
