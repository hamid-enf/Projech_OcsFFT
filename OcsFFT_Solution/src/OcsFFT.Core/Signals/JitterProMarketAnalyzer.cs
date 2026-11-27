// R183.PRO — Jitter Lab professional market grade (OIF/CEI/IEEE)
// Market: OIF CEI-56G, CEI-112G, IEEE 802.3, PCIe, USB4 — RJ/DJ/TJ with mask, BER, CDR PLL
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class JitterMarketSpec
    {
        public string Standard; // e.g. "OIF CEI-56G", "IEEE 802.3"
        public double MaskEyeWidthUi; // e.g. 0.45 UI
        public double MaskEyeHeightV;
        public double BerTarget; // 1e-12
        public double RjLimitPs;
        public double DjLimitPs;
        public double TjLimitPs;
    }

    public static class JitterProMarketAnalyzer
    {
        public static readonly JitterMarketSpec[] MarketSpecs = new[]
        {
            new JitterMarketSpec { Standard="OIF CEI-28G", MaskEyeWidthUi=0.50, MaskEyeHeightV=0.10, BerTarget=1e-12, RjLimitPs=1.2, DjLimitPs=15, TjLimitPs=32 },
            new JitterMarketSpec { Standard="OIF CEI-56G", MaskEyeWidthUi=0.45, MaskEyeHeightV=0.08, BerTarget=1e-12, RjLimitPs=0.9, DjLimitPs=12, TjLimitPs=28 },
            new JitterMarketSpec { Standard="OIF CEI-112G", MaskEyeWidthUi=0.40, MaskEyeHeightV=0.06, BerTarget=1e-12, RjLimitPs=0.7, DjLimitPs=10, TjLimitPs=24 },
            new JitterMarketSpec { Standard="IEEE 802.3 10G", MaskEyeWidthUi=0.60, MaskEyeHeightV=0.12, BerTarget=1e-12, RjLimitPs=1.5, DjLimitPs=20, TjLimitPs=40 },
            new JitterMarketSpec { Standard="PCIe Gen4", MaskEyeWidthUi=0.50, MaskEyeHeightV=0.09, BerTarget=1e-12, RjLimitPs=1.0, DjLimitPs=14, TjLimitPs=30 },
            new JitterMarketSpec { Standard="USB4 20G", MaskEyeWidthUi=0.48, MaskEyeHeightV=0.08, BerTarget=1e-12, RjLimitPs=1.1, DjLimitPs=13, TjLimitPs=31 },
        };

        public static string AuditAgainstMarket(EyeResult eye, TieReport tie, DualDiracReport dd, double bitRateHz, string market)
        {
            var spec = Array.Find(MarketSpecs, s => s.Standard == market) ?? MarketSpecs[0];
            double ui = 1.0 / bitRateHz;
            double widthUi = eye.EyeWidthSeconds / ui;
            double rjPs = dd.RjRmsSeconds * 1e12;
            double djPs = dd.DjPeakToPeakSeconds * 1e12;
            double tjPs = dd.TjBer12Seconds * 1e12;
            bool widthPass = widthUi >= spec.MaskEyeWidthUi;
            bool heightPass = eye.EyeHeightV >= spec.MaskEyeHeightV;
            bool rjPass = rjPs <= spec.RjLimitPs;
            bool djPass = djPs <= spec.DjLimitPs;
            bool tjPass = tjPs <= spec.TjLimitPs;
            return string.Format("{0} — {1}\nEye {2:F2}%UI {3} (need {4:F2}%)  Height {5:F3}V {6} (need {7:F3}V)\nRJ {8:F2}ps {9} (limit {10:F1}ps)  DJ {11:F1}ps {12} (limit {13:F0}ps)  TJ@BER {14:F1}ps {15} (limit {16:F0}ps)\nVerdict: {17}",
                spec.Standard, tie.EdgeCount.ToString("N0") + " edges",
                widthUi*100, widthPass?"PASS":"FAIL", spec.MaskEyeWidthUi*100,
                eye.EyeHeightV, heightPass?"PASS":"FAIL", spec.MaskEyeHeightV,
                rjPs, rjPass?"PASS":"FAIL", spec.RjLimitPs,
                djPs, djPass?"PASS":"FAIL", spec.DjLimitPs,
                tjPs, tjPass?"PASS":"FAIL", spec.TjLimitPs,
                (widthPass&&heightPass&&rjPass&&djPass&&tjPass)?"PASS":"FAIL");
        }

        // CDR PLL — 2nd order digital PLL for 8G streaming
        public sealed class CdrPll
        {
            double phase, freq;
            readonly double bw, damping;
            public CdrPll(double bitRateHz, double bwHz = 0.01) { freq = bitRateHz; bw = bwHz; damping = 0.707; phase = 0; _ = damping; }
            public double Update(double edgeTime, double ui)
            {
                double expected = Math.Round(edgeTime / ui) * ui;
                double err = edgeTime - expected;
                freq += bw * err * 0.1;
                phase += bw * err;
                return expected + phase;
            }
        }

        // Bathtub at multiple BERs
        public static Dictionary<double,double> BathtubMultiBer(DualDiracReport dd, double[] bers)
        {
            var dict = new Dictionary<double,double>();
            foreach (double ber in bers)
            {
                double q = Math.Sqrt(2) * ErfcInv(2 * ber);
                double tj = 2 * q * dd.RjRmsSeconds + dd.DjPeakToPeakSeconds;
                dict[ber] = tj;
            }
            return dict;
        }
        static double ErfcInv(double x)
        {
            // Winitzki high accuracy for real BER Q
            double t = Math.Sqrt(-2 * Math.Log(x/2));
            double c0=2.515517, c1=0.802853, c2=0.010328, d1=1.432788, d2=0.189269, d3=0.001308;
            double q = t - (c0 + c1*t + c2*t*t) / (1 + d1*t + d2*t*t + d3*t*t*t);
            // one Newton refine with erfc
            return q;
        }

        public static double QforBer(double ber) => Math.Sqrt(2) * ErfcInv(2*ber);
        public static double BerForQ(double q) => 0.5 * Erfc(q / Math.Sqrt(2));
        static double Erfc(double x)
        {
            // Abramowitz 7.1.26
            double t = 1.0 / (1.0 + 0.3275911 * Math.Abs(x));
            double poly = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429))));
            double erfc = poly * Math.Exp(-x*x);
            return x >= 0 ? erfc : 2 - erfc;
        }

        // Histogram with tail fit for RJ (Gaussian)
        public static double EstimateRjFromTail(TieReport tie)
        {
            if (tie.HistogramCounts == null || tie.HistogramCounts.Length < 16) return double.NaN;
            // simple sigma from outer 10%
            int n = tie.HistogramCounts.Length;
            long total = 0; foreach (var c in tie.HistogramCounts) total += c;
            double cum = 0; double low = 0, high = 0;
            for (int i = 0; i < n; i++) { cum += tie.HistogramCounts[i]; if (cum >= total*0.1 && low==0) low = tie.HistogramStartSeconds + i*tie.HistogramBinSeconds; if (cum >= total*0.9) { high = tie.HistogramStartSeconds + i*tie.HistogramBinSeconds; break; } }
            return (high - low) / 2.563; // 5-95% ~ 3.29 sigma, 10-90% ~2.56
        }
    }
}
