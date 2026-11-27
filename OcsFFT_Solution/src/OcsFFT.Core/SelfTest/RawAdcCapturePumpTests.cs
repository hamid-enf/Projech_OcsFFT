using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class RawAdcCapturePumpTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Exact ADC writer handoff / refusal contract");
            string dir = Path.Combine(Path.GetTempPath(), "enf-raw-pump-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (int width in new[] { 8, 16 })
                {
                    string path = Path.Combine(dir, "pump-" + width + ".enfraw");
                    var journal = new RawAdcJournal(path, "CH1", width, width, 3000000);
                    using (var pump = new RawAdcCapturePump(journal, 1024 * 1024))
                    {
                        short[] first = width == 8 ? new short[] { -128, 0, 127 }
                            : new short[] { short.MinValue, 0, short.MaxValue };
                        bool offered = pump.TryEnqueue(0, false, first, 0, 3);
                        first[0] = 42; // producer immediately reuses its buffer
                        offered &= pump.TryEnqueue(8, true, new short[] { 1, -1 }, 0, 2);
                        SelfTestHost.Check(offered && pump.Complete(30000) && pump.Sealed
                            && pump.WrittenSamples == 5 && pump.AcceptedSamples == 5
                            && pump.RefusedSamples == 0 && pump.QueuedSamples == 0,
                            "RAW" + width + " handoff: all accepted samples reached a clean file");
                        bool lateRefused = false;
                        try { pump.TryEnqueue(10, false, new short[] { 1 }, 0, 1); }
                        catch (InvalidOperationException) { lateRefused = true; }
                        SelfTestHost.Check(lateRefused,
                            "a late producer after Complete is a loud ownership fault, not a clean sealed run");
                    }
                    var codes = new List<short>();
                    RawAdcInspection file = RawAdcJournal.Inspect(path, delegate(RawAdcBlock b)
                    {
                        codes.AddRange(b.Codes);
                    });
                    SelfTestHost.Check(file.Sealed && file.Samples == 5 && file.IndexGaps == 1
                        && file.IndexEstimated && codes.Count == 5
                        && codes[0] == (width == 8 ? -128 : short.MinValue)
                        && codes[1] == 0 && codes[2] == (width == 8 ? 127 : short.MaxValue)
                        && codes[3] == 1 && codes[4] == -1,
                        "RAW" + width + " handoff: asynchronous writer owns a BIT-EXACT copy and the gap flag");
                }

                using (var writing = new ManualResetEvent(false))
                using (var release = new ManualResetEvent(false))
                {
                    bool sealedWriter = false;
                    var pump = new RawAdcCapturePump(
                        delegate(long index, bool estimated, short[] codes, int offset, int n)
                        {
                            writing.Set();
                            if (!release.WaitOne(30000)) throw new IOException("Test writer timeout.");
                        },
                        delegate { sealedWriter = true; }, delegate { }, 8); // 4 shorts total
                    try
                    {
                        bool a = pump.TryEnqueue(0, false, new short[] { 1, 2 }, 0, 2);
                        bool started = writing.WaitOne(30000);
                        bool b = pump.TryEnqueue(2, false, new short[] { 3, 4 }, 0, 2);
                        bool refused = !pump.TryEnqueue(4, false, new short[] { 5 }, 0, 1);
                        bool timeout = !pump.Complete(0);
                        release.Set();
                        bool incomplete = !pump.Complete(30000);
                        SelfTestHost.Check(a && started && b && refused && timeout && incomplete
                            && !sealedWriter && pump.RefusedSamples == 1 && pump.WrittenSamples == 4
                            && pump.AcceptedSamples == 4 && pump.PeakQueuedSamples == 4,
                            "bounded queue includes in-flight write, refuses WHOLE frame and NEVER seals a loss");
                    }
                    finally { release.Set(); pump.Dispose(); }
                }

                bool faultSealed = false;
                var broken = new RawAdcCapturePump(
                    delegate(long index, bool estimated, short[] codes, int offset, int n)
                    { throw new IOException("Test disk fault."); },
                    delegate { faultSealed = true; }, delegate { }, 1024);
                try
                {
                    bool offered = broken.TryEnqueue(0, false, new short[] { 7 }, 0, 1);
                    SelfTestHost.Check(offered && !broken.Complete(30000) && !faultSealed
                        && broken.Fault is IOException && broken.AcceptedSamples == 1
                        && broken.WrittenSamples == 0 && broken.QueuedSamples == 1,
                        "writer fault is sticky: no seal or false accepted==written verdict");
                }
                finally { broken.Dispose(); }
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
