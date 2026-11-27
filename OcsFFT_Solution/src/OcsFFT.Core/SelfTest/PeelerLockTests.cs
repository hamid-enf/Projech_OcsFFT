// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / PeelerLockTests.cs
// ---------------------------------------------------------------------------
// R647 FRONT A — MS-03 (the long-record fallback, leakage, competing
// peaks) and MS-11 (the search constants, on a measured footing).
//
// Synthetic full-rate tones only. A passing result does not establish
// analog bandwidth, ADC accuracy, physical sampling rate, or captured
// signal origin.
//
// Every number here was computed first, independently, by
// tools/mirrors/mirror_r647_peeler_locks.py.
//
// THE DEFECT, in one sentence: the refine searched a span set by the
// WELCH transform with a golden section, while the function it searched
// had a main lobe set by the RECORD — so on a record several times
// longer than the transform the span covered several lobes, and a
// golden section cannot search a span with several maxima.
//
// WHY IT SURVIVED SO LONG: a clean tone comes out right anyway. With a
// span eight lobes wide the golden section's first two probes land at
// ±6 record bins, the walk falls towards the middle from both sides,
// and the main lobe is in the middle. Put anything else in the span —
// a competing peak, ordinary noise — and the first comparison is
// between two SIDELOBES, which carries no direction at all. Then the
// search converges, confidently, onto the wrong hill.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class PeelerLockTests
    {
        /// <summary>The single-bin projection, written out here with the
        /// SAME rotation recurrence the product uses. Copied deliberately:
        /// a control that claims "identical" has to be identical
        /// arithmetic, not merely equivalent mathematics.</summary>
        private static double Projection(double[] xw, double fs, double hz)
        {
            double w = 2.0 * Math.PI * hz / fs;
            double cosW = Math.Cos(w), sinW = Math.Sin(w);
            double c = 1.0, s = 0.0, re = 0.0, im = 0.0;
            for (int i = 0; i < xw.Length; i++)
            {
                double v = xw[i];
                re += v * c;
                im -= v * s;
                double nextC = c * cosW - s * sinW;
                s = s * cosW + c * sinW;
                c = nextC;
            }
            return re * re + im * im;
        }

        /// <summary>The superseded refine, kept HERE so the battery can
        /// SHOW the difference instead of asserting it. This is the exact
        /// body LockToneFrequencyHz used before R647.</summary>
        private static double LegacyGoldenRefine(double[] xw, double fs, double a, double b)
        {
            if (b <= a) return a;
            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double ec = Projection(xw, fs, cPt);
            double ed = Projection(xw, fs, dPt);
            for (int it = 0; it < 28; it++)
            {
                if (ec >= ed)
                {
                    b = dPt; dPt = cPt; ed = ec;
                    cPt = b - invPhi * (b - a);
                    ec = Projection(xw, fs, cPt);
                }
                else
                {
                    a = cPt; cPt = dPt; ec = ed;
                    dPt = a + invPhi * (b - a);
                    ed = Projection(xw, fs, dPt);
                }
            }
            return 0.5 * (a + b);
        }

        private static double[] HannWindowed(double[] x)
        {
            int n = x.Length;
            double mean = 0.0;
            for (int i = 0; i < n; i++) mean += x[i];
            mean /= n;
            int denom = Math.Max(1, n - 1);
            var w = new double[n];
            for (int i = 0; i < n; i++)
                w[i] = (x[i] - mean) * 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / denom));
            return w;
        }

        public static void Run()
        {
            SelfTestHost.Section("R647 carrier lock: the long-record refine (MS-03, MS-11)");

            const double fs = 1000000.0;

            // =========================================================
            // 1. THE UNIT — the exact geometry of a 524288-sample record
            //    searched over a 65536-point transform's span: eight
            //    main lobes wide.
            // =========================================================
            const int n = 16384;
            double binHz = fs / n;                       // one record bin
            double f0 = 100000.0 + 0.37 * binHz;
            var x = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = i / fs;
                // A HALF-amplitude decoy, six record bins away: far
                // outside the carrier's own main lobe, and exactly where
                // the golden section puts its very first probe.
                x[i] = Math.Sin(2.0 * Math.PI * f0 * t)
                     + 0.5 * Math.Sin(2.0 * Math.PI * (f0 + 6.0 * binHz) * t + 0.9);
            }
            double[] xw = HannWindowed(x);
            double a = f0 - 16.0 * binHz, b = f0 + 16.0 * binHz;

            double legacy = (LegacyGoldenRefine(xw, fs, a, b) - f0) / binHz;
            double cured = (MsoSignalPeeler.RefineTonePeakHz(xw, fs, a, b) - f0) / binHz;
            SelfTestHost.Check(Math.Abs(legacy - 6.0) < 0.1,
                "R647/MS-03: on a span eight main lobes wide the old golden section "
                + "locked onto a HALF-amplitude decoy six record bins away — it never "
                + "evaluated the carrier at all");
            SelfTestHost.Check(Math.Abs(cured) < 0.05,
                "R647/MS-03 cure: sampling the span at one record bin cannot step over a "
                + "lobe four bins wide, so the carrier wins and the golden section then "
                + "runs INSIDE that lobe");

            // =========================================================
            // 2. THE CONTROL — a span inside one lobe must not move.
            // =========================================================
            double na = f0 - 1.5 * binHz, nb = f0 + 1.5 * binHz;
            double narrowNew = MsoSignalPeeler.RefineTonePeakHz(xw, fs, na, nb);
            double narrowOld = LegacyGoldenRefine(xw, fs, na, nb);
            SelfTestHost.Check(Math.Abs(narrowNew - narrowOld) <= 1e-9 * binHz,
                "R647/MS-03 CONTROL: while the span fits inside one main lobe the scan "
                + "never runs and the answer is the old one, to the last bit");

            // =========================================================
            // 3. END TO END — the record that got WORSE with more data.
            // =========================================================
            const int big = 524288;
            double bigBin = fs / big;
            double dfWelch = fs / 65536.0;
            double fBig = 100000.0 + 0.37 * dfWelch;
            var hard = new double[big];
            for (int i = 0; i < big; i++)
            {
                double t = i / fs;
                hard[i] = Math.Sin(2.0 * Math.PI * fBig * t)
                        + 0.70 * Math.Sin(2.0 * Math.PI * (fBig + 0.6 * dfWelch) * t + 0.9);
            }
            double locked = MsoSignalPeeler.LockToneFrequencyHz(hard, fs, 50000.0, 150000.0);
            SelfTestHost.Check(Math.Abs(locked - fBig) / bigBin < 1.0,
                "R647/MS-03 end to end: half a million samples with a competing peak in "
                + "the span lock inside one record bin — the mirror measures this record "
                + "4.8 bins out before the repair and 0.005 after, while the SAME signal "
                + "at half the length was always right");

            // =========================================================
            // 4. MS-11 — the search width, measured rather than assumed.
            // =========================================================
            const int coarseN = 65536;
            double worstCoarse = 0.0;
            for (int k = 0; k < 5; k++)
            {
                double want = 100000.0 + 0.19 * k * dfWelch;
                var probe = new double[coarseN];
                for (int i = 0; i < coarseN; i++)
                    probe[i] = Math.Sin(2.0 * Math.PI * want * i / fs);
                double err = Math.Abs(
                    MsoSignalPeeler.LockToneFrequencyHz(probe, fs, 50000.0, 150000.0) - want)
                    / (fs / coarseN);
                if (err > worstCoarse) worstCoarse = err;
            }
            SelfTestHost.Check(worstCoarse < 0.01,
                "R647/MS-11: a record the transform covers is locked to a hundredth of a "
                + "record bin at every offset across a Welch bin, so the ±2-bin search "
                + "width is carrying a four-fold margin and does not need widening");
        }
    }
}
