using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;

// Paced synthetic source -> session -> store, with a competing display-like reader.
// This is not a hardware, transport, real chart, or recording test.
internal static class Program
{
    private static int Main(string[] args)
    {
        double rate, duration;
        int channels;
        if (args.Length != 3 || !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rate)
            || !double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out duration)
            || !int.TryParse(args[2], out channels) || !(rate >= 1) || double.IsInfinity(rate)
            || !(duration >= 2 && duration <= 3600) || channels < 1 || channels > 4)
        {
            Console.Error.WriteLine("Usage: dotnet run --project tools/PlanarAcquisitionSoak -c Release -- <samples/s/channel> <seconds 2..3600> <channels 1..4>");
            return 2;
        }
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, true);
        var request = new AcquisitionRequest { SampleRateHz = rate };
        var mapping = new int[channels];
        for (int ch = 0; ch < channels; ch++)
        {
            mapping[ch] = ch;
            request.Channels.Add(new ChannelRequest { ChannelId = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture) });
        }
        device.Open(); device.Configure(request);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, mapping, 1048576, null);
        long failures = 0, evictions = 0, checks = 0, renderPasses = 0, incompleteFolds = 0, gapBuckets = 0, staleFolds = 0, foldRetries = 0;
        double maxReaderMs = 0, maxDeficit = 0, maxDebt = 0;
        const int pixels = 256;
        var values = new double[channels];
        var x = new double[channels][]; var lo = new double[channels][]; var hi = new double[channels][];
        var has = new bool[channels][]; var gaps = new bool[channels][];
        var maps = new ChannelLinearMap[channels]; var filled = new int[channels];
        for (int ch = 0; ch < channels; ch++)
        {
            x[ch] = new double[pixels]; lo[ch] = new double[pixels]; hi[ch] = new double[pixels];
            has[ch] = new bool[pixels]; gaps[ch] = new bool[pixels];
        }
        int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
        var ticks = Stopwatch.StartNew();
        double nextRead = 0, nextReport = 30.0, previousReport = 0;
        long previousSamples = 0;
        device.Start();
        while (ticks.Elapsed.TotalSeconds < duration)
        {
            double elapsed = ticks.Elapsed.TotalSeconds;
            if (elapsed < nextRead) { Thread.Sleep(1); continue; }
            nextRead = elapsed + 1.0 / 30.0;
            long readStart = Stopwatch.GetTimestamp();
            var snapshot = session.Store.CaptureSnapshot();
            if (snapshot.IsSeeded && snapshot.PublishedG > snapshot.FirstValidG)
            {
                long begin = Math.Max(snapshot.FirstValidG, snapshot.PublishedG - 32);
                for (long g = begin; g < snapshot.PublishedG; g++)
                {
                    if (!session.Store.TryReadSynchronizedRaw(snapshot, g, values)) { evictions++; break; }
                    checks++;
                    for (int ch = 0; ch < channels; ch++)
                        if (values[ch] != SyntheticCounterDevice.ExpectedCounterInt16(g, ch)) failures++;
                }
                // Like an envelope render, ask for a finite time window and pixel budget.
                // The snapshot is a boundary, not a pin; the store may evict it.
                long end = 0, start = 0;
                for (int ch = 0; ch < channels; ch++) maps[ch] = session.Store.GetHardwareMap(ch);
                bool folded = false;
                // A boundary may expire between capture and lock acquisition.
                // Retry a fresh live boundary at most twice, counting retries.
                for (int attempt = 0; attempt < 3 && !folded; attempt++)
                {
                    snapshot = session.Store.CaptureSnapshot();
                    end = snapshot.PublishedG - 1;
                    start = Math.Max(snapshot.FirstValidG, end - 65535);
                    double left = snapshot.TimeAxis.SecondsAt(start);
                    double width = (end - start + 1) / rate;
                    folded = session.Store.TryFoldSynchronizedDisplayBuckets(snapshot, start, end, left, width,
                        maps, null, pixels, x, lo, hi, has, gaps, filled);
                    if (!folded && attempt < 2) foldRetries++;
                }
                if (!folded) staleFolds++;
                else for (int ch = 0; ch < channels; ch++)
                {
                    if (end - start + 1 >= pixels * 2 && filled[ch] != pixels) incompleteFolds++;
                    for (int i = 0; i < pixels; i++) if (gaps[ch][i]) gapBuckets++;
                }
                renderPasses++;
            }
            double readMs = (Stopwatch.GetTimestamp() - readStart) * 1000.0 / Stopwatch.Frequency;
            if (readMs > maxReaderMs) maxReaderMs = readMs;
            double measuredAt = ticks.Elapsed.TotalSeconds;
            long countNow = session.Store.TotalAppendedSamplesPerChannel;
            double deficitNow = Math.Max(0.0, rate * measuredAt - countNow);
            double debtNow = device.PacedBacklogSamples;
            // Ignore initial startup for transient debt; still report final deficit.
            if (measuredAt >= 2.0)
            {
                if (deficitNow > maxDeficit) maxDeficit = deficitNow;
                if (debtNow > maxDebt) maxDebt = debtNow;
            }
            if (measuredAt >= nextReport)
            {
                Console.WriteLine("t={0:F1}s interval={1:F3} MS/s/ch debt={2:F0} peakDeficit={3:F0} maxRead={4:F2}ms evicted={5} bad={6} foldsStale={7} gc={8}/{9}/{10}",
                    measuredAt, (countNow - previousSamples) / (measuredAt - previousReport) / 1e6,
                    debtNow, maxDeficit, maxReaderMs, evictions, failures, staleFolds,
                    GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1, GC.CollectionCount(2) - gc2);
                previousSamples = countNow; previousReport = measuredAt; nextReport = measuredAt + 30.0;
            }
        }
        // Observe before Stop; its join may wait for an in-flight callback.
        double elapsedAtObservation = ticks.Elapsed.TotalSeconds;
        long samples = session.Store.TotalAppendedSamplesPerChannel;
        double debt = device.PacedBacklogSamples;
        long missing = session.Store.Gaps.TotalMissingSamples;
        long rejected = session.RejectedFrames, faults = session.FaultCount;
        device.Stop();
        Exception generatorFault = device.LastFault;
        session.Dispose(); device.Dispose();
        double actual = samples / elapsedAtObservation;
        double deficit = Math.Max(0, rate * elapsedAtObservation - samples);
        // A high average must not mask reader starvation or a snapshot that
        // disappeared mid-pass. This is a strict probe policy, not a product SLA.
        bool pass = failures == 0 && rejected == 0 && faults == 0 && generatorFault == null && missing == 0 && checks > 0
            && evictions == 0 && staleFolds == 0 && incompleteFolds == 0 && gapBuckets == 0
            && maxReaderMs <= 50.0 && renderPasses >= elapsedAtObservation * 27.0
            && actual >= rate * 0.99 && deficit <= rate * 0.1 && maxDeficit <= rate * 0.1;
        Console.WriteLine("Runtime {0}; Int16; {1} channel(s); elapsed {2:F3} s", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, channels, elapsedAtObservation);
        Console.WriteLine("Requested {0:F3} MS/s/channel; observed {1:F3} MS/s/channel; {2:F3} GB/s aggregate raw input",
            rate / 1e6, actual / 1e6, actual * channels * 2 / 1e9);
        Console.WriteLine("Samples/ch {0}; nominal deficit/ch {1:F0}; paced debt/ch {2:F0}; gap samples/ch {3}; rejected frames {4}; faults {5}", samples, deficit, debt, missing, rejected, faults);
        Console.WriteLine("Concurrent sample checks {0}; mismatches {1}; snapshot evictions {2}; envelope passes {3}; stale retries {4}; abandoned folds {5}; incomplete channel folds {6}; gap buckets {7}; longest reader pass {8:F2} ms",
            checks, failures, evictions, renderPasses, foldRetries, staleFolds, incompleteFolds, gapBuckets, maxReaderMs);
        Console.WriteLine("Peak nominal deficit after startup/ch {0:F0}; peak paced debt/ch {1:F0}", maxDeficit, maxDebt);
        Console.WriteLine("GC collections during run, gen0/gen1/gen2: {0}/{1}/{2}",
            GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1, GC.CollectionCount(2) - gc2);
        Console.WriteLine("Result: {0}. Requires >=99% rate, <=0.1 s peak/final deficit after startup, no errors/evictions/abandoned or incomplete folds, >=27 reader passes/s and <=50 ms longest pass; not hardware, chart, transport or recording certification.", pass ? "PASS" : "NOT SUSTAINED OR NOT VERIFIED");
        if (session.LastFault != null) Console.WriteLine("Last session fault: " + session.LastFault);
        if (generatorFault != null) Console.WriteLine("Last generator fault: " + generatorFault);
        return pass ? 0 : 1;
    }
}
