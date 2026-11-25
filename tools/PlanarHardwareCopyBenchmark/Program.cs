using System;
using System.Diagnostics;
using Enf.OcsFFT.Core.Acquisition;

// Isolated store-to-compatibility-buffer copy; not an ingestion or UI test.
internal static class Program
{
    private static void Main()
    {
        const int count = 356, loops = 50000;
        var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
        var frame = new PlanarFrameGroup
        {
            FirstSampleIndex = 0, SampleCount = count, SampleRateHz = 2000000,
            Format = SampleCodeFormat.Int16,
            Int16Planes = new short[][] { new short[count], new short[count] }
        };
        for (int i = 0; i < count; i++)
        {
            frame.Int16Planes[0][i] = (short)(i - 128);
            frame.Int16Planes[1][i] = (short)(128 - i);
        }
        if (!store.AppendFrameGroup(frame)) throw new Exception("Append failed");
        var snapshot = store.CaptureSnapshot();
        var maps = new ChannelLinearMap[2];
        var values = new double[][] { new double[count], new double[count] };
        for (int i = 0; i < 1000; i++)
            if (!store.TryCopySynchronizedHardwareFrame(snapshot, 0, count, maps, values)) throw new Exception("Warmup failed");
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < loops; i++)
            if (!store.TryCopySynchronizedHardwareFrame(snapshot, 0, count, maps, values)) throw new Exception("Copy failed");
        sw.Stop();
        for (int i = 0; i < count; i++)
            if (values[0][i] != i - 128 || values[1][i] != 128 - i) throw new Exception("Copy mismatch");
        Console.WriteLine("{0:F2} MS/s (both channels); {1:F3} ms", loops * count * 2.0 / sw.Elapsed.TotalSeconds / 1e6, sw.Elapsed.TotalMilliseconds);
    }
}
