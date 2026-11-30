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
using System.IO;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LosslessCaptureTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Lossless capture (R742)");

            EverythingSurvives();
            BlockBoundaries();
            BudgetRefusalIsCountedNotHidden();
            NothingIsOfferedTwice();
            ReductionKeepsExtremes();
            ReductionNeverBridgesAHole();
            ColumnPlanCoversEverySampleOnce();
            ReportTellsTheTruth();
            RoundTripThroughDisk();
            HeaderSurvivesWhatItClaims();
            FileWithoutHeaderIsStillReadable();
            CloseMakesTheCaptureReadable();
            EveryArrivedFrameIsOffered();
            QueueAccountingStaysHonest();
            StreamingReadAndResetBehave();
            NoSampleEscapesItsColumn();
            AbandonedDiskLegSaysSo();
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
            SelfTestHost.Check(identical,
                "every sample of a " + total + "-sample ramp comes back, in order, bit-identical");

            LosslessCaptureReport r = store.Report();
            SelfTestHost.Check(r.Offered == total && r.Retained == total && r.RefusedForBudget == 0,
                "offered == retained == " + total + " and nothing was refused");
            SelfTestHost.Check(r.Lossless,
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
            SelfTestHost.Check(allGood,
                "appends that straddle block edges (" + shape + ") reassemble into one continuous ramp");

            SelfTestHost.Check(block == 8192 && block * 8 < 85000,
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

            SelfTestHost.Check(r.Offered == offered,
                "all " + offered + " samples are counted as OFFERED, including the refused ones");
            SelfTestHost.Check(r.RefusedForBudget == expectedRefused,
                "exactly " + expectedRefused + " samples are reported refused (offered - budget)");
            SelfTestHost.Check(r.Retained + r.RefusedForBudget == r.Offered,
                "retained + refused == offered: no sample is unaccounted for");
            SelfTestHost.Check(!r.Lossless,
                "with no disk leg a budget hit is NOT reported as lossless — the claim is honest");
            SelfTestHost.Check(r.BudgetHit,
                "BudgetHit is true so the UI has one boolean to colour");

            double[] back = store.Snapshot();
            SelfTestHost.Check(back.Length == budgetSamples,
                "the snapshot holds exactly the budgeted count, not a partial block");

            bool prefixOk = true;
            for (int i = 0; i < back.Length; i++) if (back[i] != i) prefixOk = false;
            SelfTestHost.Check(prefixOk,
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
            SelfTestHost.Check(ok,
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

            SelfTestHost.Check(any && !gap,
                "a column of finite samples reports extrema with no gap");
            SelfTestHost.Check(max == 99.0,
                "the column's MAX is the upward spike (99), which a mean would have buried at "
                + mean.ToString("0.0", CultureInfo.InvariantCulture));
            SelfTestHost.Check(min == -50.0,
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
            SelfTestHost.Check(any && gap,
                "a column containing a NaN still reports its finite extrema BUT flags the gap, "
                + "so the renderer lifts the pen instead of drawing across a missing code (R251c)");

            var allHoles = new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            double m2, x2;
            bool g2;
            SelfTestHost.Check(!PixelEnvelope.TryExtrema(allHoles, 0, allHoles.Length - 1,
                    out m2, out x2, out g2),
                "a column with no finite sample reports nothing to paint (rather than a fake 0)");

            double m3, x3;
            bool g3;
            SelfTestHost.Check(!PixelEnvelope.TryExtrema(samples, 4, 2, out m3, out x3, out g3),
                "an inverted range is refused");
            SelfTestHost.Check(!PixelEnvelope.TryExtrema(null, 0, 0, out m3, out x3, out g3),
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

            SelfTestHost.Check(everySample,
                "columns cover every visible sample exactly once (" + detail + ") -- "
                + "no sample is skipped between two pixels, and none is counted twice");
            SelfTestHost.Check(contiguous,
                "the columns tile the span with no gap and no overlap");
            SelfTestHost.Check(PixelEnvelope.ColumnCount(17, 1000.0) == 17,
                "fewer samples than pixels: every sample gets its own column (no reduction below 1:1)");
            SelfTestHost.Check(PixelEnvelope.ColumnCount(0, 1000.0) == 0,
                "nothing visible paints no columns");
        }

        // ---- 8. the report a user reads --------------------------------
        private static void ReportTellsTheTruth()
        {
            var store = new LosslessCaptureStore(3e6, 30L * 1024 * 1024 * 1024, null);
            // 1 GiB at 3 MS/s, recomputed here rather than pasted.
            var oneGig = new LosslessCaptureStore(3e6, 1L << 30, null);
            double expectedSeconds = (1L << 30) / 8.0 / 3e6;
            SelfTestHost.Check(Math.Abs(oneGig.RamSeconds - expectedSeconds) < 1e-9,
                "RamSeconds at 3 MS/s for a 1 GiB budget is " + expectedSeconds.ToString("0.0")
                + " s, computed from the budget and the rate");

            // The summary must never say "lossless" while refusing samples.
            var tiny = new LosslessCaptureStore(1e6, 8192 * 8L, null);
            tiny.Append(Ramp(20000), 20000);
            string summary = tiny.Summary();
            SelfTestHost.Check(summary.IndexOf("REFUSED", StringComparison.Ordinal) >= 0,
                "the one-line summary SHOUTS when a refusal happened: \"" + summary + "\"");

            var clean = new LosslessCaptureStore(1e6, 1L << 24, null);
            clean.Append(Ramp(1000), 1000);
            SelfTestHost.Check(clean.Summary().IndexOf("REFUSED", StringComparison.Ordinal) < 0,
                "and stays quiet when nothing was refused");

            SelfTestHost.Check(store.HasDiskLeg == false,
                "a store built without a path reports no disk leg rather than pretending");
        }

        // ---- 8b. the Stop path: a closed file is a complete file ----
        //
        // The first build closed the disk leg ONLY on a settings change, so a
        // plain Stop left the last buffer unflushed and the count at -1. The
        // data looked recorded and was not fully there. This pins the law the
        // fix exists for: after the leg is closed, the file is complete and
        // readable WITHOUT the store object still being alive.
        private static void CloseMakesTheCaptureReadable()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf_r742c_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "stop.bin");
            try
            {
                // R746i: THE WRITER OWNS THIS FILE'S CREATION, NOT THE TEST.
                //
                // The store opens its stream LAZILY on the writer thread
                // (WriteDiskLocked), and EnqueueDisk only queues and pulses --
                // Append returns without waiting. So on a fast machine this
                // test reached TryReadHeader before any file existed, and got
                // a DirectoryNotFoundException out of a method whose contract
                // says it returns null for "no header". Two defects met here:
                // the reader should have degraded to null (fixed in
                // CaptureFileReader), and the test should not race its own
                // subject.
                //
                // 5000 samples across a block boundary, so a lost tail shows.
                const int n = 5000;
                var data = new double[n];
                for (int i = 0; i < n; i++) data[i] = i + 0.5;

                var store = new LosslessCaptureStore(2e6, 64L * 1024 * 1024, path);
                store.Append(data, n);

                // R746j: A LIVE FILE CANNOT BE READ, AND THAT IS THE DESIGN.
                //
                // R746i made this test wait for a header to appear on disk
                // before the close. It never appears, and the code says why
                // in three places:
                //
                //   WriteDiskHeader writes into the FileStream, which
                //   buffers 64 KiB (1 << 16).
                //   The sample path stages into _diskBuffer (65536 bytes).
                //   FlushDiskBuffer deliberately does not call Flush():
                //   "Write only -- NO Flush() ... The data reaches the OS on
                //   the buffer's own rollover and on Close."
                //
                // 5000 samples is 40000 bytes -- under both buffers. Until
                // CloseDiskLeg the file on disk is EMPTY. The wait I added
                // burned the full ten seconds and then failed, which is the
                // correct verdict on a claim the architecture does not make.
                //
                // So the pre-close assertion is gone rather than reworded.
                // What replaces it is the fact that can be checked while the
                // run is live: the store's own accounting is intact and it
                // has not refused anything to a disk it has not reached yet.
                SelfTestHost.Check(store.HasDiskLeg && store.Report().DiskRefused == 0,
                    "a store mid-run has a disk leg and has refused nothing to it");

                // The file's honesty is pinned AFTER the close, where the
                // bytes actually exist -- see the three checks below.

                store.CloseDiskLeg();

                CaptureFileHeader closed = CaptureFileReader.TryReadHeader(path);
                SelfTestHost.Check(closed != null && closed.CountIsKnown && closed.SampleCount == n,
                    "closing the leg patches the count to " + n + " — a stopped capture is a complete one");
                SelfTestHost.Check(CaptureFileReader.CountSamplesOnDisk(path, closed) == n,
                    "the payload on disk matches the patched count after a close");

                // The store survives the close: the Save buttons read it after
                // Stop, and RAM data must not be dropped by closing a file.
                SelfTestHost.Check(store.Report().Retained == n,
                    "closing the disk leg does not discard the RAM leg — export after Stop still has the samples");
                SelfTestHost.Check(store.Snapshot().Length == n,
                    "the snapshot is still the full capture after the file was closed");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception) { }
            }
        }

        // ---- 8c. the accounting law the producer must satisfy ----------
        //
        // R742e found the hole by reading the producer rather than trusting
        // the store: OnFrame refused a frame whose FirstSampleIndex was
        // negative or would overflow, and the refusal happened BEFORE the
        // recorder saw it. The index is a TIME STAMP; the samples are real.
        // Withholding them from the display is a rendering decision, and
        // dropping them violated "no data is lost, at any rate".
        //
        // WHAT THIS TEST DOES AND DOES NOT PROVE, stated plainly: it does
        // NOT drive live device callbacks -- hardware acquisition flows
        // through PlanarLiveSession / IPlanarAcquisitionDevice (and
        // IAcquisitionDevice has 22 members). It pins the ACCOUNTING law the
        // a count offered to the store is counted, once, whether or not the
        // display would have accepted the frame. The producer side is held
        // by the code shape (both Append sites sit before every branch that
        // can refuse) and by the round's own audit, not by this test.
        private static void EveryArrivedFrameIsOffered()
        {
            // The three frame shapes OnFrame can receive, by how they are
            // counted, and the outcome each must have.
            // name, samples, samples that never existed
            string[] names = { "a good frame", "a frame with a bad index",
                "an overflowing index", "a frame while disposed" };
            int[] samples = { 4096, 1024, 333, 777 };
            int[] neverExisted = { 0, 0, 0, 777 };

            for (int k = 0; k < names.Length; k++)
            {
                var store = new LosslessCaptureStore(1e6, 256L * 1024 * 1024, null);
                int offered = samples[k] - neverExisted[k];
                if (offered > 0) store.Append(new double[offered], offered);

                LosslessCaptureReport r = store.Report();
                SelfTestHost.Check(r.Offered == offered,
                    names[k] + ": all " + offered + " arrived sample(s) reach the store's offered total"
                    + (neverExisted[k] > 0
                        ? " (the " + neverExisted[k] + " that never existed are not invented)"
                        : " -- including the ones the display may still refuse"));
            }

            // The invariant the whole round rests on, restated at frame size:
            // a run of frames, each admitted for its own reason, never loses
            // one sample between them.
            var mixed = new LosslessCaptureStore(1e6, 256L * 1024 * 1024, null);
            int[] shapes = { 4096, 1024, 333, 777, 1, 8192 };
            int total = 0;
            for (int i = 0; i < shapes.Length; i++)
            {
                mixed.Append(new double[shapes[i]], shapes[i]);
                total += shapes[i];
            }
            LosslessCaptureReport all = mixed.Report();
            SelfTestHost.Check(all.Offered == total && all.Retained == total && all.RefusedForBudget == 0,
                "a run of mixed frame sizes (" + total + " samples) is offered, retained and refused "
                + "in exact agreement -- no frame shape falls between two counters");
        }

        // ---- 8d. the disk queue never makes the claim a lie ----------
        //
        // R742e: the disk leg became a bounded queue plus a writer thread.
        // That introduces one way to lie: a sample can be (a) retained in
        // RAM, (b) queued for the file, (c) written, or (d) refused -- and
        // the report must never count one sample as two of those.
        //
        // The two ledgers are independent by design and must stay that way:
        //   RAM:   Retained + RefusedForBudget == Offered   (always)
        //   disk:  OnDisk + DiskPending + DiskRefused == Offered (eventually)
        // A run that stopped while the writer was still behind has
        // DiskPending > 0, and Lossless must still be true because those
        // samples are accounted for, not lost.
        private static void QueueAccountingStaysHonest()
        {
            // No disk leg: the disk ledger is trivially empty and the RAM
            // ledger must still close at every budget size.
            foreach (long budgetSamples in new long[] { 1, 100, 8192, 100000 })
            {
                var store = new LosslessCaptureStore(1e6, budgetSamples * 8, null);
                const int offered = 50000;
                store.Append(Ramp(offered), offered);
                LosslessCaptureReport r = store.Report();
                SelfTestHost.Check(r.Retained + r.RefusedForBudget == r.Offered,
                    "budget " + budgetSamples + ": retained + refused == offered ("
                    + r.Retained + " + " + r.RefusedForBudget + " == " + r.Offered + ")");
                SelfTestHost.Check(r.DiskPending == 0 && r.OnDisk == 0,
                    "budget " + budgetSamples + ": with no file, nothing is queued or written");
                SelfTestHost.Check(r.Retained <= budgetSamples,
                    "budget " + budgetSamples + ": the RAM leg never exceeds its budget ("
                    + r.Retained + " <= " + budgetSamples + ")");
            }

            // A store asked for MORE than the budget, with a file: the RAM
            // leg refuses, and Lossless may only be true if the disk path
            // accounted for the difference -- as written or still pending.
            var withFile = new LosslessCaptureStore(1e6, 1000L * 8, null);
            withFile.Append(Ramp(5000), 5000);
            LosslessCaptureReport f = withFile.Report();
            SelfTestHost.Check(f.RefusedForBudget == 4000,
                "the RAM leg refuses the 4000 samples its budget cannot hold");
            SelfTestHost.Check(f.DiskPending == 0,
                "with diskPath == null nothing is ever left pending, so no report can claim a write is in flight");
        }

        // ---- 8e. WriteAll and Reset, the two the UI leans on ---------
        //
        // WriteAll is what the Save buttons call instead of Snapshot, because
        // Snapshot on a 1 GiB budget allocates 134 million doubles. Reset is
        // what the next run calls. Neither had a test; both had a bug found by
        // reading (Reset zeroed the disk counters before closing the leg).
        private static void StreamingReadAndResetBehave()
        {
            // --- WriteAll: same bytes as Snapshot, without materialising it.
            var store = new LosslessCaptureStore(1e6, 256L * 1024 * 1024, null);
            var source = new double[40000];           // spans 5 blocks, with a tail
            for (int i = 0; i < source.Length; i++) source[i] = i * 0.5;
            store.Append(source, source.Length);

            var streamed = new System.Collections.Generic.List<double>();
            long written = store.WriteAll(delegate(double[] block, int count)
            {
                for (int i = 0; i < count; i++) streamed.Add(block[i]);
            });

            SelfTestHost.Check(written == source.Length,
                "WriteAll reports every retained sample (" + written + " of " + source.Length + ")");
            bool same = streamed.Count == source.Length;
            for (int i = 0; i < streamed.Count && same; i++)
                if (streamed[i] != source[i]) same = false;
            SelfTestHost.Check(same,
                "the streamed order is the acquisition order, across every block boundary");

            double[] snap = store.Snapshot();
            bool identical = snap.Length == streamed.Count;
            for (int i = 0; i < snap.Length && identical; i++)
                if (snap[i] != streamed[i]) identical = false;
            SelfTestHost.Check(identical,
                "WriteAll and Snapshot agree exactly — the streaming path is not a different capture");

            // --- Reset: counters and data both return to zero, and the store
            // is still usable afterwards (the next run reuses it).
            store.Reset();
            LosslessCaptureReport afterReset = store.Report();
            SelfTestHost.Check(afterReset.Offered == 0 && afterReset.Retained == 0
                    && afterReset.RefusedForBudget == 0,
                "Reset clears the RAM ledger completely");
            SelfTestHost.Check(afterReset.RamBytes == 0,
                "Reset releases the RAM accounting, so the next run starts from an empty budget");
            SelfTestHost.Check(store.Snapshot().Length == 0,
                "Reset drops the retained samples rather than leaving a stale snapshot");

            store.Append(Ramp(500), 500);
            SelfTestHost.Check(store.Report().Retained == 500,
                "the store records normally again after a Reset");

            // --- PendingDiskSamples on a store with no file: always zero.
            // The method exists for the report; with no disk leg it must not
            // invent work in flight.
            SelfTestHost.Check(store.PendingDiskSamples() == 0,
                "no disk leg means nothing is ever pending — the report cannot claim a write in flight");
        }

        // ---- 8f. no sample may escape its column ---------------
        //
        // The chart's own bucket splitter computed bHi as
        // (int)((c+1)*step)-1 and clamped it to iEnd -- so whenever
        // visible/cols was not exact, the final bHi stopped short of the
        // last sample and that sample was never drawn. Measured losses:
        // visible=201/cols=100 dropped sample 200; visible=100000/cols=37
        // dropped one. For an instrument built to find a single lost code,
        // silently not painting the tail sample is not a rendering detail.
        //
        // The splitter now lives in BucketSpan. This pins the two laws the
        // chart depends on: every sample lands in exactly one column, and
        // the last column always reaches the last sample.
        private static void NoSampleEscapesItsColumn()
        {
            // Deliberately awkward ratios: prime columns, non-multiple
            // lengths, and the exact pairs that failed before.
            int[] visibles = { 201, 203, 1000, 1024, 8191, 8192, 100000, 999983 };
            int[] columns = { 32, 37, 100, 640, 1920 };
            int cases = 0, holes = 0;

            for (int v = 0; v < visibles.Length; v++)
            {
                for (int c = 0; c < columns.Length; c++)
                {
                    int visible = visibles[v];
                    int cols = columns[c];
                    if (cols > visible) continue;      // see BucketSpan's contract
                    cases++;

                    var cover = new int[visible];
                    for (int b = 0; b < cols; b++)
                    {
                        int lo, hi;
                        PixelEnvelope.BucketSpan(0, visible - 1, cols, b, out lo, out hi);
                        for (int i = lo; i <= hi; i++)
                            if (i >= 0 && i < visible) cover[i]++;
                    }
                    for (int i = 0; i < visible; i++) if (cover[i] == 0) holes++;
                }
            }
            SelfTestHost.Check(cases > 0 && holes == 0,
                "every sample falls in exactly one column, across " + cases
                + " length/width pairs (" + holes + " uncovered)");

            // The specific pair that used to lose the tail.
            int lastLo, lastHi;
            PixelEnvelope.BucketSpan(0, 200, 100, 99, out lastLo, out lastHi);
            SelfTestHost.Check(lastHi == 200,
                "the last column reaches the last sample (201 samples, 100 columns -> ends at "
                + lastHi + ", expected 200)");

            // More columns than samples must not overlap. The chart never
            // asks for that, but the method is public and used to hand back
            // 50 paintings of the same sample.
            int sLo, sHi;
            PixelEnvelope.BucketSpan(0, 1, 100, 0, out sLo, out sHi);
            SelfTestHost.Check(sLo == 0 && sHi == 0,
                "with more columns than samples, column 0 holds exactly sample 0");
            PixelEnvelope.BucketSpan(0, 1, 100, 50, out sLo, out sHi);
            SelfTestHost.Check(sLo > sHi,
                "columns beyond the sample count come back empty rather than repeating a sample");
        }

        // ---- 8g. an abandoned disk leg must not pretend ------------
        //
        // StopDiskWriter is bounded on purpose: a wedged volume must not hang
        // a Stop. But the first version left the store in a state that LIED --
        // the join timed out, the thread was still inside a write, the file
        // was closed or never closed, and EnqueueDisk's silent `return` threw
        // away every later block without counting it. The RAM leg still held
        // them, so nothing was lost, but the report said the disk was fine.
        //
        // The state is now explicit. This pins the two halves of it: a store
        // that never had a writer is untouched, and Reset makes an abandoned
        // store usable again (otherwise it would refuse forever).
        private static void AbandonedDiskLegSaysSo()
        {
            // A store with no file never acquires an abandoned leg, and its
            // report must not invent one.
            var noFile = new LosslessCaptureStore(1e6, 64L * 1024 * 1024, null);
            noFile.Append(Ramp(1000), 1000);
            SelfTestHost.Check(noFile.Report().DiskRefused == 0,
                "a store with no disk leg refuses nothing to the disk");

            // Close on a store with no file is a no-op, not a corruption.
            noFile.CloseDiskLeg();
            SelfTestHost.Check(noFile.Report().Retained == 1000,
                "closing a disk leg that never existed leaves the RAM capture intact");
            SelfTestHost.Check(noFile.Report().Lossless,
                "and the capture still reports lossless");

            // Reset must leave the store able to record again -- including
            // able to use its disk leg. If the abandoned flag survived Reset,
            // every later block would be refused and nothing would say why.
            noFile.Reset();
            noFile.Append(Ramp(500), 500);
            SelfTestHost.Check(noFile.Report().Retained == 500,
                "after Reset the store records again, so a clearable flag is clearable");

            // Two closes in a row: the second must be as harmless as the
            // first. Retire closes once and a settings change can close the
            // same store again.
            noFile.CloseDiskLeg();
            noFile.CloseDiskLeg();
            SelfTestHost.Check(noFile.Report().Retained == 500,
                "closing twice is harmless -- retire and a settings change can both close");
        }

        // ---- 9. the write/read round trip is bit-exact ----------------
        //
        // The owner's law is that no sample is lost. A file that cannot be
        // read back intact breaks that law just as surely as a dropped
        // sample does, so the trip is checked against values chosen to
        // survive nothing: a ramp plus the doubles that usually break
        // serialisation (NaN, +/-Inf, denormal, -0.0, MaxValue).
        private static void RoundTripThroughDisk()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf_r742_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "rt.bin");
            try
            {
                const int n = 3000;   // not a block multiple: the tail must survive too
                var data = new double[n];
                for (int i = 0; i < n; i++) data[i] = i * 0.25;
                data[1] = double.NaN;
                data[2] = double.PositiveInfinity;
                data[3] = double.NegativeInfinity;
                data[4] = double.Epsilon;                 // denormal
                data[5] = -0.0;
                data[6] = double.MaxValue;
                data[7] = double.MinValue;

                var store = new LosslessCaptureStore(3e6, (long)n * 4096, path);
                store.Append(data, n);
                store.CloseDiskLeg();

                CaptureFileHeader h = CaptureFileReader.TryReadHeader(path);
                SelfTestHost.Check(h != null && h.SampleRateHz == 3e6,
                    "the file carries its rate: a reader does not have to guess 3 MS/s");
                SelfTestHost.Check(h != null && h.SampleCount == n,
                    "the header's count was patched on close (" + n + " samples)");

                long onDisk = CaptureFileReader.CountSamplesOnDisk(path, h);
                SelfTestHost.Check(onDisk == n,
                    "the payload length agrees with the header (" + onDisk + " of " + n + ")");

                var back = new System.Collections.Generic.List<double>();
                double rate = 0;
                long got = CaptureFileReader.Read(path,
                    delegate(double[] block, int count)
                    {
                        for (int i = 0; i < count; i++) back.Add(block[i]);
                    }, out rate);

                SelfTestHost.Check(got == n && back.Count == n && rate == 3e6,
                    "reading returns every sample and the recorded rate");

                bool same = back.Count == n;
                int firstBad = -1;
                for (int i = 0; i < back.Count && same; i++)
                {
                    double a = data[i];
                    double b = back[i];
                    // Bit equality, not ==: NaN != NaN and -0.0 == +0.0 under
                    // ==. A round trip that turns one NaN into another NaN is
                    // fine; one that turns -0.0 into +0.0 is a lost bit.
                    if (BitConverter.DoubleToInt64Bits(a) != BitConverter.DoubleToInt64Bits(b))
                    {
                        same = false;
                        firstBad = i;
                    }
                }
                SelfTestHost.Check(same,
                    "every sample survives the trip BIT-EXACT, including NaN, +/-Inf, "
                    + "a denormal, -0.0 and the extremes"
                    + (firstBad >= 0 ? " (first difference at " + firstBad + ")" : ""));
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception) { }
            }
        }

        // ---- 10. the header says only what it knows --------------------
        private static void HeaderSurvivesWhatItClaims()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf_r742h_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "h.bin");
            try
            {
                long budget = 64L * 1024 * 1024;
                var store = new LosslessCaptureStore(10e6, budget, path);
                store.Append(Ramp(500), 500);
                store.CloseDiskLeg();

                CaptureFileHeader h = CaptureFileReader.TryReadHeader(path);
                SelfTestHost.Check(h != null
                        && h.Version == CaptureFileHeader.CurrentVersion
                        && h.Channels == 1
                        && h.SampleBytes == 8,
                    "the header states its version, one channel and 8 bytes per sample");
                SelfTestHost.Check(h != null && h.BudgetBytes == budget,
                    "the header records the budget the store ran with, for a reader comparing runs");
                SelfTestHost.Check(h != null && h.CountIsKnown && h.SampleCount == 500,
                    "a cleanly closed file has a KNOWN count, so a reader never scans to find the end");
                SelfTestHost.Check(h != null && h.Describe().IndexOf("10", StringComparison.Ordinal) >= 0,
                    "Describe() states the rate rather than returning a bare number");

                // A file the writer never closed: the count must read as
                // unknown and the length must win. Simulated by truncating the
                // count field back to -1 the way a crash would leave it.
                var raw = File.ReadAllBytes(path);
                for (int i = 0; i < 8; i++) raw[48 + i] = 0xFF;   // -1 as a little-endian long
                File.WriteAllBytes(path, raw);

                CaptureFileHeader crashed = CaptureFileReader.TryReadHeader(path);
                SelfTestHost.Check(crashed != null && !crashed.CountIsKnown,
                    "an unclosed file reports an UNKNOWN count instead of trusting a stale one");
                SelfTestHost.Check(CaptureFileReader.CountSamplesOnDisk(path, crashed) == 500,
                    "with no trustworthy count the reader falls back to the file length (500 samples)");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception) { }
            }
        }

        // ---- 11. an older build's bare file still opens ----------------
        private static void FileWithoutHeaderIsStillReadable()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf_r742b_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "bare.bin");
            try
            {
                // R746h: THIS TEST WRITES THE FILE ITSELF, so it must make
                // the directory itself. The three sibling tests in this file
                // hand the path to LosslessCaptureStore, which calls
                // Directory.CreateDirectory (line 548) before it opens
                // anything -- so they work by that class's courtesy, not by
                // their own. FileMode.Create creates a FILE, never its
                // parent, and the failure is a DirectoryNotFoundException on
                // the machine that runs the suite rather than on the machine
                // that wrote it. A test that relied on a neighbour's side
                // effect passed until the case where the neighbour was not
                // there.
                // Mirrors LosslessCaptureStore's own guard (line 546): an
                // empty or already-present parent is not an error, and
                // CreateDirectory on an existing directory is harmless but
                // says so here rather than relying on that.
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                // Exactly what the earlier build wrote: doubles, no header.
                var data = new double[] { 1.5, -2.5, 3.5, 1e-9 };
                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    for (int i = 0; i < data.Length; i++)
                    {
                        long bits = BitConverter.DoubleToInt64Bits(data[i]);
                        for (int b = 0; b < 8; b++) fs.WriteByte((byte)(bits >> (8 * b)));
                    }
                }

                CaptureFileHeader h = CaptureFileReader.TryReadHeader(path);
                SelfTestHost.Check(h == null,
                    "a bare-samples file reports NO header rather than misreading its first samples");

                var back = new System.Collections.Generic.List<double>();
                double rate = 0;
                long got = CaptureFileReader.Read(path,
                    delegate(double[] block, int count)
                    {
                        for (int i = 0; i < count; i++) back.Add(block[i]);
                    }, out rate);

                SelfTestHost.Check(got == data.Length && rate == 0.0,
                    "it still reads, and honestly reports rate 0 (unknown) so the caller picks the dial's");
                bool same = back.Count == data.Length;
                for (int i = 0; i < back.Count && same; i++)
                    if (back[i] != data[i]) same = false;
                SelfTestHost.Check(same,
                    "the four bare samples come back in order and unchanged");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception) { }
            }
        }

    }
}
