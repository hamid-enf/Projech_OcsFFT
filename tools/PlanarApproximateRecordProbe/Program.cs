using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Storage;
using System.IO;

// Synthetic source -> planar store -> compatibility taps -> real stream pump.
// Adds an actual ENFDEEP2 disk writer. Not a WPF chart, ENF transport,
// physical board, or a source of real index-uncertainty events.
internal static class Program
{
    private static int Main(string[] args)
    {
        double rate, seconds;
        int stallMs = 0;
        if ((args.Length != 3 && args.Length != 4) || !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rate)
            || !double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
            || !(rate >= 1) || double.IsInfinity(rate) || !(seconds >= 2 && seconds <= 3600)
            || (args.Length == 4 && (!int.TryParse(args[3], out stallMs) || stallMs < 0 || stallMs > 1000)))
        {
            Console.Error.WriteLine("Usage: dotnet run --project tools/PlanarApproximateRecordProbe -c Release -- <samples/s/channel> <seconds 2..3600> <new-file> [first-frame-stall-ms 0..1000]");
            return 2;
        }
        if (File.Exists(args[2])) { Console.Error.WriteLine("Refusing to overwrite existing file."); return 2; }
        var recorder = new DeepRecordStream(args[2], 2, rate, DeepRecordStream.DefaultQueueSamples, true);
        const int channels = 2;
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, true);
        device.Open();
        var request = new AcquisitionRequest { SampleRateHz = rate };
        request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
        request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
        device.Configure(request);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 1048576, null,
            new string[] { "CH1", "CH2" }, true);
        var taps = new DeviceStreamSource[channels];
        var stages = new PumpedSampleSource[channels];
        var sinkCount = new long[channels];
        var pump = new StreamPump("Planar compatibility probe");
        for (int ch = 0; ch < channels; ch++)
        {
            taps[ch] = new DeviceStreamSource(device, "CH" + (ch + 1), rate, 262144, session);
            taps[ch].SetApproximateRecordSink(recorder, ch);
            stages[ch] = new PumpedSampleSource(taps[ch], 1048576, rate);
            pump.Add(stages[ch]);
        }
        var next = new long[channels]; var checkedSamples = new long[channels];
        long mismatches = 0, jumps = 0;
        double[][] buffer = { new double[4096], new double[4096] };
        int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
        double peakDebt = 0;
        // SyntheticCounterDevice emits synchronously on one producer thread;
        // this observer is subscribed after the session and sees its counters
        // after each frame. Keep only bounded details and do not retain buffers.
        long frames = 0, oversized = 0, rejectedOversized = 0, rejectedOther = 0;
        int maximumFrame = 0, detailsCount = 0;
        long previousRejected = 0;
        long[] rejectedStarts = new long[8];
        int[] rejectedSizes = new int[8];
        double[] rejectedSeconds = new double[8];
        var clock = Stopwatch.StartNew();
        device.PlanarDataAvailable += delegate(object sender, PlanarFrameEventArgs e)
        {
            int count = e.Group.SampleCount;
            frames++;
            if (count > maximumFrame) maximumFrame = count;
            bool large = count > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints;
            if (large) oversized++;
            long rejected = session.CompatibilityRejectedFrames;
            if (rejected > previousRejected)
            {
                if (large) rejectedOversized++; else rejectedOther++;
                if (detailsCount < rejectedStarts.Length)
                {
                    rejectedStarts[detailsCount] = e.Group.FirstSampleIndex;
                    rejectedSizes[detailsCount] = count;
                    rejectedSeconds[detailsCount] = clock.Elapsed.TotalSeconds;
                    detailsCount++;
                }
            }
            previousRejected = rejected;
            // Opt-in fault injection: deliberately delay the producer after
            // its first frame. The next accumulated burst may exceed the copy
            // limit. This is not a model of UDP or board scheduling.
            if (frames == 1 && stallMs > 0) Thread.Sleep(stallMs);
        };
        pump.Start(); device.Start();
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            Drain(stages, buffer, next, checkedSamples, ref mismatches, ref jumps);
            double debt = device.PacedBacklogSamples; if (debt > peakDebt) peakDebt = debt;
            Thread.Sleep(1);
        }
        double elapsed = clock.Elapsed.TotalSeconds;
        long publishedAtObservation = session.Store.TotalAppendedSamplesPerChannel;
        double finalDebt = device.PacedBacklogSamples;
        device.Stop();
        var drainClock = Stopwatch.StartNew();
        while (drainClock.Elapsed.TotalSeconds < 5)
        {
            Drain(stages, buffer, next, checkedSamples, ref mismatches, ref jumps);
            if (taps[0].BufferedCount == 0 && taps[1].BufferedCount == 0
                && stages[0].BufferedCount == 0 && stages[1].BufferedCount == 0) break;
            Thread.Sleep(1);
        }
        bool pumpStopped = pump.StopAndWait(5000);
        Drain(stages, buffer, next, checkedSamples, ref mismatches, ref jumps);
        long appended = session.Store.TotalAppendedSamplesPerChannel;
        for (int ch = 0; ch < channels; ch++) { taps[ch].SetRecordSink(null); sinkCount[ch] = taps[ch].RecordOfferedSamples; }
        bool recordClosed = recorder.Close();
        long recordedSamples = DeepRecordStream.ReadApproximateChunks(args[2], null);
        bool ok = recordClosed && recorder.DroppedSamples == 0 && recorder.WriteFaults == 0
            && recordedSamples == appended * channels && pumpStopped && device.LastFault == null && session.FaultCount == 0 && session.RejectedFrames == 0
            && session.CompatibilityRejectedFrames == 0 && session.Store.Gaps.TotalMissingSamples == 0
            && mismatches == 0 && jumps == 0 && publishedAtObservation >= rate * elapsed * 0.99
            && peakDebt < rate * 0.1 && finalDebt < rate * 0.1;
        for (int ch = 0; ch < channels; ch++)
            ok = ok && checkedSamples[ch] == appended && sinkCount[ch] == appended
                && taps[ch].OverflowDroppedSamples == 0 && stages[ch].OverflowDroppedSamples == 0
                && stages[ch].LiveWindowDropped == 0 && !stages[ch].PumpFaulted && taps[ch].RecordSinkFaults == 0;
        Console.WriteLine("{0}; Int16, two channels; elapsed {1:F3} s; requested {2:F3}, observed {3:F3} MS/s/channel",
            System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, elapsed, rate / 1e6, publishedAtObservation / elapsed / 1e6);
        Console.WriteLine("appended/ch {0}, drained {1}/{2}, ingress sink {3}/{4}, mismatches {5}, wire jumps {6}",
            appended, checkedSamples[0], checkedSamples[1], sinkCount[0], sinkCount[1], mismatches, jumps);
        Console.WriteLine("tap drops {0}/{1}, stage drops {2}/{3}, live-window drops {4}/{5}, rejections {6}, bridge rejections {7}, faults {8}",
            taps[0].OverflowDroppedSamples, taps[1].OverflowDroppedSamples, stages[0].OverflowDroppedSamples,
            stages[1].OverflowDroppedSamples, stages[0].LiveWindowDropped, stages[1].LiveWindowDropped,
            session.RejectedFrames, session.CompatibilityRejectedFrames, session.FaultCount);
        Console.WriteLine("frames={0}, max size={1}, over copy limit {2}={3}; rejected oversized/other={4}/{5}; injected producer stall={6}ms",
            frames, maximumFrame, PlanarAcquisitionStore.MaxSynchronizedDisplayPoints, oversized,
            rejectedOversized, rejectedOther, stallMs);
        for (int i = 0; i < detailsCount; i++)
            Console.WriteLine("compatibility rejection {0}: t={1:F3}s first={2} count/ch={3}",
                i + 1, rejectedSeconds[i], rejectedStarts[i], rejectedSizes[i]);
        Console.WriteLine("peak/final paced debt {0:F0}/{1:F0}; GC gen0/1/2 {2}/{3}/{4}", peakDebt, finalDebt,
            GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1, GC.CollectionCount(2) - gc2);
        Console.WriteLine("disk written/read={0}/{1} dropped={2} faults={3} holes={4}", recorder.WrittenSamples, recordedSamples, recorder.DroppedSamples, recorder.WriteFaults, recorder.Holes);
        Console.WriteLine("{0}: synthetic compatibility and disk probe only; no UI, ENF transport or hardware; positions in this file are marked uncertain.", ok ? "PASS" : "NOT SUSTAINED OR NOT VERIFIED");
        recorder.Dispose();
        session.Dispose(); for (int ch = 0; ch < channels; ch++) { stages[ch].Dispose(); taps[ch].Dispose(); }
        pump.Dispose(); device.Dispose();
        return ok ? 0 : 1;
    }
    private static void Drain(PumpedSampleSource[] stages, double[][] buffers, long[] next, long[] checks,
        ref long mismatches, ref long jumps)
    {
        for (int ch = 0; ch < stages.Length; ch++)
        {
            for (int turn = 0; turn < 16; turn++)
            {
                long start;
                int n = stages[ch].GenerateIntoSegments(buffers[ch], buffers[ch].Length, out start);
                if (n == 0) break;
                if (start != next[ch]) jumps++;
                for (int i = 0; i < n; i++)
                {
                    double expected = SyntheticCounterDevice.ExpectedCounterInt16(start + i, ch) * (1.65 / 32768.0);
                    if (Math.Abs(buffers[ch][i] - expected) > 1e-12) mismatches++;
                }
                next[ch] = start + n; checks[ch] += n;
            }
        }
    }
}
