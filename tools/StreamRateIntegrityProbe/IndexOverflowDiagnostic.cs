using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;

// Adversarial metadata and forced counter limits; never a physical board test.
// The device's rejected samples must be counted and the next valid frame must
// stay intact. Cumulative gaps cannot wrap across Reset() epochs.
internal static class IndexOverflowDiagnostic
{
    private static int pass, fail;
    private static void Check(bool ok, string name)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private static long Count(object o, string name)
    {
        var p = o.GetType().GetProperty(name);
        return p == null ? -1 : Convert.ToInt64(p.GetValue(o, null));
    }
    private static bool Flag(object o, string name)
    {
        var p = o.GetType().GetProperty(name);
        return p != null && (bool)p.GetValue(o, null);
    }
    private static void Set(object o, string name, object value)
    {
        o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(o, value);
    }
    private static void BasicBoundary()
    {
        var dev = new FakeDevice(); var tap = new DeviceStreamSource(dev, "CH1", 48000, 32);
        var stage = new PumpedSampleSource(tap, 32);
        dev.Push(long.MaxValue - 1, 48000, 1, 2, 3);
        dev.Push(0, 48000, 4, 5);
        Check(Count(tap, "InvalidIndexFrames") == 1 && Count(tap, "InvalidIndexSamples") == 3,
            "unrepresentable exclusive end rejects and counts the entire frame");
        Check(Flag(tap, "IndexIntegrityAnomaly") && Flag(stage, "IndexIntegrityAnomaly"),
            "direct and pumped consumers can see the rejected index immediately");
        double[] values = new double[4]; long index;
        int n = tap.GenerateIntoSegments(values, 4, out index);
        Check(n == 2 && index == 0 && values[0] == 4 && values[1] == 5
            && tap.GapCount == 0 && tap.GapSamples == 0,
            "next valid frame survives with its actual index and no invented hole");
        dev.Push(-1, 96000, 6, 7); dev.Push(long.MaxValue, 96000, 8);
        Check(Count(tap, "InvalidIndexFrames") == 3 && Count(tap, "InvalidIndexSamples") == 6
            && tap.SampleRateHz == 48000 && tap.BufferedCount == 0,
            "negative/start-max metadata are counted and cannot change rate or samples");
        tap.Reset();
        Check(Count(tap, "InvalidIndexFrames") == 3 && Count(tap, "InvalidIndexSamples") == 6,
            "Reset preserves rejection diagnostics");
        dev.Push(long.MaxValue - 1, 48000, 9);
        n = tap.GenerateIntoSegments(values, 1, out index);
        Check(n == 1 && index == long.MaxValue - 1 && values[0] == 9
            && tap.EmitWireIndex == long.MaxValue && tap.GapSamples >= 0,
            "last representable exclusive end is accepted without wrapping");
        stage.Dispose(); tap.Dispose();
    }
    private static void MultipleEpochs()
    {
        var dev = new FakeDevice(); var tap = new DeviceStreamSource(dev, "CH1", 48000, 32);
        dev.Push(0, 48000, 1); dev.Push(long.MaxValue - 2, 48000, 2);
        Check(tap.GapSamples == long.MaxValue - 3 && !Flag(tap, "GapSamplesSaturated"),
            "near-maximum gap stays exact");
        tap.Reset(); dev.Push(0, 48000, 3); dev.Push(3, 48000, 4);
        Check(tap.GapSamples == long.MaxValue - 1 && !Flag(tap, "GapSamplesSaturated"),
            "run-cumulative gaps across reset remain exact before the boundary");
        tap.Reset(); dev.Push(0, 48000, 5); dev.Push(3, 48000, 6);
        Check(tap.GapSamples == long.MaxValue && Flag(tap, "GapSamplesSaturated") && tap.GapCount == 3,
            "unrepresentable cumulative gap saturates and explicitly marks uncertainty");
        Set(tap, "_gapCount", int.MaxValue);
        dev.Push(5, 48000, 7);
        Check(tap.GapCount == int.MaxValue && Flag(tap, "GapCountSaturated"),
            "gap-event count cannot wrap silently");
        tap.Dispose();
    }
    private static void LocalRingRebase()
    {
        var dev = new FakeDevice(); var tap = new DeviceStreamSource(dev, "CH1", 48000, 32);
        // Simulate the local ring's lifetime counters near their representable
        // limit; the empty ring has no pending segment boundaries to rewrite.
        Set(tap, "_appended", long.MaxValue - 3); Set(tap, "_drained", long.MaxValue - 3);
        dev.Push(0, 48000, 10, 11, 12, 13, 14, 15, 16, 17);
        double[] values = new double[8]; long index;
        int n = tap.GenerateIntoSegments(values, 8, out index);
        bool exact = n == 8 && index == 0 && tap.BufferedCount == 0;
        for (int i = 0; exact && i < n; i++) exact &= values[i] == 10 + i;
        try
        {
            dev.Push(8, 48000, 18);
            n = tap.GenerateIntoSegments(values, 1, out index);
            exact &= n == 1 && index == 8 && values[0] == 18 && tap.BufferedCount == 0;
        }
        catch (Exception) { exact = false; }
        Check(exact, "local ring coordinates rebase and keep accepting samples after the limit");
        tap.Dispose();
    }
    private static void RebaseWithPendingBoundary()
    {
        var dev = new FakeDevice(); var tap = new DeviceStreamSource(dev, "CH1", 48000, 32);
        dev.Push(10, 48000, 1, 2); dev.Push(14, 48000, 3, 4);
        long shift = (long.MaxValue - 8) / 32 * 32;
        Set(tap, "_appended", shift + 4); Set(tap, "_drained", shift);
        Set(tap, "_wireCursorLocal", shift);
        var q = (Queue<long>)typeof(DeviceStreamSource).GetField("_segLocal", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tap);
        q.Clear(); q.Enqueue(shift + 2);
        var more = new double[28]; for (int i = 0; i < more.Length; i++) more[i] = 100 + i;
        dev.Push(16, 48000, more);
        var values = new double[32]; long index;
        long localEnd = (long)typeof(DeviceStreamSource).GetField("_appended", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tap);
        int a = tap.GenerateIntoSegments(values, 32, out index);
        bool exact = localEnd >= 0 && a == 2 && index == 10 && values[0] == 1 && values[1] == 2;
        int b = tap.GenerateIntoSegments(values, 32, out index);
        exact &= b == 30 && index == 14 && values[0] == 3 && values[1] == 4;
        for (int i = 0; exact && i < more.Length; i++) exact &= values[i + 2] == more[i];
        Check(exact && tap.BufferedCount == 0 && tap.GapCount == 1 && tap.GapSamples == 2,
            "rebasing keeps buffered samples and pending wire-gap boundary intact");
        tap.Dispose();
    }
    private static void RebaseVariousCapacities()
    {
        bool exact = true;
        foreach (int capacity in new[] { 1, 3, 7, 31, 33, 256 })
        {
            var dev = new FakeDevice(); var tap = new DeviceStreamSource(dev, "CH1", 48000, capacity);
            Set(tap, "_appended", long.MaxValue); Set(tap, "_drained", long.MaxValue);
            dev.Push(0, 48000, 7);
            var sample = new double[1]; long first;
            int n = tap.GenerateIntoSegments(sample, 1, out first);
            exact &= n == 1 && first == 0 && sample[0] == 7;
            dev.Push(1, 48000, 8);
            int m = tap.GenerateIntoSegments(sample, 1, out first);
            exact &= m == 1 && first == 1 && sample[0] == 8 && tap.BufferedCount == 0;
            tap.Dispose();
        }
        Check(exact, "rebase preserves modulo positions for unit and non-power-of-two capacities");
    }
    public static int Main()
    {
        try { BasicBoundary(); MultipleEpochs(); LocalRingRebase(); RebaseWithPendingBoundary(); RebaseVariousCapacities(); }
        catch (Exception ex) { fail++; Console.WriteLine("[ERROR] " + ex); }
        Console.WriteLine("STREAM INDEX: " + pass + " passed / " + fail + " failed (synthetic limits, not a board)");
        return fail == 0 ? 0 : 1;
    }
}
