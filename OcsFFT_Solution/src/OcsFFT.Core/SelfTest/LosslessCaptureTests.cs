// =====================================================================
// R742 — the lossless capture battery.
//
// THE CLAIM THIS BATTERY EXISTS TO MAKE TRUE
//
//   "No sample leaves this program unrecorded."
//
// That claim is worth nothing as prose. These checks turn it into a
// property: for a deterministic ramp fed through the store at any rate, the
// bytes that come back out are the bytes that went in, in order, with a
// gap only where the budget — never the display ring — refused one, and
// that refusal counted in a field a user can see.
//
// WHAT IS DELIBERATELY NOT ASSERTED
//
// That the store can hold an unbounded stream. It cannot, and pretending
// otherwise is how a claim gets shot down in a room. 1 GiB is 134 217 728
// samples: 44.7 s at 3 MS/s, 1.3 s at 100 MS/s. The battery asserts the
// ARITHMETIC of that limit (how many are kept, how many are refused, and
// that the sum is exactly the number offered) rather than a promise the
// hardware cannot keep.
//
// SELF-CHECKED AGAINST AN INDEPENDENT COMPUTATION
//
// Every expected count below is recomputed from the budget in the test
// itself, not pasted from a run. If the block arithmetic changes, these
// fail — which is the point.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LosslessCaptureTests
    {
        public static void Run()
        {
            SelfTest.Section("Lossless capture (R742)");

            EverythingSurvives();
            BlockBoundaries();
            BudgetRefusalIsCountedNotHidden();
            NothingIsOfferedTwice();
            ReductionKeepsExtremes();
            ReductionNeverBridgesAHole();
            ColumnPlanCoversEverySampleOnce();
            ReportTellsTheTruth();
        }

        /// <summary>A ramp whose value IS its index — so any reordering,
        /// duplication or gap in the snapshot is visible as a wrong value
        /// rather than a plausible waveform.</summary>
        private static double[] Ramp(int count, int start = 0)
        {
            var a = new double[count];
            for (int i = 0; i < count; i++) a[i] = start + i;
            return a;
        }

        // ---- 1. what goes in comes out ---------------------------------
        private static void EverythingSurvives()
        {
            const int total = 30000;            // crosses several 8192 blocks
            var store = new LosslessCaptureStore(1e6, 1L << 24, null);   // 16 MiB
            double[] data = Ramp(total);
            store.Append(data, data.Length);

            double[] back = store.Snapshot();
            bool identical = back.Length == total;
            for (int i = 0; identical && i < total; i++)
            {
                if (back[i] != data[i]) identical = false;
            }
            SelfTest.Check(identical,
                "every sample of a " + total + "-sample ramp comes back, in order, bit-identical");

            LosslessCaptureReport r = store.Report();
            SelfTest.Check(r.Offered == total && r.Retained == total && r.RefusedForBudget == 0,
                "offered == retained == " + total + " and nothing was refused");
            SelfTest.Check(r.Lossless,
                "the store reports itself lossless when it kept everything");
        }

        // ---- 2. the block edges are where the bugs live -----------------
        private static void BlockBoundaries()
        {
            int block = LosslessCaptureStore.BlockSamples;
            var store = new LosslessCaptureStore(1e6, 1L << 24, null);

            // Exactly one block, one less, one more, and a block plus a
            // remainder: the four shapes an off-by-one hides in.
            int[] counts = { block - 1, 1, block, block + 1, block * 2 + 7 };
            int fed = 0;
            bool allGood = true;
            foreach (int c in counts)
            {
                double[] d = Ramp(c, fed);
                store.Append(d, d.Length);
                fed += c;
            }
            double[] back = store.Snapshot();
            if (back.Length != fed) allGood = false;
            for (int i = 0; allGood && i < fed; i++)
            {
                if (back[i] != i) allGood = false;
            }
            var shape = new System.Text.StringBuilder();
            for (int i = 0; i < counts.Length; i++)
            {
                if (i > 0) shape.Append(", ");
                shape.Append(counts[i].ToString(CultureInfo.InvariantCulture));
            }
            SelfTest.Check(allGood,
                "appends that straddle block edges (" + shape + ") reassemble into one continuous ramp");

            SelfTest.Check(block == 8192 && block * 8 < 85000,
                "the block stays under the 85 000-byte large-object threshold (8192 doubles = 65 536 bytes)");
        }

        // ---- 3. a budget refusal is counted, never hidden --------------
        private static void BudgetRefusalIsCountedNotHidden()
        {
            // A store whose budget holds exactly 1000 samples.
            const int budgetSamples = 1000;
            var store = new LosslessCaptureStore(1e6, budgetSamples * 8L, null);
            const int offered = 5000;
            double[] data = Ramp(offered);
            store.Append(data, data.Length);

            LosslessCaptureReport r = store.Report();

            // The expected split is recomputed here, not pasted.
            long expectedRefused = offered - budgetSamples;

            SelfTest.Check(r.Offered == offered,
                "all " + offered + " samples are counted as OFFERED, including the refused ones");
            SelfTest.Check(r.RefusedForBudget == expectedRefused,
                "exactly " + expectedRefused + " samples are reported refused (offered - budget)");
            SelfTest.Check(r.Retained + r.RefusedForBudget == r.Offered,
                "retained + refused == offered: no sample is unaccounted for");
            SelfTest.Check(!r.Lossless,
                "with no disk leg a budget hit is NOT reported as lossless — the claim is honest");
            SelfTest.Check(r.BudgetHit,
                "BudgetHit is true so the UI has one boolean to colour");

            double[] back = store.Snapshot();
            SelfTest.Check(back.Length == budgetSamples,
                "the snapshot holds exactly the budgeted count, not a partial block");

            bool prefixOk = true;
            for (int i = 0; i < back.Length; i++) if (back[i] != i) prefixOk = false;
            SelfTest.Check(prefixOk,
                "what WAS kept is the OLDEST samples, in order — a full budget refuses the tail, never the head");
        }

        // ---- 4. no double counting when a slice is fed in pieces --------
        private static void NothingIsOfferedTwice()
        {
            var store = new LosslessCaptureStore(1e6, 1L << 24, null);
            const int total = 20000;
            double[] data = Ramp(total);
            // Feed in irregular piece sizes -- the shape a real slice pull
            // produces (4096, a short tail, a hole-capped 137...).
            int[] pieces = { 4096, 4096, 137, 4096, 1024, 4096, 2455 };
            int at = 0;
            int p = 0;
            while (at < total)
            {
                int n = Math.Min(pieces[p % pieces.Length], total - at);
                var slice = new double[n];
                Array.Copy(data, at, slice, 0, n);
                store.Append(slice, n);
                at += n;
                p++;
            }
            double[] back = store.Snapshot();
            LosslessCaptureReport r = store.Report();
            bool ok = back.Length == total && r.Offered == total;
            for (int i = 0; ok && i < total; i++) if (back[i] != i) ok = false;
            SelfTest.Check(ok,
                "feeding the same stream in irregular pieces neither duplicates nor loses a sample");
        }

        // ---- 5. the display envelope keeps what a mean would hide ------
        //
        // R742: this used to test a MinMaxReducer of our own. Reading the
        // renderer instead showed NativeScopeChart.DrawUniformLine ALREADY
        // buckets a dense trace by plot width into exact per-column extrema,
        // so the reducer was a second, narrower copy of a rule the chart
        // owned -- and unreachable from the trace path. The rule moved to
        // Core.Signals.PixelEnvelope (the chart now calls it), and this test
        // checks THAT, because that is what the screen obeys.
        private static void ReductionKeepsExtremes()
        {
            // A quiet column with ONE upward spike and ONE downward glitch.
            var samples = new double[10];
            for (int i = 0; i < 10; i++) samples[i] = 1.0;
            samples[3] = 99.0;     // upward spike
            samples[7] = -50.0;    // downward glitch

            double min, max;
            bool gap;
            bool any = PixelEnvelope.TryExtrema(samples, 0, samples.Length - 1,
                out min, out max, out gap);

            double mean = 0;
            for (int i = 0; i < samples.Length; i++) mean += samples[i];
            mean /= samples.Length;

            SelfTest.Check(any && !gap,
                "a column of finite samples reports extrema with no gap");
            SelfTest.Check(max == 99.0,
                "the column's MAX is the upward spike (99), which a mean would have buried at "
                + mean.ToString("0.0", CultureInfo.InvariantCulture));
            SelfTest.Check(min == -50.0,
                "the column's MIN is the downward glitch (-50) -- a max-only detector would have missed it");
        }

        // ---- 6. a hole breaks the pen; it is never bridged -------------
        private static void ReductionNeverBridgesAHole()
        {
            var samples = new double[] { 1.0, 2.0, double.NaN, 4.0, 5.0 };
            double min, max;
            bool gap;
            bool any = PixelEnvelope.TryExtrema(samples, 0, samples.Length - 1,
                out min, out max, out gap);
            SelfTest.Check(any && gap,
                "a column containing a NaN still reports its finite extrema BUT flags the gap, "
                + "so the renderer lifts the pen instead of drawing across a missing code (R251c)");

            var allHoles = new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            double m2, x2;
            bool g2;
            SelfTest.Check(!PixelEnvelope.TryExtrema(allHoles, 0, allHoles.Length - 1,
                    out m2, out x2, out g2),
                "a column with no finite sample reports nothing to paint (rather than a fake 0)");

            double m3, x3;
            bool g3;
            SelfTest.Check(!PixelEnvelope.TryExtrema(samples, 4, 2, out m3, out x3, out g3),
                "an inverted range is refused");
            SelfTest.Check(!PixelEnvelope.TryExtrema(null, 0, 0, out m3, out x3, out g3),
                "a missing array is refused rather than throwing on the render path");
        }

        // ---- 7. every visible sample lands in exactly one column -------
        private static void ColumnPlanCoversEverySampleOnce()
        {
            // The claim that lets the envelope hide nothing: bucket the
            // visible span by pixel width and each sample falls in exactly
            // ONE column, with the last column absorbing the remainder.
            int[] sizes = { 10, 13, 37, 999, 1000, 1001, 30000, 262144 };
            bool everySample = true;
            bool contiguous = true;
            var detail = new System.Text.StringBuilder();

            for (int k = 0; k < sizes.Length; k++)
            {
                int visible = sizes[k];
                int columns = PixelEnvelope.ColumnCount(visible, 37.0);
                int covered = 0;
                int expectBegin = 0;
                for (int b = 0; b < columns; b++)
                {
                    int begin, end;
                    PixelEnvelope.BucketSpan(0, visible - 1, columns, b, out begin, out end);
                    if (begin != expectBegin) contiguous = false;
                    covered += end - begin + 1;
                    expectBegin = end + 1;
                }
                if (covered != visible) everySample = false;
                if (k > 0) detail.Append(", ");
                detail.Append(visible.ToString(CultureInfo.InvariantCulture)).Append("->")
                    .Append(columns.ToString(CultureInfo.InvariantCulture));
            }

            SelfTest.Check(everySample,
                "columns cover every visible sample exactly once (" + detail + ") -- "
                + "no sample is skipped between two pixels, and none is counted twice");
            SelfTest.Check(contiguous,
                "the columns tile the span with no gap and no overlap");
            SelfTest.Check(PixelEnvelope.ColumnCount(17, 1000.0) == 17,
                "fewer samples than pixels: every sample gets its own column (no reduction below 1:1)");
            SelfTest.Check(PixelEnvelope.ColumnCount(0, 1000.0) == 0,
                "nothing visible paints no columns");
        }

        // ---- 8. the report a user reads --------------------------------
        private static void ReportTellsTheTruth()
        {
            var store = new LosslessCaptureStore(3e6, 30L * 1024 * 1024 * 1024, null);
            // 1 GiB at 3 MS/s, recomputed here rather than pasted.
            var oneGig = new LosslessCaptureStore(3e6, 1L << 30, null);
            double expectedSeconds = (1L << 30) / 8.0 / 3e6;
            SelfTest.Check(Math.Abs(oneGig.RamSeconds - expectedSeconds) < 1e-9,
                "RamSeconds at 3 MS/s for a 1 GiB budget is " + expectedSeconds.ToString("0.0")
                + " s, computed from the budget and the rate");

            // The summary must never say "lossless" while refusing samples.
            var tiny = new LosslessCaptureStore(1e6, 8192 * 8L, null);
            tiny.Append(Ramp(20000), 20000);
            string summary = tiny.Summary();
            SelfTest.Check(summary.IndexOf("REFUSED", StringComparison.Ordinal) >= 0,
                "the one-line summary SHOUTS when a refusal happened: \"" + summary + "\"");

            var clean = new LosslessCaptureStore(1e6, 1L << 24, null);
            clean.Append(Ramp(1000), 1000);
            SelfTest.Check(clean.Summary().IndexOf("REFUSED", StringComparison.Ordinal) < 0,
                "and stays quiet when nothing was refused");

            SelfTest.Check(store.HasDiskLeg == false,
                "a store built without a path reports no disk leg rather than pretending");
        }
    }
}
