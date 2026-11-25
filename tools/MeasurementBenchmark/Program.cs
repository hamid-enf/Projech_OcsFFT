using System;
using System.Diagnostics;
using Enf.OcsFFT.Core.Signals;

// An isolated measurement microbenchmark, not a chart/transport benchmark.
// Run in both Release and Debug, and compare on the same machine/runtime.
internal static class Program
{
    private static void Main()
    {
        double[] chunk = new double[4096];
        for (int i = 0; i < chunk.Length; i++) chunk[i] = 1.6 + 0.9 * Math.Sin(i * Math.PI / 100);
        foreach (long window in new long[] { 0, 4000, 200000, 5000000 })
        {
            var m = new RunningMeasurements();
            m.SetRecordWindow(window);
            // Fill and warm up each window before measuring steady state.
            int warm = Math.Max(2000, (int)(window / chunk.Length) + 10);
            for (int i = 0; i < warm; i++) m.Add(chunk);
            Stopwatch sw = Stopwatch.StartNew();
            const int chunks = 5000;
            for (int i = 0; i < chunks; i++) m.Add(chunk);
            sw.Stop();
            Console.WriteLine("window={0} throughput={1:F2} MS/s elapsed={2:F3}s count={3} min={4:R} max={5:R}",
                window, chunks * (double)chunk.Length / sw.Elapsed.TotalSeconds / 1000000.0,
                sw.Elapsed.TotalSeconds, m.Count, m.Min, m.Max);
        }
    }
}
