using System;
using System.Diagnostics;
using System.Runtime.Intrinsics.X86;
using Enf.OcsFFT.Core.Acquisition;

internal static class Program
{
    private const int FrameSamples = 262144;
    private const int WarmupFrames = 64;

    private static int Main(string[] args)
    {
        double seconds = 3.0;
        if (args.Length > 1 || (args.Length == 1
            && (!double.TryParse(args[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out seconds)
                || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0.5 || seconds > 60)))
        {
            Console.Error.WriteLine("Usage: dotnet run --project tools/PlanarAcquisitionProbe -c Release -- [seconds: 0.5..60]");
            return 2;
        }
        Console.WriteLine("Planar store-only throughput; repeated, prebuilt buffers; excludes transport, display, recording and conditioning.");
        Console.WriteLine("Runtime: " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription
            + "; AVX2: " + Avx2.IsSupported + "; measurement seconds/case: " + seconds);
        Run(SampleCodeFormat.Int8, 1, seconds);
        Run(SampleCodeFormat.Int8, 2, seconds);
        Run(SampleCodeFormat.Int16, 1, seconds);
        Run(SampleCodeFormat.Int16, 2, seconds);
        Run(SampleCodeFormat.Int16, 4, seconds);
        Run(SampleCodeFormat.Float64, 1, seconds);
        Run(SampleCodeFormat.Float64, 2, seconds);
        return 0;
    }

    private static void Run(SampleCodeFormat format, int channels, double seconds)
    {
        var store = new PlanarAcquisitionStore(channels, format, 1048576, null);
        var frame = new PlanarFrameGroup
        {
            // Metadata only: the timed loop is not paced at this rate.
            Format = format, SampleRateHz = 1.0, SampleCount = FrameSamples
        };
        if (format == SampleCodeFormat.Int8)
        {
            frame.Int8Planes = new sbyte[channels][];
            for (int c = 0; c < channels; c++)
            {
                frame.Int8Planes[c] = new sbyte[FrameSamples];
                for (int i = 0; i < FrameSamples; i++) frame.Int8Planes[c][i] = unchecked((sbyte)(i + c * 37));
            }
        }
        else if (format == SampleCodeFormat.Int16)
        {
            frame.Int16Planes = new short[channels][];
            for (int c = 0; c < channels; c++)
            {
                frame.Int16Planes[c] = new short[FrameSamples];
                for (int i = 0; i < FrameSamples; i++) frame.Int16Planes[c][i] = unchecked((short)(i + c * 257));
            }
        }
        else
        {
            frame.Float64Planes = new double[channels][];
            for (int c = 0; c < channels; c++)
            {
                frame.Float64Planes[c] = new double[FrameSamples];
                for (int i = 0; i < FrameSamples; i++) frame.Float64Planes[c][i] = (i % 256 - 128) / 128.0;
            }
        }
        long next = 0;
        for (int i = 0; i < WarmupFrames; i++) Append(store, frame, ref next);
        long samples = 0;
        Stopwatch watch = Stopwatch.StartNew();
        do
        {
            Append(store, frame, ref next);
            samples += FrameSamples;
        } while (watch.Elapsed.TotalSeconds < seconds);
        watch.Stop();
        int bytesPerSample = format == SampleCodeFormat.Int8 ? 1 : format == SampleCodeFormat.Int16 ? 2 : 8;
        double samplesPerSecond = samples / watch.Elapsed.TotalSeconds;
        Console.WriteLine("{0}, {1} channel(s): {2:F1} MS/s/channel; {3:F2} GB/s aggregate raw input; {4:F2} s; {5} samples/channel",
            format, channels, samplesPerSecond / 1000000.0,
            samplesPerSecond * channels * bytesPerSample / 1000000000.0, watch.Elapsed.TotalSeconds, samples);
    }

    private static void Append(PlanarAcquisitionStore store, PlanarFrameGroup frame, ref long next)
    {
        frame.FirstSampleIndex = next;
        if (!store.AppendFrameGroup(frame)) throw new InvalidOperationException("Store rejected a benchmark frame.");
        next += frame.SampleCount;
    }
}
