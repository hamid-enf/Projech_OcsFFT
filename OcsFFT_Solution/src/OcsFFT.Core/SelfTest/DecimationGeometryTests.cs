// =====================================================================
// R591 — the decimation geometry battery (C05 + C06).
//
// EVERY EXPECTED VALUE BELOW IS PRINTED OUTPUT FROM
// tools/mirrors/mirror_r591_decimation_geometry.py. That mirror rejected
// three of this round's first-draft numbers (0.5*log2(37) is 2.6047267,
// not the 2.6051 typed from memory), which is exactly the point of
// running the model before writing the witness.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DecimationGeometryTests
    {
        private const double Raw = DecimationGeometry.BoardLowRateGridHz;   // 3700

        public static void Run()
        {
            SelfTestHost.Section("Decimation group geometry (R591)");

            TheGroupSpan();
            TheTimeOffset();          // C05
            TheResolutionGain();      // C06
            TheRateIsUntouched();
            TheBound();
            TheSentence();
        }

        // --- the span, including the HighRes doubling the inventory missed
        private static void TheGroupSpan()
        {
            SelfTestHost.Check(DecimationGeometry.GroupSpan(1, false) == 1,
                "R591: no decimation and no HighRes averages a single sample", "span 1");

            SelfTestHost.Check(DecimationGeometry.GroupSpan(4, false) == 4,
                "R591: x4 averages four raw samples", "span 4");

            SelfTestHost.Check(DecimationGeometry.GroupSpan(4, true) == 8,
                "R591: x4 under HighRes averages EIGHT -- HighRes doubles the group",
                "span 8, the refinement C05's formula missed");

            SelfTestHost.Check(DecimationGeometry.GroupSpan(1, true) == 2,
                "R591: HighRes alone still averages a PAIR", "span 2");
        }

        // --- C05: the constant time offset -----------------------------
        private static void TheTimeOffset()
        {
            SelfTestHost.Check(DecimationGeometry.GroupCenterOffsetSeconds(1, Raw) == 0.0,
                "R591: an undecimated grid is already time-true", "0 s");

            double off4 = DecimationGeometry.GroupCenterOffsetSeconds(
                DecimationGeometry.GroupSpan(4, false), Raw);
            SelfTestHost.Check(Math.Abs(off4 - 0.000405405) < 1e-8,
                "R591: x4 decimation stamps every sample 0.405 ms early",
                off4.ToString("0.000000") + " s");

            double off37 = DecimationGeometry.GroupCenterOffsetSeconds(
                DecimationGeometry.GroupSpan(37, false), Raw);
            SelfTestHost.Check(Math.Abs(off37 - 0.004864865) < 1e-8,
                "R591: the 100 S/s dial (x37) is 4.865 ms early -- the whole trace",
                off37.ToString("0.000000") + " s");

            double off74 = DecimationGeometry.GroupCenterOffsetSeconds(
                DecimationGeometry.GroupSpan(74, false), Raw);
            SelfTestHost.Check(Math.Abs(off74 - 0.009864865) < 1e-8,
                "R591: at the 50 S/s floor (x74) it reaches 9.865 ms",
                off74.ToString("0.000000") + " s");

            double off4hr = DecimationGeometry.GroupCenterOffsetSeconds(
                DecimationGeometry.GroupSpan(4, true), Raw);
            SelfTestHost.Check(Math.Abs(off4hr - 0.000945946) < 1e-8 && off4hr > 2.0 * off4,
                "R591: x4 + HighRes is 0.946 ms -- MORE than double the x4 figure",
                off4hr.ToString("0.000000") + " s");

            // the centroid law itself, measured rather than asserted
            bool centroidOk = true;
            for (int span = 1; span <= 199; span++)
            {
                double mass = 0.0;
                for (int i = 0; i < span; i++) mass += i;
                double centroid = mass / span;
                double expect = DecimationGeometry.GroupCenterOffsetSeconds(span, Raw) * Raw;
                if (span > 1 && Math.Abs(centroid - expect) > 1e-9) centroidOk = false;
            }
            SelfTestHost.Check(centroidOk,
                "R591: the offset equals the group's measured index centroid, spans 1..199",
                "summed the index mass, did not assume (span-1)/2");
        }

        // --- C06: the vertical payoff ----------------------------------
        private static void TheResolutionGain()
        {
            SelfTestHost.Check(DecimationGeometry.ResolutionGainBits(1) == 0.0,
                "R591: no decimation buys nothing -- and must not claim to", "+0 bits");

            SelfTestHost.Check(Math.Abs(DecimationGeometry.ResolutionGainBits(4) - 1.0) < 1e-12,
                "R591: averaging 4 buys exactly +1 bit (Tek's HiRes law)", "+1.000");

            SelfTestHost.Check(Math.Abs(DecimationGeometry.ResolutionGainBits(16) - 2.0) < 1e-12,
                "R591: averaging 16 buys exactly +2 bits", "+2.000");

            SelfTestHost.Check(Math.Abs(DecimationGeometry.ResolutionGainBits(256) - 4.0) < 1e-12,
                "R591: averaging 256 buys exactly +4 bits", "+4.000");

            double g37 = DecimationGeometry.ResolutionGainBits(
                DecimationGeometry.GroupSpan(37, false));
            SelfTestHost.Check(Math.Abs(g37 - 2.6047267) < 1e-6,
                "R591: the 100 S/s dial buys +2.6047 bits (~18.6 effective bits)",
                "+" + g37.ToString("0.0000"));

            double g148 = DecimationGeometry.ResolutionGainBits(
                DecimationGeometry.GroupSpan(74, true));
            SelfTestHost.Check(Math.Abs(g148 - 3.6047267) < 1e-6,
                "R591: the floor dial under HighRes (x148) buys +3.6047 bits",
                "+" + g148.ToString("0.0000"));

            bool monotone = true;
            for (int s = 1; s < 400; s++)
            {
                if (DecimationGeometry.ResolutionGainBits(s)
                    > DecimationGeometry.ResolutionGainBits(s + 1) + 1e-15) monotone = false;
            }
            SelfTestHost.Check(monotone,
                "R591: a bigger group never buys less resolution", "monotone over 1..400");
        }

        // --- the correction moves time, never the rate -----------------
        private static void TheRateIsUntouched()
        {
            int[] dials = { 4, 37, 74 };
            double[] rates = { 925.0, 100.0, 50.0 };
            for (int i = 0; i < dials.Length; i++)
            {
                double r = DecimationGeometry.OutputRateHz(
                    Raw, DecimationGeometry.GroupSpan(dials[i], false));
                SelfTestHost.Check(Math.Abs(r - rates[i]) < 1e-9,
                    "R591: x" + dials[i] + " still yields exactly "
                        + rates[i].ToString("0.####") + " S/s",
                    "the x0 shift is a time origin, not a resampling");
            }
        }

        // --- why it hid for so long ------------------------------------
        private static void TheBound()
        {
            bool bounded = true;
            for (int d = 2; d < 200; d++)
            {
                for (int h = 0; h < 2; h++)
                {
                    int span = DecimationGeometry.GroupSpan(d, h == 1);
                    double off = DecimationGeometry.GroupCenterOffsetSeconds(span, Raw);
                    double period = 1.0 / DecimationGeometry.OutputRateHz(Raw, span);
                    if (off >= period / 2.0 + 1e-15) bounded = false;
                }
            }
            SelfTestHost.Check(bounded,
                "R591: the offset is always under HALF an output period -- a "
                    + "sub-pixel error, which is why no bench log ever named it",
                "bounded for every dial and both HighRes states");
        }

        // --- the instrument says both numbers out loud -----------------
        private static void TheSentence()
        {
            SelfTestHost.Check(DecimationGeometry.Describe(1, Raw).Length == 0,
                "R591: nothing to declare on the raw grid -- and nothing is said", "empty");

            string s = DecimationGeometry.Describe(
                DecimationGeometry.GroupSpan(37, false), Raw);
            SelfTestHost.Check(s.IndexOf("+2.60", StringComparison.Ordinal) >= 0
                    && s.IndexOf("4.865", StringComparison.Ordinal) >= 0
                    && s.IndexOf("37", StringComparison.Ordinal) >= 0,
                "R591: the announcement carries the span, the bits AND the offset",
                "the low-rate path stops being silent about both");
        }
    }
}
