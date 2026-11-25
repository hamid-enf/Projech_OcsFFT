using System;
using System.Diagnostics;
using System.IO;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Storage;

// Fixed-size synchronous synthetic frames, including a real ENFDEEP2 writer.
// Not a paced source, UDP, WPF, Windows, physical board or throughput verdict.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 1 || File.Exists(args[0]))
        {
            Console.Error.WriteLine("Supply a new scratch recording path (will not overwrite).");
            return 2;
        }
        const int count = 390, warmFrames = 128, measuredFrames = 4000;
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
        device.Open();
        var request = new AcquisitionRequest { SampleRateHz = 3000000 };
        request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
        request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
        device.Configure(request);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 131072, null);
        var rec = new DeepRecordStream(args[0], 2, 3000000, DeepRecordStream.DefaultQueueSamples, true);
        var taps = new DeviceStreamSource[] {
            new DeviceStreamSource(device, "CH1", 3000000, 2000000, session),
            new DeviceStreamSource(device, "CH2", 3000000, 2000000, session)
        };
        for (int ch = 0; ch < 2; ch++) taps[ch].SetApproximateRecordSink(rec, ch);
        short[][] planes = { new short[count], new short[count] };
        for (int i = 0; i < count; i++) { planes[0][i] = (short)(i - 195); planes[1][i] = (short)(195 - i); }
        device.Start();
        for (int i = 0; i < warmFrames; i++) device.PushPreparedRawBurst(count, null, planes);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < measuredFrames; i++) device.PushPreparedRawBurst(count, null, planes);
        sw.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        device.Stop();
        for (int ch = 0; ch < 2; ch++) taps[ch].SetRecordSink(null);
        bool closed = rec.Close();
        long expected = (long)(warmFrames + measuredFrames) * count;
        bool ok = closed && session.RejectedFrames == 0 && session.CompatibilityRejectedFrames == 0
            && session.FaultCount == 0 && rec.DroppedSamples == 0 && rec.WriteFaults == 0
            && rec.Holes == 0 && rec.WrittenSamples == expected * 2;
        for (int ch = 0; ch < 2; ch++)
        {
            long first; double[] received = taps[ch].GenerateWireSegment((int)expected, out first);
            ok = ok && first == 0 && received.LongLength == expected && taps[ch].OverflowDroppedSamples == 0;
            for (int i = 0; i < received.Length; i++)
            {
                double value = planes[ch][i % count] * (1.65 / 32768.0);
                if (received[i] != value) { ok = false; break; }
            }
        }
        long[] readCounts = new long[2];
        long read = DeepRecordStream.ReadApproximateChunks(args[0], delegate(int ch, long first, double[] values, int n)
        {
            if (ch < 0 || ch >= 2 || first != readCounts[ch]) { ok = false; return; }
            for (int i = 0; i < n; i++)
            {
                double value = planes[ch][(int)((first + i) % count)] * (1.65 / 32768.0);
                if (values[i] != value) { ok = false; break; }
            }
            readCounts[ch] += n;
        });
        ok = ok && read == expected * 2 && readCounts[0] == expected && readCounts[1] == expected;
        Console.WriteLine("fixed {0}-sample frames, {1} measured, two channels", count, measuredFrames);
        Console.WriteLine("producer allocations={0} bytes ({1:F1} bytes/frame); elapsed={2:F1} ms; {3:F2} MS/s combined",
            allocated, allocated / (double)measuredFrames, sw.Elapsed.TotalMilliseconds,
            measuredFrames * count * 2.0 / sw.Elapsed.TotalSeconds / 1000000.0);
        Console.WriteLine("written/read={0}/{1}, drops={2}, holes={3}, faults={4}/{5}",
            rec.WrittenSamples, read, rec.DroppedSamples, rec.Holes, rec.WriteFaults, session.FaultCount);
        Console.WriteLine("{0}: fixed-size synthetic burst, not a board, UDP, WPF or end-to-end rate", ok ? "PASS" : "FAIL");
        session.Dispose(); foreach (var tap in taps) tap.Dispose(); rec.Dispose(); device.Dispose();
        return ok ? 0 : 1;
    }
}
