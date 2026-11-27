// =====================================================================
// R593 — triggered acquisition below the board's 3.7 kS/s floor (C04).
//
// EVERY EXPECTED VALUE BELOW IS PRINTED OUTPUT FROM
// tools/mirrors/mirror_r593_triggered_decimation.py. That mirror
// rejected this round's first-draft witness too: the draft asserted the
// sample at the trigger still reads ~0 on a 50 Hz sine, and it reads
// 0.126446201546 — the group's AVERAGE, whose true instant is (D-1)/2
// raw samples later. The naive reading is wrong by 0.12645 in amplitude
// and 0.405405 ms in time, which is precisely why this path inherits
// R591's GroupCenterOffsetSeconds instead of inventing a second law.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class TriggeredDecimationTests
    {
        private const long Cap = 5000000;   // a caller-owned ceiling, for the plan tests

        public static void Run()
        {
            SelfTestHost.Section("Triggered decimation below the board floor (R593/C04)");

            TheFactor();
            ThePreservedCounts();      // the R270 objection, answered
            TheBoxcar();
            TheGroupCentreTrap();      // the trap the mirror caught
            TheSurvivingRefusal();
            TheResultTransform();
            TheGuards();
        }

        // --- D and the effective rate must equal the rolling path's own
        private static void TheFactor()
        {
            SelfTestHost.Check(TriggeredDecimation.FactorFor(1000.0) == 4,
                "R593: the 1 kS/s dial decimates by 4 — the same factor rolling uses", "D=4");

            SelfTestHost.Check(TriggeredDecimation.FactorFor(100.0) == 37,
                "R593: the 100 S/s dial decimates by 37", "D=37");

            SelfTestHost.Check(TriggeredDecimation.FactorFor(50.0) == 74,
                "R593: the 50 S/s floor decimates by 74", "D=74");

            SelfTestHost.Check(TriggeredDecimation.FactorFor(3700.0) == 1
                && TriggeredDecimation.FactorFor(10000.0) == 1,
                "R593: at or above the board floor D is 1 — today's triggered captures are untouched",
                "no decimation above 3.7 kS/s");

            TriggeredDecimationPlan p = TriggeredDecimation.Plan(1000.0, 8, 8, Cap);
            SelfTestHost.Check(Math.Abs(p.EffectiveRateHz - 925.0) < 1e-9,
                "R593: the 1 kS/s dial carries the honest 925 S/s, never the dial", "925.0000 S/s");
        }

        // --- the whole of R270's objection: do pre/post keep their meaning?
        private static void ThePreservedCounts()
        {
            TriggeredDecimationPlan p = TriggeredDecimation.Plan(1000.0, 512, 1536, Cap);

            SelfTestHost.Check(p.Fits && p.RawPreTrigger == 2048 && p.RawPostTrigger == 6144,
                "R593: 512 pre + 1536 post at the 1 kS/s dial asks the RAW grid for 2048 + 6144",
                "raw pre 2048, raw post 6144");

            SelfTestHost.Check(p.RawTotal == 8192,
                "R593: the raw capture is 8192 samples", "8192");

            SelfTestHost.Check(p.RawPreTrigger % p.DecimFactor == 0,
                "R593: the trigger lands on a GROUP BOUNDARY by construction, so no group straddles it",
                "rawPre is an exact multiple of D");

            SelfTestHost.Check(TriggeredDecimation.TriggerIndexAfter(p.RawPreTrigger, p.DecimFactor) == 512,
                "R593 (THE OBJECTION ANSWERED): after decimation the trigger is at sample 512 — "
                + "the count means what it said it meant", "trigger index 512");

            double[] raw = new double[8192];
            double[] got = TriggeredDecimation.Decimate(raw, p.DecimFactor);
            SelfTestHost.Check(got.Length == 512 + 1536,
                "R593: and the user gets back EXACTLY the 2048 samples asked for", "2048 out");
        }

        // --- the averaging itself
        private static void TheBoxcar()
        {
            double[] dc = new double[296];
            for (int i = 0; i < dc.Length; i++) dc[i] = 2.5;
            double[] outp = TriggeredDecimation.Decimate(dc, 74);
            bool exact = outp.Length == 4;
            for (int i = 0; i < outp.Length; i++) if (Math.Abs(outp[i] - 2.5) > 1e-12) exact = false;
            SelfTestHost.Check(exact,
                "R593: a DC rail survives decimation exactly — no scale error, the R590 lesson kept",
                "4 groups, all 2.5 V");

            double[] five = new double[] { 1.0, 2.0, 3.0, 4.0, 5.0 };
            double[] two = TriggeredDecimation.Decimate(five, 2);
            SelfTestHost.Check(two.Length == 2 && two[0] == 1.5 && two[1] == 3.5,
                "R593: a trailing PARTIAL group is dropped, never averaged short",
                "5 samples at D=2 -> 1.5, 3.5");

            double[] shortw = TriggeredDecimation.Decimate(new double[] { 1.0, 2.0 }, 4);
            SelfTestHost.Check(shortw.Length == 0,
                "R593: fewer samples than one group yields an EMPTY window, not a fabricated sample",
                "0 out");

            double[] id = new double[] { 1.0, 2.0, 3.0 };
            SelfTestHost.Check(ReferenceEquals(TriggeredDecimation.Decimate(id, 1), id),
                "R593: D=1 is the identity — the same array, no copy and no rounding",
                "identity at D=1");
        }

        // --- the trap: a group's value belongs to the group's CENTRE
        private static void TheGroupCentreTrap()
        {
            const double grid = DecimationGeometry.BoardLowRateGridHz;
            double w = 2.0 * Math.PI * 50.0 / grid;
            double[] group = new double[4];
            for (int i = 0; i < 4; i++) group[i] = Math.Sin(w * i);
            double[] outp = TriggeredDecimation.Decimate(group, 4);

            SelfTestHost.Check(Math.Abs(outp[0] - 0.126446201546) < 1e-9,
                "R593: the sample at the trigger is the boxcar mean 0.126446201546, NOT the 0.0 "
                + "the trigger instant suggests", "0.126446201546");

            SelfTestHost.Check(Math.Abs(outp[0] - Math.Sin(w * 1.5)) < 1e-3,
                "R593 (WHY x0 IS MANDATORY): that value is the signal at the GROUP CENTRE, "
                + "(D-1)/2 = 1.5 raw samples after the trigger", "matches to 5.7e-4 (curvature)");

            // R642: the nominal-grid wrapper is gone. These witnesses now
            // call the law the way production calls it — with the raw rate
            // DERIVED from the dial (output x span), R634's refinement —
            // so the test can no longer pass through an arithmetic the
            // product refuses to use.
            SelfTestHost.Check(Math.Abs(DecimationGeometry.GroupCenterOffsetSeconds(4, 925.0 * 4) - 0.000405405405405) < 1e-12,
                "R593: so the x axis owes R591's 0.405405 ms offset — one law, used by both paths",
                "0.405405 ms");

            SelfTestHost.Check(DecimationGeometry.GroupCenterOffsetSeconds(1, 3700.0 * 1) == 0.0,
                "R593: and at D=1 the offset is exactly zero — no existing capture moves",
                "0 s");
        }

        // --- the refusal that is physics and must survive
        private static void TheSurvivingRefusal()
        {
            TriggeredDecimationPlan fits = TriggeredDecimation.Plan(50.0, 4096, 4096, 1000000);
            SelfTestHost.Check(fits.Fits && fits.RawTotal == 606208 && fits.Refusal == null,
                "R593: 4096+4096 at the 50 S/s dial asks 606208 raw samples and fits a 1 M buffer",
                "606208 raw");

            TriggeredDecimationPlan tooBig = TriggeredDecimation.Plan(50.0, 65536, 65536, 1000000);
            SelfTestHost.Check(!tooBig.Fits && tooBig.RawTotal == 9699328,
                "R593: 65536+65536 asks 9699328 raw samples and is REFUSED — D multiplies depth, "
                + "and that refusal is physics", "9699328 raw");

            SelfTestHost.Check(tooBig.Refusal != null && tooBig.Refusal.Contains("9699328"),
                "R593: and the refusal NAMES the raw number instead of just saying no",
                "the number is in the sentence");
        }

        // --- the whole result, transformed after the capture
        private static void TheResultTransform()
        {
            TriggeredCaptureResult src = new TriggeredCaptureResult();
            src.Triggered = true;
            src.Examined = 12345;
            src.TriggerAbsoluteIndex = 999999;
            src.TriggerIndexInWindow = 2048;
            src.Windows = new double[2][];
            src.Windows[0] = new double[8192];
            src.Windows[1] = null;                      // a source shorter than the window start
            for (int i = 0; i < 8192; i++) src.Windows[0][i] = i;

            TriggeredCaptureResult dst = TriggeredDecimation.DecimateResult(src, 4);

            SelfTestHost.Check(dst.TriggerIndexInWindow == 512,
                "R593: the captured result's trigger index maps to 512", "512");

            SelfTestHost.Check(dst.Windows[0].Length == 2048 && dst.Windows[1] == null,
                "R593: every window decimates and a null window stays null", "2048 and null");

            SelfTestHost.Check(Math.Abs(dst.Windows[0][0] - 1.5) < 1e-12,
                "R593: the first group of 0,1,2,3 averages to 1.5 — the centre of mass again",
                "1.5");

            SelfTestHost.Check(dst.TriggerAbsoluteIndex == 999999,
                "R593: the ABSOLUTE index keeps the raw board clock — the R260 frequency law reads it raw",
                "999999 unchanged");

            SelfTestHost.Check(ReferenceEquals(TriggeredDecimation.DecimateResult(src, 1), src),
                "R593: D=1 returns the very same result object — the existing path is bit-identical",
                "identity at D=1");
        }

        // --- the guards
        private static void TheGuards()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TriggeredDecimation.FactorFor(0.0); },
                "R593: a zero sample rate is refused, never divided by");

            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TriggeredDecimation.Plan(1000.0, -1, 8, Cap); },
                "R593: a negative pre-trigger count is refused");

            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TriggeredDecimation.Plan(1000.0, 8, 8, 0); },
                "R593: a non-positive capture ceiling is refused");

            SelfTestHost.CheckThrows<ArgumentNullException>(
                delegate { TriggeredDecimation.DecimateResult(null, 4); },
                "R593: a null capture result is refused");

            SelfTestHost.Check(TriggeredDecimation.Decimate(null, 4) == null,
                "R593: a null window decimates to null rather than throwing mid-capture", "null in, null out");

            SelfTestHost.Check(TriggeredDecimation.TriggerIndexAfter(-1, 4) == -1,
                "R593: the -1 'did not trigger' sentinel survives decimation as -1", "-1 preserved");
        }
    }
}
