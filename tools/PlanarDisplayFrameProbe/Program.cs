using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;

// Synthetic source -> bounded direct display frames; no WPF/device/recording.
internal static class Program
{
    private static int Main(string[] args)
    {
        double rate, seconds, window;
        if (args.Length != 3 || !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rate)
            || !double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
            || !double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out window)
            || !(rate >= 1 && rate <= 1e9) || !(seconds >= 2 && seconds <= 3600) || !(window > 0 && window <= 1))
        {
            Console.Error.WriteLine("Usage: dotnet run --project tools/PlanarDisplayFrameProbe -c Release -- <samples/s/channel> <seconds> <window seconds <= 1>");
            return 2;
        }
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, true);
        device.Open();
        var request = new AcquisitionRequest { SampleRateHz = rate };
        request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
        request.Channels.Add(new ChannelRequest { ChannelId = "CH2" }); device.Configure(request);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 1048576, null,
            new string[] { "CH1", "CH2" }, true);
        const int budget = 2048;
        var builder = new PlanarDisplayFrameBuilder(session.Store, budget, budget);
        long frames = 0, refused = 0, samples = 0, mismatches = 0, totalTicks = 0, maxTicks = 0;
        long pointFrames = 0, envelopeFrames = 0; double peakDebt = 0;
        device.Start(); var clock = Stopwatch.StartNew(); double next = 0;
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            double now = clock.Elapsed.TotalSeconds; peakDebt = Math.Max(peakDebt, device.PacedBacklogSamples);
            if (now < next) { Thread.Sleep(1); continue; }
            next = now + 1.0 / 30.0;
            var boundary = session.Store.CaptureSnapshot();
            if (!boundary.IsSeeded || boundary.PublishedG <= boundary.FirstValidG) continue;
            double right = boundary.TimeAxis.SecondsAt(boundary.PublishedG - 1) + 1.0 / boundary.SampleRateHz;
            double left = right - window;
            var timer = Stopwatch.StartNew();
            bool ok = builder.TryBuild(left, right); timer.Stop();
            totalTicks += timer.ElapsedTicks; maxTicks = Math.Max(maxTicks, timer.ElapsedTicks);
            if (!ok) { refused++; continue; }
            frames++;
            if (builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points)
            {
                pointFrames++;
                for (int i = 0; i < builder.Count; i++)
                {
                    long g = builder.FirstIndex + i;
                    for (int ch = 0; ch < 2; ch++)
                    {
                        double expected = SyntheticCounterDevice.ExpectedCounterInt16(g, ch) * (1.65 / 32768.0);
                        if (Math.Abs(builder.Values[ch][i] - expected) > 1e-12 || double.IsNaN(builder.Values[ch][i])) mismatches++;
                        samples++;
                    }
                }
            }
            else if (builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope)
            {
                envelopeFrames++;
                double step = (right - left) / budget;
                for (int b = 0; b < budget; b += 32)
                {
                    long first, after;
                    double t0 = left + b * step;
                    if (!builder.Snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(t0, out first)
                        || !builder.Snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(t0 + step, out after)) { mismatches++; continue; }
                    first = Math.Max(first, builder.FirstIndex); after = Math.Min(after, builder.EndIndexExclusive);
                    if (first >= after) continue;
                    for (int ch = 0; ch < 2; ch++)
                    {
                        double expected = SyntheticCounterDevice.ExpectedCounterInt16(first, ch) * (1.65 / 32768.0);
                        if (!builder.BucketHas[ch][b] || builder.BucketGap[ch][b]
                            || double.IsNaN(builder.BucketMin[ch][b]) || double.IsNaN(builder.BucketMax[ch][b])
                            || double.IsInfinity(builder.BucketMin[ch][b]) || double.IsInfinity(builder.BucketMax[ch][b])
                            || expected < builder.BucketMin[ch][b] - 1e-12
                            || expected > builder.BucketMax[ch][b] + 1e-12) mismatches++;
                        samples++;
                    }
                }
            }
        }
        double elapsed = clock.Elapsed.TotalSeconds;
        long observed = session.Store.TotalAppendedSamplesPerChannel;
        double finalDebt = device.PacedBacklogSamples;
        device.Stop();
        Console.WriteLine("{0}; requested {1:F3}, observed {2:F3} MS/s/channel; elapsed {3:F2} s; window {4:F6} s",
            System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, rate / 1e6, observed / elapsed / 1e6, elapsed, window);
        Console.WriteLine("frames {0} (points {1}, envelopes {2}), refused {3}, sampled values {4}, mismatches {5}",
            frames, pointFrames, envelopeFrames, refused, samples, mismatches);
        Console.WriteLine("build avg {0:F3} ms, max {1:F3} ms; peak/final source debt {2:F0}/{3:F0}; session rejected/faults {4}/{5}",
            1000.0 * totalTicks / Stopwatch.Frequency / Math.Max(1, frames + refused), 1000.0 * maxTicks / Stopwatch.Frequency,
            peakDebt, finalDebt, session.RejectedFrames, session.FaultCount);
        bool result = frames > 0 && samples > 0 && mismatches == 0 && session.RejectedFrames == 0 && session.FaultCount == 0;
        Console.WriteLine("{0}: synthetic frame preparation only, sampled validation; no WPF, ENF transport, disk or hardware.", result ? "PASS" : "NOT VERIFIED");
        session.Dispose(); device.Dispose(); return result ? 0 : 1;
    }
}
