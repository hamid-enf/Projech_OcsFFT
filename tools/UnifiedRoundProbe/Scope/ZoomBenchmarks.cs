// Optional measurements, not pass/fail UI, hardware or whole-process limits.
using System;
using System.Diagnostics;
using System.IO;
using Enf.OcsFFT.Core.Capture;

internal static class ZoomBenchmarks
{
    private static void Ledger(int count)
    {
        var capture = new CaptureData { Samples = new double[200000], SampleRateHz = 1000,
            Gaps = new CaptureGap[count], GapsTotalMissing = count };
        for (int i = 0; i < count; i++) capture.Gaps[i] = new CaptureGap(100000, 1);
        for (int i = 0; i < 5; i++) CaptureGapBoundaries.ForWindow(capture, 200000, 0, 200000);
        var times = new double[100];
        for (int i = 0; i < times.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            CaptureGapBoundaries.ForWindow(capture, 200000, i, 100000);
            times[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        }
        Array.Sort(times);
        Console.WriteLine("ledger={0} p50={1:F4}ms p95={2:F4}ms max={3:F4}ms (100 windows)",
            count, times[50], times[95], times[99]);
        if (count != 0)
        {
            capture.Gaps[count / 2] = new CaptureGap(-1, 1);
            try { CaptureGapBoundaries.ForWindow(capture, 200000, 0, 200000); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("An in-place ledger mutation escaped validation.");
        }
    }

    internal static int Run()
    {
        try
        {
            Console.WriteLine("Synthetic measurements, not WPF/board timing or peak-memory acceptance.");
            foreach (int count in new[] { 0, 1000, 10000, 100000 }) Ledger(count);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            using (Process process = Process.GetCurrentProcess())
            {
                process.Refresh();
                Console.WriteLine("before cycles: managed={0} working-set={1} peak-working-set={2} bytes",
                    GC.GetTotalMemory(false), process.WorkingSet64, process.PeakWorkingSet64);
                for (int i = 0; i < 6; i++)
                {
                    WeakReference[] refs = Program.BuildRetire(i);
                    bool collected = Program.CollectEventually(refs);
                    process.Refresh();
                    Console.WriteLine("cycle={0} owner/source/pyramid alive={1}/{2}/{3} managed={4} working-set={5} peak-working-set={6} bytes",
                        i + 1, refs[0].IsAlive, refs[1].IsAlive, refs[2].IsAlive,
                        GC.GetTotalMemory(false), process.WorkingSet64, process.PeakWorkingSet64);
                    if (!collected) throw new InvalidOperationException("Pyramid lifetime did not retire within the test's GC window.");
                }
            }
            Console.WriteLine("ZOOM BENCHMARK PASS; memory includes other process activity and OS retention.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ZOOM BENCHMARK FAIL: " + ex);
            return 1;
        }
    }
}
