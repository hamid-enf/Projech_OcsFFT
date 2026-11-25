// Real DecodeEvents -> EventDatabase -> ProtocolMatcher on synthetic rows.
// Framework reader is a model; no WPF, physical clock or hardware is involved.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static class DecodeEventIntegrityProbe
{
    private static int pass, fail;
    private static void Check(string name, Func<bool> f)
    {
        bool ok = false;
        try { ok = f(); } catch (Exception ex) { Console.WriteLine("  " + ex.GetType().Name + ": " + ex.Message); }
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private static DecoderRow Row(double t, double end, string label, double? frame, string source = "spi-mosi")
    { return new DecoderRow(t, end, source, label, 1, null, frame); }
    private static int Match(UnifiedCapture c, string pattern, string source = "spi-mosi")
    {
        var p = ProtocolPattern.Parse(pattern); p.Source = source;
        return ProtocolMatcher.Find(new EventDatabase(c), p).Count;
    }
    private static DecoderResult Three(double badEnd, double? badFrame, bool scoped, string source = "spi-mosi")
    {
        double? frame = scoped ? (double?)0.005 : null;
        var r = new DecoderResult();
        r.Rows.Add(Row(.010, .015, "0x55", frame, source));
        r.Rows.Add(Row(.020, badEnd, "0x66", badFrame, source));
        r.Rows.Add(Row(.030, .035, "0x33", frame, source));
        return r;
    }
    private static UnifiedCapture Feed(DecoderResult r, bool forceFallback = false)
    {
        var c = new UnifiedCapture();
        if (forceFallback)
        {
            c.AddEvent(.5, "comment", "user", "a"); c.AddEvent(.6, "comment", "user", "b");
            c.Events.Reverse(); // exercise the adapter's documented slow path
        }
        if (DecodeEvents.AddTo(c, "synthetic", r, "scope") != r.Rows.Count) throw new InvalidOperationException("row count changed");
        return c;
    }
    private static bool BadEnd(double end, bool scoped, bool fallback = false)
    {
        double? f = scoped ? (double?)0.005 : null;
        var r = Three(end, f, scoped); var rows = DecodeEvents.FromDecoderResult("synthetic", r, "scope");
        var c = Feed(r, fallback);
        bool retained = rows.Count == 3 && rows[1].Label.StartsWith("0x66", StringComparison.Ordinal)
            && rows[1].Label.Contains("[uncertain: decoder end=");
        bool wall = Match(c, "66") == 0 && Match(c, "55 66") == 0 && Match(c, "66 33") == 0
            && Match(c, "55 33") == 0 && Match(c, "55") == 1 && Match(c, "33") == 1;
        bool shape = double.IsPositiveInfinity(end) ? rows[1].EndSeconds.HasValue && double.IsPositiveInfinity(rows[1].EndSeconds.Value)
            : !rows[1].EndSeconds.HasValue;
        return retained && wall && shape;
    }
    private static bool BadFrame(double frame)
    {
        var r = Three(.025, frame, true); var rows = DecodeEvents.FromDecoderResult("synthetic", r, "scope"); var c = Feed(r);
        return rows.Count == 3 && rows[0].FrameGroup != null && rows[2].FrameGroup == rows[0].FrameGroup
            && rows[1].FrameGroup == null && rows[1].Label.Contains("[uncertain: decoder frame start=")
            && Match(c, "66") == 0 && Match(c, "55 33") == 0 && Match(c, "55") == 1 && Match(c, "33") == 1;
    }
    private static bool ValidFrameAndPoint()
    {
        var r = new DecoderResult(); r.Rows.Add(Row(.01, .01, "0x55", .01)); r.Rows.Add(Row(.02, .03, "0x33", .01));
        var rows = DecodeEvents.FromDecoderResult("synthetic", r, "scope"); var c = Feed(r);
        return rows[0].EndSeconds == null && rows[0].FrameGroup != null && rows[0].FrameGroup == rows[1].FrameGroup
            && rows[0].Label == "0x55" && Match(c, "55 33") == 1;
    }
    private static bool LegacyNoFrame()
    {
        var r = new DecoderResult(); r.Rows.Add(Row(.01, .015, "0x55", null)); r.Rows.Add(Row(.02, .025, "0x33", null));
        var rows = DecodeEvents.FromDecoderResult("synthetic", r); var c = Feed(r);
        return rows[0].FrameGroup == null && rows[0].Label == "0x55" && Match(c, "55 33") == 1;
    }
    private static bool IndependentFrames()
    {
        var r = new DecoderResult(); r.Rows.Add(Row(.01, .015, "0x55", .005)); r.Rows.Add(Row(.02, .025, "0x33", .018));
        var rows = DecodeEvents.FromDecoderResult("synthetic", r); var c = Feed(r);
        return rows[0].FrameGroup != rows[1].FrameGroup && Match(c, "55 33") == 0 && Match(c, "55") == 1 && Match(c, "33") == 1;
    }
    private static bool CrossProtocol()
    {
        var r = Three(double.NaN, null, false, "uart-rx"); var c = Feed(r);
        return Match(c, "66", "uart-rx") == 0 && Match(c, "55 66", "uart-rx") == 0 && Match(c, "55", "uart-rx") == 1;
    }
    private static bool ScopeIsolation()
    {
        var good = new DecoderResult(); good.Rows.Add(Row(.01, .015, "0x55", .005)); good.Rows.Add(Row(.03, .035, "0x33", .005));
        var other = new DecoderResult(); other.Rows.Add(Row(.02, double.NaN, "0x66", .018));
        var c = new UnifiedCapture(); DecodeEvents.AddTo(c, "synthetic", good, "A"); DecodeEvents.AddTo(c, "synthetic", other, "B");
        // Explicit different frames must not damage a valid, separate frame;
        // the suspect row itself cannot be matched.
        return Match(c, "55 33") == 1 && Match(c, "66") == 0;
    }
    private static bool SavedUncertainty()
    {
        var c = Feed(Three(double.NaN, .005, true));
        CaptureFile.SaveUnifiedNew("uncertain-timing.enfcap", c);
        var loaded = CaptureFile.LoadUnified("uncertain-timing.enfcap");
        return loaded.Events.Count == 3 && loaded.Events[1].Label.Contains("[uncertain: decoder end=")
            && Match(loaded, "66") == 0 && Match(loaded, "55 66") == 0 && Match(loaded, "55") == 1;
    }
    private static bool ErrorAndStart()
    {
        var failed = new DecoderResult { Error = "bad input" }; failed.Rows.Add(Row(1, 2, "0x77", null));
        if (DecodeEvents.FromDecoderResult("synthetic", failed).Count != 0) return false;
        var r = new DecoderResult(); r.Rows.Add(Row(double.NaN, 1, "0x77", null));
        var capture = new UnifiedCapture(); capture.Events.AddRange(DecodeEvents.FromDecoderResult("synthetic", r));
        return new EventDatabase(capture).NonFiniteStarts == 1 && Match(capture, "77") == 0;
    }
    private static int Main()
    {
        double[] ends = { double.NaN, double.PositiveInfinity, double.NegativeInfinity, .019 };
        string[] names = { "NaN", "+Infinity", "-Infinity", "reversed" };
        for (int i = 0; i < ends.Length; i++)
        {
            int at = i;
            Check(names[i] + " end is visible but not searchable, legacy", () => BadEnd(ends[at], false));
            Check(names[i] + " end is visible but not searchable, scoped", () => BadEnd(ends[at], true));
        }
        double[] frames = { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, .021 };
        string[] fnames = { "NaN", "+Infinity", "-Infinity", "negative", "after row" };
        for (int i = 0; i < frames.Length; i++) { int at = i; Check(fnames[i] + " frame time cannot certify a match or join", () => BadFrame(frames[at])); }
        Check("valid point and same observed frame stay searchable", ValidFrameAndPoint);
        Check("legacy unknown frame remains compatible", LegacyNoFrame);
        Check("distinct valid frames remain separate", IndependentFrames);
        Check("invalid end also protects non-SPI decoded rows", CrossProtocol);
        Check("bad row in another explicit frame does not erase a valid frame", ScopeIsolation);
        Check("uncertainty survives save/load through Framework reader model", SavedUncertainty);
        Check("invalid row survives the legacy insertion path as uncertain", () => BadEnd(double.NaN, true, true));
        Check("decoder errors and nonfinite starts retain existing refusal behavior", ErrorAndStart);
        Console.WriteLine("DECODE EVENT INTEGRITY: " + pass + " passed / " + fail + " failed; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
