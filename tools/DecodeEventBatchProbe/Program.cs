// Compare the product event adapter to the old per-event sorted insertion.
// Deterministic synthetic fixtures; timing is not WPF or hardware throughput.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class DecodeEventBatchProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static DecoderResult Result(int count)
    {
        var r = new DecoderResult();
        // Different source tracks are deliberately emitted in decoder order,
        // not time order, as full-duplex SPI does.
        for (int lane = 0; lane < 2; lane++) for (int i = 0; i < count; i++)
        {
            double t = (i / 2) / 1000000.0; // duplicate timestamps exercise stability
            r.Rows.Add(new DecoderRow(t, t + 0.25 / 1000000.0, lane == 0 ? "spi-mosi" : "spi-miso",
                "0x" + (i & 255).ToString("X2"), lane + 1, null, (i / 7) / 1000000.0));
        }
        return r;
    }
    private static int Reference(UnifiedCapture capture, string source, DecoderResult result)
    {
        int count = 0;
        foreach (CaptureEvent e in DecodeEvents.FromDecoderResult(source, result))
        {
            CaptureEvent stored = e.EndSeconds.HasValue
                ? capture.AddSpanEvent(e.TimeSeconds, e.EndSeconds.Value, e.Kind, e.Source, e.Label)
                : capture.AddEvent(e.TimeSeconds, e.Kind, e.Source, e.Label);
            stored.Lane = e.Lane; stored.FrameGroup = e.FrameGroup; count++;
        }
        return count;
    }
    private static UnifiedCapture Existing(bool unsorted = false)
    {
        var c = new UnifiedCapture(); c.AddEvent(0.0, "user", "user", "before");
        c.AddEvent(0.000003, "user", "user", "equal-time existing");
        c.AddSpanEvent(0.000006, 0.000007, "trigger", "user", "existing span");
        c.AddEvent(1.0, "user", "user", "after");
        if (unsorted) { CaptureEvent x = c.Events[0]; c.Events.RemoveAt(0); c.Events.Add(x); }
        return c;
    }
    private static bool Equal(UnifiedCapture a, UnifiedCapture b)
    {
        if (a.Events.Count != b.Events.Count) return false;
        for (int i = 0; i < a.Events.Count; i++)
        {
            CaptureEvent x = a.Events[i], y = b.Events[i];
            if (x.TimeSeconds != y.TimeSeconds || x.EndSeconds != y.EndSeconds || x.Kind != y.Kind
                || x.Source != y.Source || x.Label != y.Label || x.Lane != y.Lane || x.Channel != y.Channel
                || x.FrameGroup != y.FrameGroup) return false;
        }
        return true;
    }
    private static string Invoke(UnifiedCapture cap, DecoderResult r, bool reference)
    {
        try { if (reference) Reference(cap, "bus", r); else DecodeEvents.AddTo(cap, "bus", r); return "none"; }
        catch (Exception e) { return e.GetType().FullName + ": " + e.Message; }
    }
    public static int Main(string[] args)
    {
        bool bench = args.Length == 1 && args[0] == "--benchmark";
        if (args.Length > 1 || (args.Length == 1 && !bench)) return 2;
        DecoderResult r = Result(2000); UnifiedCapture old = Existing(), actual = Existing();
        int oldCount = Reference(old, "bus", r), newCount = DecodeEvents.AddTo(actual, "bus", r);
        Check("4000 duplex events exactly equal the original insertion, including ties and frame keys", oldCount == newCount && Equal(old, actual));
        old = new UnifiedCapture(); actual = new UnifiedCapture(); Reference(old, "bus", r); DecodeEvents.AddTo(actual, "bus", r);
        Check("an empty capture retains the entire incoming tail", Equal(old, actual) && actual.Events.Count == 4000);
        var chronological = Result(600); DecoderDisplayOrder.SortChronologically(chronological);
        old = Existing(); actual = Existing(); Reference(old, "bus", chronological); DecodeEvents.AddTo(actual, "bus", chronological);
        Check("preordered overlapping batches preserve the reference order and tie handling", Equal(old, actual));
        var tail = new DecoderResult();
        tail.Rows.Add(new DecoderRow(0.1, 0.11, "spi-mosi", "0x11", 1));
        tail.Rows.Add(new DecoderRow(0.5, 0.51, "spi-miso", "0x22", 2));
        tail.Rows.Add(new DecoderRow(1.1, 1.11, "spi-mosi", "0x33", 1));
        tail.Rows.Add(new DecoderRow(1.2, 1.21, "spi-miso", "0x44", 2));
        old = Existing(); actual = Existing(); Reference(old, "bus", tail); DecodeEvents.AddTo(actual, "bus", tail);
        Check("overlapping merge retains trailing incoming events", Equal(old, actual) && actual.Events.Count == 8);
        var appended = new DecoderResult();
        appended.Rows.Add(new DecoderRow(1.0, 1.001, "spi-mosi", "0xAA", 1));
        appended.Rows.Add(new DecoderRow(1.0, 1.002, "spi-miso", "0xBB", 2));
        appended.Rows.Add(new DecoderRow(1.1, 1.101, "spi-mosi", "0xCC", 1));
        old = Existing(); actual = Existing(); var appendList = actual.Events; var appendTail = actual.Events[actual.Events.Count - 1];
        Reference(old, "bus", appended); DecodeEvents.AddTo(actual, "bus", appended);
        Check("ordered append keeps existing ties first and retains list and event identity", Equal(old, actual)
            && Object.ReferenceEquals(appendList, actual.Events) && Object.ReferenceEquals(appendTail, actual.Events[3]));
        var listIdentity = actual.Events; CaptureEvent objectIdentity = actual.Events[0];
        DecodeEvents.AddTo(actual, "other", Result(1));
        Check("batch retains public list identity and existing event object identity", Object.ReferenceEquals(listIdentity, actual.Events)
            && actual.Events.Contains(objectIdentity));
        bool randomized = true; var rng = new Random(457);
        for (int test = 0; test < 100; test++)
        {
            var mixed = new DecoderResult();
            for (int j = 0; j < 70; j++)
            {
                double t = rng.Next(0, 20) / 1000000.0; int lane = rng.Next(0, 3);
                mixed.Rows.Add(new DecoderRow(t, t + (rng.Next(0, 3) / 10000000.0), "source-" + lane,
                    "0x" + rng.Next(0, 256).ToString("X2"), lane, null, rng.Next(0, 4) / 1000000.0));
            }
            old = Existing(); actual = Existing(); Reference(old, "fuzz", mixed); DecodeEvents.AddTo(actual, "fuzz", mixed);
            randomized &= Equal(old, actual);
        }
        Check("100 mixed random event batches match reference insertion field-for-field", randomized);
        old = Existing(true); actual = Existing(true);
        Reference(old, "bus", r); DecodeEvents.AddTo(actual, "bus", r);
        Check("preexisting out-of-order public list retains historical behavior", Equal(old, actual));
        var bad = new DecoderResult(); bad.Rows.Add(new DecoderRow(0.1, 0.2, "uart-rx", "0xAA", 2));
        bad.Rows.Add(new DecoderRow(double.NaN, double.NaN, "uart-rx", "0xBB", 2));
        old = Existing(); actual = Existing(); string oldError = Invoke(old, bad, true), newError = Invoke(actual, bad, false);
        Check("invalid later event keeps same error and partial insertion", oldError == newError && oldError != "none" && Equal(old, actual));
        var failed = new DecoderResult { Error = "decoder failed" }; old = Existing(); actual = Existing();
        Check("failed decoder adds zero events", DecodeEvents.AddTo(actual, "bus", failed) == 0 && Equal(old, actual));
        if (bench)
        {
            r = Result(30000); old = new UnifiedCapture(); actual = new UnifiedCapture();
            var sw = Stopwatch.StartNew(); Reference(old, "bus", r); sw.Stop(); long before = sw.ElapsedMilliseconds;
            sw.Restart(); DecodeEvents.AddTo(actual, "bus", r); sw.Stop(); long after = sw.ElapsedMilliseconds;
            Check("60000 synthetic duplex events preserve exact ordering and metadata", Equal(old, actual),
                "reference=" + before + "ms product=" + after + "ms (synthetic, not throughput)");
            r = Result(30000); DecoderDisplayOrder.SortChronologically(r); old = new UnifiedCapture(); actual = new UnifiedCapture();
            sw.Restart(); Reference(old, "bus", r); sw.Stop(); before = sw.ElapsedMilliseconds;
            sw.Restart(); DecodeEvents.AddTo(actual, "bus", r); sw.Stop(); after = sw.ElapsedMilliseconds;
            Check("60000 preordered synthetic events preserve exact ordering and metadata", Equal(old, actual),
                "reference-first=" + before + "ms product-second=" + after + "ms (synthetic, not throughput)");
            r = Result(30000); DecoderDisplayOrder.SortChronologically(r); old = new UnifiedCapture(); actual = new UnifiedCapture();
            sw.Restart(); DecodeEvents.AddTo(actual, "bus", r); sw.Stop(); after = sw.ElapsedMilliseconds;
            sw.Restart(); Reference(old, "bus", r); sw.Stop(); before = sw.ElapsedMilliseconds;
            Check("60000 preordered events also match with reversed timing order", Equal(old, actual),
                "product-first=" + after + "ms reference-second=" + before + "ms (synthetic, order/GC confounder)");
        }
        Console.WriteLine("DECODE EVENT BATCH: " + pass + " passed / " + fail + " failed; synthetic only"); return fail == 0 ? 0 : 1;
    }
}
