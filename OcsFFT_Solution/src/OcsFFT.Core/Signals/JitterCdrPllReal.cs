// R183.CDR.REAL — True 2nd-order PLL with JTF/JTOL for market compliance
using System;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class PllState
    {
        public double VcoPhase;
        public double VcoFreq;
        public double LoopFilter;
    }

    public static class JitterCdrPllReal
    {
        // 2nd-order PLL: phase detector -> loop filter (proportional + integral) -> VCO
        public static double[] TrackEdges(double[] edgeTimes, double nominalUi, double bwHz = 0.01, double damping = 0.707, double dt = 1e-9)
        {
            int n = edgeTimes.Length;
            var recovered = new double[n];
            double wn = 2 * Math.PI * bwHz;
            double kp = 2 * damping * wn;
            double ki = wn * wn;
            double vcoPhase = 0, vcoFreq = 1.0 / nominalUi;
            double integrator = 0;
            for (int i = 0; i < n; i++)
            {
                double expected = Math.Round(edgeTimes[i] / nominalUi) * nominalUi;
                double err = edgeTimes[i] - expected - vcoPhase;
                integrator += ki * err * dt;
                vcoFreq += kp * err + integrator;
                vcoPhase += vcoFreq * dt;
                recovered[i] = expected + vcoPhase;
            }
            return recovered;
        }

        public static double[] JitterTransfer(double[] jitterFreqHz, double bwHz, double damping = 0.707)
        {
            var jtf = new double[jitterFreqHz.Length];
            double wn = 2 * Math.PI * bwHz;
            for (int i = 0; i < jitterFreqHz.Length; i++)
            {
                double w = 2 * Math.PI * jitterFreqHz[i];
                double num = 2 * damping * wn * w;
                double den = Math.Sqrt(Math.Pow(wn * wn - w * w, 2) + Math.Pow(2 * damping * wn * w, 2));
                jtf[i] = den > 0 ? num / den : 0;
            }
            return jtf;
        }

        public static double[] JitterTolerance(double[] freqHz, double bwHz, double eyeWidthUi)
        {
            var tol = new double[freqHz.Length];
            for (int i = 0; i < freqHz.Length; i++)
            {
                double w = 2 * Math.PI * freqHz[i];
                tol[i] = eyeWidthUi * Math.Sqrt(1 + Math.Pow(w / (2 * Math.PI * bwHz), 2));
            }
            return tol;
        }
    }
}
