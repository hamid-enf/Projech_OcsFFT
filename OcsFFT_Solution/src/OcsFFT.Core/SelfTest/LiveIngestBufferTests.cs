// =====================================================================
// R588 — LiveIngestBuffer battery (his order: «از بافر حلقوی بیا به double
// buffer یا حتی triple buffer … تأخیر در نمایش مهم نیست، از دست رفتن دیتا
// مهمه»).
//
// EVERY EXPECTED VALUE IN THIS FILE WAS MEASURED, NOT GUESSED.
// tools/mirrors/mirror_r588_live_ingest.py transcribes the same semantics
// in Python and EXECUTES these scenarios; the numbers below are its
// printed output. That is the deliberate fix for the pattern that cost
// the last several rounds — witnesses written by eye in a sandbox with no
// C# compiler, then failing on ENF's bench (6283/8, 6288/3, 6325/2 ...).
// If this battery and the mirror ever disagree, the mirror is the one that
// actually ran: re-run it before touching the product code.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class LiveIngestBufferTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Live ingest triple buffer (R588)");

            DeclaredShape();
            LosslessRoundTrip();
            SeamPlacement();
            GrowInsteadOfDrop();
            HonestCeiling();
            ResetSemantics();
            InterleavedFuzz();
            DefaultsAreUsable();
            RefusalDeclaresItsHole();                 // R611
            RefusalDeclaresItsHoleAtAnotherShape();   // R611
            PressureFuzz();                           // R645
            GapLengthSurvivesTheBuffer();             // R667 (B05)
            RefusalMeasuresItsOwnHole();              // R667 (B05)
            ZeroAllocU16WritePreservesWordsAndGaps();
        }

        private static void ZeroAllocU16WritePreservesWordsAndGaps()
        {
            var b = new LiveIngestBuffer(1 << 20, 64, 3);
            var u16First = new ushort[] { 0x0001, 0x0002, 0x007F, 0x8001 };
            var u16Second = new ushort[] { 0x0010, 0x0020 };
            long r1 = b.WriteU16(u16First, u16First.Length, true, LogicGap.Unknown);
            long r2 = b.WriteU16(u16Second, u16Second.Length, true, 128);
            b.Flush();
            var delivered = new List<uint>();
            long seenGap = LogicGap.Unknown;
            b.DrainTo(delegate(uint[] w, int c, bool seam, long missing)
            {
                for (int i = 0; i < c; i++) delivered.Add(w[i]);
                if (seam && LogicGap.IsKnown(missing)) seenGap = missing;
            });
            SelfTestHost.Check(r1 == 0 && r2 == 0 && delivered.Count == 6 && seenGap == 128
                && delivered[0] == 0x0001u && delivered[3] == 0x8001u && delivered[5] == 0x0020u,
                "LiveIngestBuffer.WriteU16 preserves 16-bit samples and measured seams without intermediate array");
        }

        // --- R667 (B05): the seam carries its LENGTH ---------------------
        // The board counts the samples it dropped. R647 gave LiveRecord a
        // 64-bit MarkNextAppendDiscontinuous for exactly that number. The
        // buffer in between described a seam with one bool, so the count
        // died here and every seam reached the record as "unknown length".
        private static void GapLengthSurvivesTheBuffer()
        {
            var b = new LiveIngestBuffer(1 << 20, 64, 3);

            b.Write(Ramp(0, 40), 40, true, LogicGap.Unknown);   // start of record
            b.Write(Ramp(40, 40), 40, false);                   // continuous
            b.Write(Ramp(900, 40), 40, true, 820);              // a MEASURED hole
            b.Flush();

            var seams = new List<bool>();
            var gaps = new List<long>();
            b.DrainTo(delegate(uint[] w, int c, bool seam, long missing)
            {
                seams.Add(seam);
                gaps.Add(missing);
            });

            SelfTestHost.Check(seams.Count >= 2 && gaps.Count == seams.Count,
                "R667 (B05): every drained block reports a seam flag and a gap length",
                "blocks=" + seams.Count.ToString(CultureInfo.InvariantCulture)
                + " gaps=" + gaps.Count.ToString(CultureInfo.InvariantCulture));

            long measured = LogicGap.Unknown;
            int measuredSeams = 0;
            for (int i = 0; i < seams.Count; i++)
            {
                if (!seams[i])
                {
                    SelfTestHost.Check(gaps[i] == LogicGap.Unknown,
                        "R667 (B05): a continuous block never claims a gap length",
                        "block " + i.ToString(CultureInfo.InvariantCulture)
                        + " reported " + gaps[i].ToString(CultureInfo.InvariantCulture));
                }
                else if (LogicGap.IsKnown(gaps[i]))
                {
                    measured = gaps[i];
                    measuredSeams++;
                }
            }

            SelfTestHost.Check(measuredSeams == 1 && measured == 820,
                "R667 (B05): the 820-sample hole the producer measured arrives intact",
                "measuredSeams=" + measuredSeams.ToString(CultureInfo.InvariantCulture)
                + " value=" + measured.ToString(CultureInfo.InvariantCulture));

            // The three-argument drain is still legal and still blind, so a
            // consumer that does not care is not forced to change.
            var b2 = new LiveIngestBuffer(1 << 20, 64, 3);
            b2.Write(Ramp(0, 8), 8, true, 99);
            b2.Flush();
            long delivered = b2.DrainTo(delegate(uint[] w, int c, bool seam) { });
            SelfTestHost.Check(delivered == 8,
                "R667 (B05): the gap-blind drain overload still delivers every sample",
                "delivered=" + delivered.ToString(CultureInfo.InvariantCulture));

            bool rejected = false;
            try { b2.Write(Ramp(0, 4), 4, false, 50); }
            catch (ArgumentException) { rejected = true; }
            SelfTestHost.Check(rejected,
                "R667 (B05): a measured gap handed to a CONTINUOUS write is refused, "
                + "because a block with no seam has no hole to describe", "");

            bool negative = false;
            try { b2.Write(Ramp(0, 4), 4, true, -7); }
            catch (ArgumentOutOfRangeException) { negative = true; }
            SelfTestHost.Check(negative,
                "R667 (B05): a gap length below LogicGap.Unknown is refused rather than stored", "");
        }

        // The buffer's OWN refusals are holes it measured exactly: it knows
        // how many samples it turned away. Those seams were Unknown too.
        private static void RefusalMeasuresItsOwnHole()
        {
            // Budget deliberately small: 2 blocks of 16 samples in flight.
            var b = new LiveIngestBuffer(16 * 4 * 2, 16, 2);

            long refused = 0;
            for (int i = 0; i < 40; i++) refused += b.Write(Ramp((uint)(i * 16), 16), 16, false);
            b.Flush();

            SelfTestHost.Check(refused > 0,
                "R667 (B05): the pressure fixture really did force refusals",
                "refused=" + refused.ToString(CultureInfo.InvariantCulture));

            long reported = 0;
            bool anySeam = false;
            b.DrainTo(delegate(uint[] w, int c, bool seam, long missing)
            {
                if (seam && LogicGap.IsKnown(missing)) { reported += missing; anySeam = true; }
            });

            // R675: THE DRAIN SCHEDULE IS PART OF THE FIXTURE, and the old one
            // could not surface the answer it was asking for.
            //
            // The budget here is two blocks. Flush() publishes by handing the
            // fill block over and taking a replacement, so it FAILS whenever
            // the ready queue is still holding the budget -- that is designed
            // behaviour, documented on PublishFill. The old fixture wrote four
            // more blocks (re-filling the budget), flushed ONCE and drained
            // ONCE, so the block carrying the measured hole never reached the
            // ready queue and the test read reported=0 against refused=608.
            //
            // The buffer was right the whole time: _pendingMissing accumulates
            // across every refusal and is handed to the next seam block, and
            // the early return on a failed publish deliberately does NOT clear
            // it. What was missing was a drain between the write and the
            // flush, so the budget has room to accept the hand-over.
            //
            // Bounded, because a pump that loops until it is happy cannot fail.
            for (int attempt = 0; attempt < 8 && !anySeam; attempt++)
            {
                b.Write(Ramp((uint)(attempt * 16), 16), 16, false);
                b.DrainTo(delegate(uint[] w, int c, bool seam, long missing)
                {
                    if (seam && LogicGap.IsKnown(missing)) { reported += missing; anySeam = true; }
                });
                b.Flush();
                b.DrainTo(delegate(uint[] w, int c, bool seam, long missing)
                {
                    if (seam && LogicGap.IsKnown(missing)) { reported += missing; anySeam = true; }
                });
            }

            // EXACTLY the hole, not merely no more than it. The buffer counts
            // every refused sample into one running total and hands the whole
            // of it to the first seam that gets published, so "<= refused"
            // was leaving the real guarantee untested -- a buffer that
            // reported a single sample would have satisfied it.
            SelfTestHost.Check(anySeam && reported == refused,
                "R667 (B05): a refusal declares the SIZE of the hole it made, "
                + "exactly -- every refused sample is accounted for in the seam",
                "reported=" + reported.ToString(CultureInfo.InvariantCulture)
                + " refused=" + refused.ToString(CultureInfo.InvariantCulture));
        }

        // --- 1. declared shape -----------------------------------------
        private static void DeclaredShape()
        {
            // mirror: HardBudgetBytes=192, HardBudgetSamples=48,
            //         AllocatedBlocks=3
            var b = new LiveIngestBuffer(0, 16, 3);   // budget below the floor

            SelfTestHost.Check(b.HardBudgetBytes == 16 * 4 * 3,
                "R588: a sub-floor in-flight budget is raised to hold the staging blocks",
                "asked 0 -> " + b.HardBudgetBytes + " bytes (expected 192)");

            SelfTestHost.Check(b.HardBudgetSamples == 48,
                "R588: the budget converts at the 4 bytes/sample unit law",
                "192 bytes -> " + b.HardBudgetSamples + " samples");

            SelfTestHost.Check(b.AllocatedBlocks == 3,
                "R588: triple buffering pre-allocates exactly three blocks",
                "AllocatedBlocks = " + b.AllocatedBlocks);

            SelfTestHost.Check(b.ReadyBlocks == 0 && b.PendingSamples == 0
                    && b.TotalWritten == 0 && b.RefusedSamples == 0,
                "R588: nothing is pending or lost before the first write",
                "ready 0, pending 0, written 0, dropped 0");

            SelfTestHost.Check(b.BlockSamples == 16,
                "R588: the block size is the declared one",
                "BlockSamples = " + b.BlockSamples);

            // A request for a single buffer is refused: double is the floor.
            var floored = new LiveIngestBuffer(1 << 20, 16, 1);
            SelfTestHost.Check(floored.AllocatedBlocks == 2,
                "R588: asking for one staging block still yields double buffering",
                "AllocatedBlocks = " + floored.AllocatedBlocks);

            var tiny = new LiveIngestBuffer(1 << 20, 4, 3);
            SelfTestHost.Check(tiny.BlockSamples == LiveIngestBuffer.MinBlockSamples,
                "R588: an undersized block is raised to the declared minimum",
                "asked 4 -> " + tiny.BlockSamples);
        }

        // --- 2. lossless round trip ------------------------------------
        private static void LosslessRoundTrip()
        {
            // mirror: 100 samples at block=16 -> 6 ready before flush,
            //         7 after, 7 segments, seams [T,F,F,F,F,F,F]
            var b = new LiveIngestBuffer(1 << 20, 16, 3);
            uint[] src = Ramp(0, 100);

            b.Write(src, 100, true);
            SelfTestHost.Check(b.ReadyBlocks == 6,
                "R588: a 100-sample write fills six 16-sample blocks before any flush",
                "ReadyBlocks = " + b.ReadyBlocks);
            SelfTestHost.Check(b.PendingSamples == 100,
                "R588: every written sample is accounted as pending",
                "PendingSamples = " + b.PendingSamples);

            b.Flush();
            SelfTestHost.Check(b.ReadyBlocks == 7,
                "R588: Flush publishes the partially filled block",
                "ReadyBlocks = " + b.ReadyBlocks);

            var got = new List<uint>();
            var seams = new List<bool>();
            long delivered = b.DrainTo(delegate(uint[] words, int count, bool isSeam)
            {
                for (int i = 0; i < count; i++) got.Add(words[i]);
                seams.Add(isSeam);
            });

            SelfTestHost.Check(delivered == 100 && got.Count == 100,
                "R588: the consumer receives exactly what was written",
                "delivered " + delivered + ", received " + got.Count);

            SelfTestHost.Check(SameRamp(got, 0),
                "R588: samples arrive in order, exactly once, with no splice",
                "0..99 in sequence");

            SelfTestHost.Check(seams.Count == 7,
                "R588: the run is delivered as seven contiguous segments",
                "segments = " + seams.Count);

            bool onlyFirstIsSeam = seams[0];
            for (int i = 1; i < seams.Count; i++) if (seams[i]) onlyFirstIsSeam = false;
            SelfTestHost.Check(onlyFirstIsSeam,
                "R588: only the first segment is a seam -- a block boundary is not a gap",
                "seams[0]=true, the rest false");

            SelfTestHost.Check(b.PendingSamples == 0 && b.TotalDrained == 100
                    && b.RefusedSamples == 0,
                "R588: recycling clears the backlog and nothing was lost",
                "pending 0, drained 100, dropped 0");
        }

        // --- 3. seam placement -----------------------------------------
        private static void SeamPlacement()
        {
            // mirror: segments [(8,True),(4,True)]
            var b = new LiveIngestBuffer(1 << 20, 16, 3);
            b.Write(Fill(4, 1u), 4, true);     // seam, partial block
            b.Write(Fill(4, 2u), 4, false);    // continues the SAME block
            b.Write(Fill(4, 3u), 4, true);     // reported gap -> new segment
            b.Flush();

            var lengths = new List<int>();
            var seams = new List<bool>();
            var first = new List<uint>();
            b.DrainTo(delegate(uint[] words, int count, bool isSeam)
            {
                lengths.Add(count);
                seams.Add(isSeam);
                if (lengths.Count == 1) for (int i = 0; i < count; i++) first.Add(words[i]);
            });

            SelfTestHost.Check(lengths.Count == 2,
                "R588: a mid-stream gap splits the run into two segments",
                "segments = " + lengths.Count);

            SelfTestHost.Check(lengths[0] == 8 && lengths[1] == 4,
                "R588: continuous writes coalesce; the gap starts a fresh block",
                "lengths = " + lengths[0] + ", " + lengths[1]);

            SelfTestHost.Check(seams[0] && seams[1],
                "R588: both the arm and the post-gap segment are marked discontinuous",
                "seams = true, true");

            bool payload = first.Count == 8
                && first[0] == 1u && first[3] == 1u
                && first[4] == 2u && first[7] == 2u;
            SelfTestHost.Check(payload,
                "R588: the coalesced segment keeps both writes in order",
                "1,1,1,1,2,2,2,2");
        }

        // --- 4. grow instead of drop (the whole point) ------------------
        private static void GrowInsteadOfDrop()
        {
            // mirror: budget 640 B, write 128 samples with the consumer
            //         asleep -> dropped 0, growth 5, allocated 8, peak 128
            var b = new LiveIngestBuffer(16 * 4 * 10, 16, 3);

            SelfTestHost.Check(b.HardBudgetBytes == 640,
                "R588: the in-flight budget is the declared one",
                "HardBudgetBytes = " + b.HardBudgetBytes);

            b.Write(Ramp(0, 16 * 8), 16 * 8, true);   // consumer never runs

            SelfTestHost.Check(b.RefusedSamples == 0,
                "R588: a stalled consumer costs RAM, never samples -- his order",
                "RefusedSamples = " + b.RefusedSamples);

            SelfTestHost.Check(b.TotalWritten == 128,
                "R588: all 128 samples were accepted while the consumer slept",
                "TotalWritten = " + b.TotalWritten);

            SelfTestHost.Check(b.GrowthEvents == 5,
                "R588: the pool grew past its three-block floor instead of dropping",
                "GrowthEvents = " + b.GrowthEvents);

            SelfTestHost.Check(b.AllocatedBlocks == 8,
                "R588: growth is bounded and countable",
                "AllocatedBlocks = " + b.AllocatedBlocks);

            SelfTestHost.Check(b.PeakPendingSamples == 128,
                "R588: the peak backlog is reported honestly for budget sizing",
                "PeakPendingSamples = " + b.PeakPendingSamples);

            SelfTestHost.Check(!b.BudgetExhausted,
                "R588: growing is not exhaustion -- the flag stays clear",
                "BudgetExhausted = false");
        }

        // --- 5. the ceiling is honest, never silent ---------------------
        private static void HonestCeiling()
        {
            // mirror: budget 256 B (64 samples); offer 160 -> accept 64,
            //         refuse 96, refusals 1, ready 3, pending 64
            var b = new LiveIngestBuffer(16 * 4 * 4, 16, 3);

            SelfTestHost.Check(b.HardBudgetSamples == 64,
                "R588: a 256-byte in-flight budget holds 64 samples",
                "HardBudgetSamples = " + b.HardBudgetSamples);

            long refused = b.Write(Ramp(0, 160), 160, true);

            SelfTestHost.Check(refused == 96,
                "R588: past the ceiling the write refuses instead of growing without bound",
                "refused = " + refused);

            SelfTestHost.Check(b.TotalWritten == 64,
                "R588: exactly the budget was accepted",
                "TotalWritten = " + b.TotalWritten);

            SelfTestHost.Check(b.TotalWritten + b.RefusedSamples == 160,
                "R588: accepted plus refused accounts for every offered sample",
                b.TotalWritten + " + " + b.RefusedSamples + " = 160");

            SelfTestHost.Check(b.RefusedSamples == refused && b.BudgetRefusals == 1,
                "R588: the refusal is counted once and reported, never silent",
                "dropped " + b.RefusedSamples + ", refusals " + b.BudgetRefusals);

            SelfTestHost.Check(b.BudgetExhausted,
                "R588: exhaustion raises the flag the status line must print",
                "BudgetExhausted = true");

            SelfTestHost.Check(b.ReadyBlocks == 3 && b.PendingSamples == 64,
                "R588: the in-flight set sits exactly on the ceiling",
                "ready " + b.ReadyBlocks + ", pending " + b.PendingSamples);

            // The stream recovers once the consumer catches up.
            b.DrainTo(delegate(uint[] w, int c, bool s) { });
            long after = b.Write(Ramp(0, 16), 16, false);
            SelfTestHost.Check(after == 0,
                "R588: the stream recovers once the backlog clears",
                "refused after drain = " + after);
        }

        // --- 6. reset ---------------------------------------------------
        private static void ResetSemantics()
        {
            var b = new LiveIngestBuffer(1 << 20, 16, 3);
            b.Write(Ramp(0, 40), 40, true);
            b.Flush();
            b.Reset();

            SelfTestHost.Check(b.PendingSamples == 0 && b.ReadyBlocks == 0
                    && b.TotalWritten == 0 && b.TotalDrained == 0
                    && b.RefusedSamples == 0 && b.GrowthEvents == 0,
                "R588: Reset forgets the backlog and every counter",
                "all zero");

            b.Write(Fill(3, 7u), 3, false);   // note: isDiscontinuity = FALSE
            b.Flush();
            var seams = new List<bool>();
            b.DrainTo(delegate(uint[] w, int c, bool s) { seams.Add(s); });

            SelfTestHost.Check(seams.Count == 1 && seams[0],
                "R588: the first block after a Reset always begins a segment, "
                    + "even when the caller does not say so",
                "seams = [true]");
        }

        // --- 7. interleaved fuzz (invariants only, no magic numbers) ----
        private static void InterleavedFuzz()
        {
            var rng = new Random(588);
            var b = new LiveIngestBuffer(1 << 22, 64, 3);
            var got = new List<uint>();
            uint next = 0;
            long offered = 0;

            for (int iter = 0; iter < 2000; iter++)
            {
                int n = rng.Next(1, 201);
                var chunk = new uint[n];
                for (int i = 0; i < n; i++) chunk[i] = next++;
                offered += n;
                b.Write(chunk, n, false);
                if (rng.NextDouble() < 0.3)
                {
                    b.DrainTo(delegate(uint[] w, int c, bool s)
                    {
                        for (int i = 0; i < c; i++) got.Add(w[i]);
                    });
                }
            }
            b.Flush();
            b.DrainTo(delegate(uint[] w, int c, bool s)
            {
                for (int i = 0; i < c; i++) got.Add(w[i]);
            });

            SelfTestHost.Check(got.Count == offered,
                "R588: 2000 interleaved writes and drains deliver every sample",
                "offered " + offered + ", received " + got.Count);

            SelfTestHost.Check(SameRamp(got, 0),
                "R588: the fuzz never reorders, duplicates or splices",
                "monotonic 0.." + (offered - 1));

            SelfTestHost.Check(b.RefusedSamples == 0,
                "R588: no drop across the fuzz",
                "RefusedSamples = " + b.RefusedSamples);

            SelfTestHost.Check(b.TotalWritten == offered && b.TotalDrained == offered,
                "R588: the counters agree with the payload",
                "written " + b.TotalWritten + ", drained " + b.TotalDrained);
        }

        // --- 8. the shipping defaults are actually usable ---------------
        private static void DefaultsAreUsable()
        {
            var b = new LiveIngestBuffer();

            SelfTestHost.Check(LiveIngestBuffer.DefaultStagingBlocks == 3,
                "R588: the shipping default is triple buffering",
                "DefaultStagingBlocks = " + LiveIngestBuffer.DefaultStagingBlocks);

            SelfTestHost.Check(b.BlockSamples == LiveIngestBuffer.DefaultBlockSamples
                    && LiveIngestBuffer.DefaultBlockSamples == (1 << 18),
                "R588: the default block is 256 Ki samples = 1 MB",
                "BlockSamples = " + b.BlockSamples);

            SelfTestHost.Check(b.HardBudgetBytes == LiveIngestBuffer.DefaultHardBudgetBytes
                    && LiveIngestBuffer.DefaultHardBudgetBytes == 512L * 1024 * 1024,
                "R588: the default in-flight budget is 512 MB",
                "HardBudgetBytes = " + b.HardBudgetBytes);

            // At the board's fastest logic rate (20 MS/s Max-Perf, 4 B/sample
            // = 80 MB/s) the default budget absorbs a consumer stall of:
            double stallSeconds = b.HardBudgetBytes / (20.0e6 * 4.0);
            SelfTestHost.Check(stallSeconds > 6.0,
                "R588: the default budget absorbs a multi-second UI stall at 20 MS/s",
                stallSeconds.ToString("0.0") + " s of slack");

            SelfTestHost.Check(b.AllocatedBlocks == 3 && b.PendingSamples == 0,
                "R588: the default constructor pre-allocates 3 MB and nothing more",
                "AllocatedBlocks = " + b.AllocatedBlocks);

            string line = b.Describe();
            SelfTestHost.Check(!string.IsNullOrEmpty(line) && line.IndexOf("no sample lost") >= 0,
                "R588: the status line states the loss position out loud",
                line);
        }

        // ==============================================================
        // R611 - the bug behind "the decode is nonsense above 2 MS/s".
        //
        // When the hard budget refused samples they were COUNTED and
        // thrown away, and the next accepted samples were appended as
        // though they continued the previous ones. The record spliced two
        // non-adjacent instants with no seam between them, the planner saw
        // one contiguous run, no window boundary landed on the hole, and a
        // decoder read a bit cell that was half from before the gap and
        // half from after.
        //
        // It scaled with sample rate because the budget only refuses when
        // the consumer cannot keep up: rare at 2 MS/s, common at 5, nearly
        // continuous at 10. The decoders were never at fault.
        //
        // EVERY NUMBER BELOW WAS EXECUTED IN mirror_r588_live_ingest.py,
        // including a control run with the fix removed that produces
        // IsSeam=false - the exact defect, reproduced on demand.
        // ==============================================================
        private static void RefusalDeclaresItsHole()
        {
            // 64 KB budget, 1024-sample blocks, 2 staging slots: the mirror
            // exhausts this on the 17th write of 1024 and refuses 1024.
            var b = new LiveIngestBuffer(64L * 1024, 1024, 2);

            long refused = 0;
            int writes = 0;
            while (writes < 500 && refused == 0)
            {
                refused += b.Write(Ramp((uint)(writes * 1024), 1024), 1024, false);
                writes++;
            }
            SelfTestHost.Check(refused > 0,
                "R611: the fixture really does exhaust the ingest budget",
                "refused=" + refused.ToString(CultureInfo.InvariantCulture)
                    + " after " + writes.ToString(CultureInfo.InvariantCulture) + " writes");

            // Drain to EMPTY. Flush can fail while the budget is still full,
            // so alternate - this is how a real consumer recovers, and the
            // mirror does exactly the same.
            for (int i = 0; i < 10; i++)
            {
                b.DrainTo(delegate(uint[] w, int n, bool seam) { });
                b.Flush();
            }
            b.DrainTo(delegate(uint[] w, int n, bool seam) { });

            var seams = new List<bool>();
            b.Write(Fill(512, 0xABCDu), 512, false);
            b.Flush();
            b.DrainTo(delegate(uint[] w, int n, bool seam) { seams.Add(seam); });

            SelfTestHost.Check(seams.Count == 1 && seams[0],
                "R611: samples accepted after a refusal open a NEW segment - "
                + "a hole the record cannot see is a hole the decoder reads straight through",
                "blocks=" + seams.Count.ToString(CultureInfo.InvariantCulture)
                    + " firstIsSeam=" + (seams.Count > 0 ? seams[0].ToString() : "n/a"));
        }

        // The same law at a second shape, because a law that only holds at
        // one block size is a coincidence. Counting a loss is not the same
        // as declaring one - and this is the third time that exact defect
        // has turned up: the frame encoder (R606), the board's push gap
        // (R610), and now the host's own buffer.
        private static void RefusalDeclaresItsHoleAtAnotherShape()
        {
            var b = new LiveIngestBuffer(32L * 1024, 512, 2);
            long refused = 0;
            int writes = 0;
            while (writes < 500 && refused == 0)
            {
                refused += b.Write(Fill(512, (uint)writes), 512, false);
                writes++;
            }
            SelfTestHost.Check(refused > 0 && b.BudgetRefusals > 0 && b.BudgetExhausted,
                "R611: a refusal is counted - it always was, and that was the trap",
                "refused=" + refused.ToString(CultureInfo.InvariantCulture)
                    + " refusals=" + b.BudgetRefusals.ToString(CultureInfo.InvariantCulture));

            for (int i = 0; i < 10; i++)
            {
                b.DrainTo(delegate(uint[] w, int n, bool seam) { });
                b.Flush();
            }
            b.DrainTo(delegate(uint[] w, int n, bool seam) { });

            var seams = new List<bool>();
            b.Write(Fill(256, 0x5A5Au), 256, false);
            b.Flush();
            b.DrainTo(delegate(uint[] w, int n, bool seam) { seams.Add(seam); });

            SelfTestHost.Check(seams.Count == 1 && seams[0],
                "R611: ...and now it is also DECLARED, which is the part that mattered",
                "blocks=" + seams.Count.ToString(CultureInfo.InvariantCulture)
                    + " firstIsSeam=" + (seams.Count > 0 ? seams[0].ToString() : "n/a"));
        }

        // --- 11. R645: the fuzz, but under real pressure ----------------
        // The R588 fuzz asserts RefusedSamples == 0 — a 4 MB budget against
        // 64-sample blocks never once reaches the refusal path, so R611's
        // law has only ever been exercised by two hand-built single-refusal
        // cases, never under load. This one refuses 15,728 samples in 166
        // separate refusals and tears 47 holes.
        //
        // The chunk sizes come from an LCG spelled out below instead of
        // System.Random: the mirror has to generate the IDENTICAL sequence
        // in Python for these witnesses to mean anything, and the two
        // languages' built-in generators do not agree.
        // mirror: offered=403344 accepted=387616 refused=15728
        //         delivered=387616 budgetRefusals=166 gaps=47
        //         gapsInsideABlock=0 undeclaredGaps=0
        private static void PressureFuzz()
        {
            var b = new LiveIngestBuffer(4096, 64, 3);
            uint state = 645u;
            long offered = 0;
            long refused = 0;
            uint next = 0;

            var values = new List<uint>();
            var firstOfBlock = new List<bool>();
            var blockIsSeam = new List<bool>();
            Action<uint[], int, bool> sink = delegate(uint[] w, int c, bool seam)
            {
                for (int i = 0; i < c; i++)
                {
                    values.Add(w[i]);
                    firstOfBlock.Add(i == 0);
                    blockIsSeam.Add(seam);
                }
            };

            for (int iter = 0; iter < 4000; iter++)
            {
                state = unchecked(state * 1103515245u + 12345u);
                int n = 1 + (int)(state % 200u);
                offered += n;
                refused += b.Write(Ramp(next, n), n, false);
                next += (uint)n;
                state = unchecked(state * 1103515245u + 12345u);
                if ((state >> 24) % 10u < 3u) b.DrainTo(sink);
            }
            b.Flush();
            b.DrainTo(sink);

            int gaps = 0;
            int gapsInsideABlock = 0;
            int undeclaredGaps = 0;
            for (int i = 1; i < values.Count; i++)
            {
                if (values[i] == values[i - 1] + 1u) continue;
                gaps++;
                if (!firstOfBlock[i]) gapsInsideABlock++;
                if (!blockIsSeam[i]) undeclaredGaps++;
            }

            SelfTestHost.Check(refused > 0 && b.BudgetRefusals == 166,
                "R645: the pressure fuzz actually reaches the refusal path - "
                    + "a control that never fires proves nothing",
                "refused=" + refused.ToString(CultureInfo.InvariantCulture)
                    + " over " + b.BudgetRefusals.ToString(CultureInfo.InvariantCulture)
                    + " budget refusals");

            SelfTestHost.Check(offered == 403344 && b.TotalWritten == 387616
                    && refused == 15728 && offered == b.TotalWritten + refused,
                "R645: every offered sample is either accepted or refused - "
                    + "none vanishes unaccounted",
                "offered=" + offered.ToString(CultureInfo.InvariantCulture)
                    + " accepted=" + b.TotalWritten.ToString(CultureInfo.InvariantCulture)
                    + " refused=" + refused.ToString(CultureInfo.InvariantCulture));

            SelfTestHost.Check(values.Count == 387616 && b.PendingSamples == 0
                    && b.TotalDrained == b.TotalWritten,
                "R645: everything accepted is eventually delivered",
                "delivered=" + values.Count.ToString(CultureInfo.InvariantCulture)
                    + " pending=" + b.PendingSamples.ToString(CultureInfo.InvariantCulture));

            SelfTestHost.Check(gaps == 47 && gapsInsideABlock == 0,
                "R645: a hole NEVER appears inside a block - the record never "
                    + "splices two non-adjacent instants into one segment",
                "gaps=" + gaps.ToString(CultureInfo.InvariantCulture)
                    + " interior=" + gapsInsideABlock.ToString(CultureInfo.InvariantCulture));

            SelfTestHost.Check(undeclaredGaps == 0,
                "R645: and every hole is DECLARED - R611's law holds under "
                    + "load, not only in the two hand-built cases",
                "gaps=" + gaps.ToString(CultureInfo.InvariantCulture)
                    + " undeclared=" + undeclaredGaps.ToString(CultureInfo.InvariantCulture));
        }

        // --- helpers ----------------------------------------------------
        private static uint[] Ramp(uint start, int count)
        {
            var a = new uint[count];
            for (int i = 0; i < count; i++) a[i] = start + (uint)i;
            return a;
        }

        private static uint[] Fill(int count, uint value)
        {
            var a = new uint[count];
            for (int i = 0; i < count; i++) a[i] = value;
            return a;
        }

        private static bool SameRamp(List<uint> got, uint start)
        {
            for (int i = 0; i < got.Count; i++)
            {
                if (got[i] != start + (uint)i) return false;
            }
            return true;
        }
    }
}
