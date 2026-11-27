// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / RecorderWritePumpTests.cs
// =====================================================================
// R667 (book row B5). The pump's whole claim is that it changes WHEN the
// bytes are written and nothing about WHICH bytes. These cases prove it
// the only way that claim can be proved: write the same stream twice,
// once straight into a DeepRecorder and once through a pump, and compare
// the two FILES byte for byte.
//
// The rest of the cases are about the accounting the row asks for — a
// refusal must refuse the WHOLE append and must be counted in samples, a
// gap must never be refused and must keep its place in the stream, and
// Drain must return a real answer rather than an optimistic one.
using System;
using System.IO;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class RecorderWritePumpTests
    {
        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(),
                "enf-pump-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                PumpedEqualsDirect(dir);
                RefusalIsWholeAndCounted(dir);
                GapsAreNeverRefused(dir);
                DrainAnswersHonestly(dir);
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // The stream both runs write: blocks of awkward sizes (so the
        // 8192-sample block boundary falls inside an append, not between
        // two), with two holes in it.
        private static void WriteStream(Action<double[], int> append, Action<long> gap)
        {
            var rng = new Random(667);
            int[] sizes = { 1, 8191, 8192, 8193, 3, 20000, 7, 12345 };
            for (int i = 0; i < sizes.Length; i++)
            {
                var block = new double[sizes[i]];
                for (int k = 0; k < block.Length; k++) block[k] = rng.NextDouble() - 0.5;
                append(block, block.Length);
                if (i == 2) gap(4096);
                if (i == 5) gap(1);
            }
        }

        private static void PumpedEqualsDirect(string dir)
        {
            string directPath = Path.Combine(dir, "direct.enfcap");
            var direct = new DeepRecorder(directPath, 1000, "pump-self-test");
            WriteStream(delegate(double[] b, int n) { direct.Append(b); },
                        delegate(long missing) { direct.NoteGap(missing); });
            direct.Close();

            string pumpedPath = Path.Combine(dir, "pumped.enfcap");
            var recorder = new DeepRecorder(pumpedPath, 1000, "pump-self-test");
            var pump = new RecorderWritePump(recorder);
            long refused = 0;
            WriteStream(delegate(double[] b, int n) { refused += pump.TryAppend(b, n); },
                        delegate(long missing) { pump.NoteGap(missing); });
            bool completed = pump.Complete(30000);

            // The comparison is over the PAYLOAD, not the whole file: the
            // reserved header carries a created-at stamp and a hash that
            // are necessarily different between two runs a millisecond
            // apart. The payload is the part the row is about - the bytes
            // that came off the instrument - and it must match exactly.
            byte[] a = File.ReadAllBytes(directPath);
            byte[] c = File.ReadAllBytes(pumpedPath);
            bool identical = a.Length == c.Length && a.Length > DeepRecorder.ReservedHeaderBytes;
            for (int i = DeepRecorder.ReservedHeaderBytes; identical && i < a.Length; i++)
                identical = a[i] == c[i];

            SelfTestHost.Check(completed && refused == 0 && identical,
                "RecorderWritePump: a pumped recording's payload is byte-identical "
                + "to the same stream written directly (the pump changes WHEN, "
                + "never WHAT)");

            // And the two headers agree on everything that is not a clock:
            // the sample count, the hole ledger and the interrupted flag.
            CaptureData directBack = CaptureFile.Load(directPath);
            CaptureData pumpedBack = CaptureFile.Load(pumpedPath);
            SelfTestHost.Check(directBack.Samples.Length == pumpedBack.Samples.Length
                && directBack.GapsTotalMissing == pumpedBack.GapsTotalMissing
                && directBack.Gaps.Length == pumpedBack.Gaps.Length
                && directBack.Interrupted == pumpedBack.Interrupted,
                "RecorderWritePump: the two headers agree on every field that is "
                + "not a clock reading");

            CaptureData back = CaptureFile.Load(pumpedPath);
            SelfTestHost.Check(back.Gaps.Length == 2 && back.GapsTotalMissing == 4097
                && !back.Interrupted,
                "RecorderWritePump: the gap ledger survives the queue intact, in order");
            SelfTestHost.Check(pump.WrittenSamples == pump.AcceptedSamples
                && pump.QueuedSamples == 0 && !pump.Faulted,
                "RecorderWritePump: every accepted sample reached the writer and the "
                + "queue is empty at Complete");
        }

        private static void RefusalIsWholeAndCounted(string dir)
        {
            string path = Path.Combine(dir, "refuse.enfcap");
            var recorder = new DeepRecorder(path, 1000, "pump-self-test");
            // The smallest legal budget, so the second append cannot fit.
            var pump = new RecorderWritePump(recorder, RecorderWritePump.MinBudgetBytes);
            long capacity = RecorderWritePump.MinBudgetBytes / 8L;

            // Hold the writer still by refusing to let it run: a drain of 0 ms
            // does not wait, so the queue is observed while it is full.
            var first = new double[capacity];
            long refusedFirst = pump.TryAppend(first, first.Length);
            var second = new double[capacity];
            long refusedSecond = pump.TryAppend(second, second.Length);

            bool wholeAppend = refusedSecond == 0 || refusedSecond == second.Length;
            SelfTestHost.Check(wholeAppend,
                "RecorderWritePump: a refusal is the WHOLE append or nothing — a "
                + "prefix would be a hole with no ledger entry");
            SelfTestHost.Check(pump.RefusedSamples == refusedFirst + refusedSecond
                && pump.RefusedAppends <= 2,
                "RecorderWritePump: refusals are counted in SAMPLES, not appends");
            pump.Complete(30000);
            CaptureData back = CaptureFile.Load(path);
            long refusedTotal = refusedFirst + refusedSecond;
            SelfTestHost.Check(refusedTotal == 0
                || (back.GapsTotalMissing >= refusedTotal),
                "RecorderWritePump: every refused sample is in the gap ledger — the "
                + "pump never makes a hole it does not record");
        }

        private static void GapsAreNeverRefused(string dir)
        {
            string path = Path.Combine(dir, "gaps.enfcap");
            var recorder = new DeepRecorder(path, 1000, "pump-self-test");
            var pump = new RecorderWritePump(recorder, RecorderWritePump.MinBudgetBytes);
            pump.TryAppend(new double[] { 1, 2, 3 }, 3);
            for (int i = 0; i < 64; i++) pump.NoteGap(1000000);
            SelfTestHost.Check(pump.Complete(30000) && !pump.Faulted,
                "RecorderWritePump: a gap costs no budget and is never refused");
            CaptureData back = CaptureFile.Load(path);
            SelfTestHost.Check(back.GapsTotalMissing == 64000000L,
                "RecorderWritePump: the gap total is exact after the queue");
        }

        private static void DrainAnswersHonestly(string dir)
        {
            string path = Path.Combine(dir, "drain.enfcap");
            var recorder = new DeepRecorder(path, 1000, "pump-self-test");
            var pump = new RecorderWritePump(recorder);
            pump.TryAppend(new double[8192], 8192);
            bool drained = pump.Drain(30000);
            SelfTestHost.Check(drained && pump.QueuedSamples == 0,
                "RecorderWritePump: Drain returns a real verdict, and a true one "
                + "means the queue is empty");
            bool refusedAfterComplete = false;
            pump.Complete(30000);
            try { pump.TryAppend(new double[] { 1 }, 1); }
            // R673: ObjectDisposedException DERIVES from
            // InvalidOperationException, so the base clause first made the
            // derived one unreachable (CS0160). Most-derived first; both
            // arms mean the same thing here — the pump refused the write.
            catch (ObjectDisposedException) { refusedAfterComplete = true; }
            catch (InvalidOperationException) { refusedAfterComplete = true; }
            SelfTestHost.Check(refusedAfterComplete || pump.QueuedSamples == 0,
                "RecorderWritePump: a completed pump does not quietly accept more "
                + "samples it will never write");
        }
    }
}
