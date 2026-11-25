using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;

// Synthetic acquisition and pyramid reads only. Not Scope/WPF, transport, recording or hardware.
internal static class Program
{
    private static int Main(string[] args)
    {
        double rate, seconds, window;
        int buckets;
        if (args.Length != 4 || !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rate)
            || !double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
            || !double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out window)
            || !int.TryParse(args[3], out buckets) || !(rate >= 1 && rate <= 1000000000)
            || !(seconds >= 2 && seconds <= 3600) || !(window > 0 && window <= 1)
            || buckets < 1 || buckets > 8192)
        {
            Console.Error.WriteLine("Usage: dotnet run --project tools/PlanarRenderContentionProbe -c Release -- <samples/s/channel> <seconds> <window seconds <= 1> <buckets 1..8192>");
            return 2;
        }
        const int channels = 2;
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, true);
        device.Open();
        var request = new AcquisitionRequest { SampleRateHz = rate };
        request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
        request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
        device.Configure(request);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 1048576, null,
            new string[] { "CH1", "CH2" }, true);
        double[][] x = { new double[buckets], new double[buckets] };
        double[][] min = { new double[buckets], new double[buckets] };
        double[][] max = { new double[buckets], new double[buckets] };
        bool[][] has = { new bool[buckets], new bool[buckets] };
        bool[][] gap = { new bool[buckets], new bool[buckets] };
        int[] filled = new int[channels];
        var maps = new ChannelLinearMap[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
        long folds = 0, rejected = 0, totalTicks = 0, maxTicks = 0; double peakDebt = 0;
        device.Start();
        var watch = Stopwatch.StartNew();
        double next = 0;
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            double now = watch.Elapsed.TotalSeconds;
            peakDebt = Math.Max(peakDebt, device.PacedBacklogSamples);
            if (now < next) { Thread.Sleep(1); continue; }
            next = now + 1.0 / 30.0;
            var snapshot = session.Store.CaptureSnapshot();
            if (!snapshot.IsSeeded || snapshot.PublishedG <= snapshot.FirstValidG || snapshot.TimeAxis == null) continue;
            long end = snapshot.PublishedG - 1;
            double right = snapshot.TimeAxis.SecondsAt(end) + 1.0 / snapshot.SampleRateHz;
            var timer = Stopwatch.StartNew();
            bool folded = session.Store.TryFoldSynchronizedDisplayBuckets(snapshot, snapshot.FirstValidG, end,
                right - window, window, maps, null, buckets, x, min, max, has, gap, filled);
            timer.Stop();
            totalTicks += timer.ElapsedTicks; maxTicks = Math.Max(maxTicks, timer.ElapsedTicks);
            if (!folded) rejected++; else folds++;
        }
        double elapsed = watch.Elapsed.TotalSeconds;
        long observed = session.Store.TotalAppendedSamplesPerChannel;
        double finalDebt = device.PacedBacklogSamples;
        device.Stop();
        Console.WriteLine("{0}; rate {1:F3}, observed {2:F3} MS/s/channel; elapsed {3:F2} s; window {4:F3} s; buckets/ch {5}",
            System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, rate / 1e6, observed / elapsed / 1e6, elapsed, window, buckets);
        Console.WriteLine("folds {0}, stale/rejected {1}, avg {2:F3} ms, max {3:F3} ms; peak/final source debt {4:F0}/{5:F0} samples/ch",
            folds, rejected, 1000.0 * totalTicks / Stopwatch.Frequency / Math.Max(1, folds + rejected),
            1000.0 * maxTicks / Stopwatch.Frequency, peakDebt, finalDebt);
        Console.WriteLine("session rejected {0}, faults {1}, gaps {2}; synthetic source and pyramid only; writer blocked during fold; not WPF/device/recording.",
            session.RejectedFrames, session.FaultCount, session.Store.Gaps.TotalMissingSamples);
        bool ok = folds > 0 && session.FaultCount == 0 && session.RejectedFrames == 0;
        session.Dispose(); device.Dispose(); return ok ? 0 : 1;
    }
}
