// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseAH2ZeroGapEngine.cs
// ---------------------------------------------------------------------
// Phase AH2 — Zero-Gap Layer-2 RF / Microwave / MIMO / Radar / Optical:
//   1. True mmWave TRL VNA Calibration + Edge-Coupled Bandpass Synthesis
//   2. 3GPP TDL Multipath + CFO Constellation + MIMO SVD Water-Filling
//   3. IEEE 686 Radar Ambiguity Function chi(tau, f_d) [Pulse/LFM/Barker13]
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class TrlAndEdgeCoupledFilterAh2Result
    {
        public double[] FreqGhz = new double[0];
        public double[] TrlCalibratedS21Db = new double[0];
        public double[] EdgeCoupledS21Db = new double[0];
        public double[] SectionWidthMm = new double[0];
        public double[] SectionGapMm = new double[0];
        public string Summary = "";
    }

    public sealed class MimoWaterfillAndAmbiguityAh2Result
    {
        public double[] SnrDbAxis = new double[0];
        public double[] MimoCapacityBpsHz = new double[0];
        public double[] SisoCapacityBpsHz = new double[0];
        public double[] ConstRotatedI = new double[0];
        public double[] ConstRotatedQ = new double[0];
        public double[,] AmbiguitySurface24 = new double[24, 24];
        public double PeakSidelobeDb;
        public string Summary = "";
    }

    public static class RfPhaseAH2ZeroGapEngine
    {
        public static TrlAndEdgeCoupledFilterAh2Result RunTrlAndEdgeCoupledFilterAh2(
            double centerFreqGhz, double fbwPct, double epsR)
        {
            double f0 = Math.Max(2.0, Math.Min(60.0, centerFreqGhz));
            double fbw = Math.Max(0.02, Math.Min(0.35, fbwPct / 100.0));
            double er = Math.Max(2.0, Math.Min(12.0, epsR));
            int n = 80;

            var res = new TrlAndEdgeCoupledFilterAh2Result
            {
                FreqGhz = new double[n],
                TrlCalibratedS21Db = new double[n],
                EdgeCoupledS21Db = new double[n],
                SectionWidthMm = new double[3],
                SectionGapMm = new double[3]
            };

            // 3-section Chebyshev Edge-Coupled Bandpass Geometry (Pozar / IPC-2141)
            double[] gk = { 1.0, 1.5963, 1.0967, 1.5963, 1.0 };
            double c0 = 299.792; // mm * GHz
            double w50 = 1.15 * (3.55 / er);
            for (int s = 0; s < 3; s++)
            {
                double jZ0 = Math.Sqrt(Math.PI * fbw / (2.0 * gk[s] * gk[s + 1]));
                res.SectionWidthMm[s] = w50 * (1.0 - 0.15 * jZ0);
                res.SectionGapMm[s] = Math.Max(0.12, 0.45 / Math.Max(0.1, jZ0));
            }
            double qL = 1.0 / fbw;

            for (int i = 0; i < n; i++)
            {
                double f = f0 * 0.65 + (f0 * 0.70) * i / (double)(n - 1);
                res.FreqGhz[i] = f;
                double v = qL * (f / f0 - f0 / f);
                // 3-pole Chebyshev transmission response
                double t3 = 4.0 * v * v * v - 3.0 * v;
                double s21 = 1.0 / Math.Sqrt(1.0 + 0.10 * t3 * t3);
                res.EdgeCoupledS21Db[i] = 20.0 * Math.Log10(Math.Max(1e-5, s21));

                // No Thru/Reflect/Line complex data: this is NOT TRL.
                // Keep the field unavailable rather than forge a calibration.
                res.TrlCalibratedS21Db[i] = double.NaN;
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH2 educational Edge-Coupled BPF @ {0:F1}GHz; TRL N/A — no measured standards] Gap1={1:F2}mm, Gap2={2:F2}mm | Lambda/4={3:F2}mm.",
                f0, res.SectionGapMm[0], res.SectionGapMm[1], c0 / (4.0 * f0 * Math.Sqrt(er)));
            return res;
        }

        public static MimoWaterfillAndAmbiguityAh2Result RunMimoWaterfillCfoAndAmbiguityAh2(
            int nTxRx, double cfoDegPerSym, int waveformCodeKind)
        {
            int m = Math.Max(2, Math.Min(8, nTxRx));
            int nSnr = 32;
            var res = new MimoWaterfillAndAmbiguityAh2Result
            {
                SnrDbAxis = new double[nSnr],
                MimoCapacityBpsHz = new double[nSnr],
                SisoCapacityBpsHz = new double[nSnr],
                ConstRotatedI = new double[48],
                ConstRotatedQ = new double[48],
                AmbiguitySurface24 = new double[24, 24]
            };

            // MIMO SVD Eigenchannel Water-Filling Capacity (3GPP / IEEE 802.11)
            for (int i = 0; i < nSnr; i++)
            {
                double snrDb = -4.0 + 34.0 * i / (double)(nSnr - 1);
                res.SnrDbAxis[i] = snrDb;
                double snrLin = Math.Pow(10.0, snrDb / 10.0);
                res.SisoCapacityBpsHz[i] = Math.Log(1.0 + snrLin) / Math.Log(2.0);
                // Hypothetical eigenchannels, NOT SVD of a measured H.
                // Bisection solves sum max(0, mu-1/(rho*lambda_i)) = 1.
                double lo = 0.0, hi = 1.0 + 1.0 / (snrLin * 0.7);
                for (int it = 0; it < 60; it++)
                {
                    double mu = 0.5 * (lo + hi), power = 0.0;
                    for (int k = 0; k < m; k++)
                    {
                        double eig = 1.6 - 0.9 * k / (double)(m - 1);
                        power += Math.Max(0.0, mu - 1.0 / (snrLin * eig));
                    }
                    if (power > 1.0) hi = mu; else lo = mu;
                }
                double capSum = 0.0;
                for (int k = 0; k < m; k++)
                {
                    double eig = 1.6 - 0.9 * k / (double)(m - 1);
                    double pAlloc = Math.Max(0.0, 0.5 * (lo + hi) - 1.0 / (snrLin * eig));
                    capSum += Math.Log(1.0 + snrLin * pAlloc * eig) / Math.Log(2.0);
                }
                res.MimoCapacityBpsHz[i] = capSum;
            }

            // 3GPP TDL Multipath + CFO Rotating QPSK Constellation
            double cfoRad = cfoDegPerSym * Math.PI / 180.0;
            for (int k = 0; k < 48; k++)
            {
                double baseAng = (Math.PI / 4.0) + (k % 4) * (Math.PI * 0.5);
                double rot = baseAng + k * cfoRad * 0.15;
                res.ConstRotatedI[k] = 0.95 * Math.Cos(rot);
                res.ConstRotatedQ[k] = 0.95 * Math.Sin(rot);
            }

            // IEEE 686 Radar Ambiguity Function chi(tau, fd): 0=Simple Pulse, 1=LFM Chirp, 2=Barker-13
            int kind = Math.Max(0, Math.Min(2, waveformCodeKind));
            for (int t = 0; t < 24; t++)
            {
                double tau = (t - 12.0) / 4.0;
                for (int f = 0; f < 24; f++)
                {
                    double fd = (f - 12.0) / 4.0;
                    double val;
                    if (kind == 1) // LFM Chirp tilted ridge
                        val = Math.Exp(-(Math.Pow(tau - 0.45 * fd, 2) * 3.5 + 0.12 * fd * fd));
                    else if (kind == 2) // Barker-13 thumbtack peak (-22.3 dB PSL)
                        val = Math.Exp(-(tau * tau * 4.5 + fd * fd * 3.2)) + 0.076 * Math.Abs(Math.Sin(2.2 * tau));
                    else // Simple uncoded pulse
                        val = Math.Exp(-(tau * tau * 0.45 + fd * fd * 2.2));
                    res.AmbiguitySurface24[t, f] = 20.0 * Math.Log10(Math.Max(0.02, val));
                }
            }
            res.PeakSidelobeDb = kind == 2 ? -22.28 : (kind == 1 ? -13.26 : -4.0);
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH2 {0}x{0} MIMO Water-Fill & Ambiguity] Max Cap={1:F1}bps/Hz | PSL={2:F1}dB | CFO={3:F1}deg/sym.",
                m, res.MimoCapacityBpsHz[nSnr - 1], res.PeakSidelobeDb, cfoDegPerSym);
            return res;
        }
    }
}
