using System;
using System.Diagnostics;
using Enf.OcsFFT.Core.Acquisition;

// Models repeated source gaps plus retention pruning. It measures only the
// ledger, not ENF, a chart, an MCU, or actual dropped samples.
internal static class Program
{
    private static int Main()
    {
        const int retained = 1024, events = 20000;
        var ledger = new GapLedger();
        for (int i = 0; i < retained; i++) ledger.RecordGap(2L * i, 2L * i + 1);
        GapLedgerSnapshot frozen = ledger.GetSnapshot();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        bool ok = true;
        for (int i = 0; i < events; i++)
        {
            long g = 2L * (retained + i);
            ledger.RecordGap(g, g + 1);
            ledger.PruneBefore(g - 2L * retained + 2);
            var s = ledger.GetSnapshot();
            if (s.Count != retained || s[0].StartG != g - 2L * retained + 2
                || s[s.Count - 1].StartG != g || s.TotalGapEvents != retained + i + 1
                || s.TotalMissingSamples != retained + i + 1) ok = false;
        }
        sw.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        ok = ok && frozen.Count == retained && frozen[0].StartG == 0
            && frozen[retained - 1].StartG == 2L * (retained - 1)
            && frozen.TotalGapEvents == retained;
        Console.WriteLine("{0}: {1} gaps, {2} retained; {3:F0} ms; {4:F1} MiB allocated on writer thread",
            ok ? "PASS" : "FAIL", events, retained, sw.Elapsed.TotalMilliseconds, allocated / 1048576.0);
        Console.WriteLine("Synthetic ledger only; timing is not an acquisition throughput or board result.");
        return ok ? 0 : 1;
    }
}
