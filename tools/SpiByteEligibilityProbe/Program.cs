// Real SPI + DecodeEvents + CaptureFile + ProtocolMatcher with independently
// constructed bus samples; extracted product live-offset method, not WPF.
// Synthetic only; the JSON reader is a partial Framework model, not Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal sealed class SpiByteEligibility
{
    private static int pass, fail;
    // INSERT_OFFSET_METHOD
    // INSERT_TIMELINE_METHOD
    // INSERT_REBUILD_METHOD
    // Minimal fake UI fields used solely by the actual timeline method.
    private LogicCapture _capture;
    private UnifiedCapture _eventCapture;
    private EventDatabase _events;
    private readonly List<ProtocolMatch> _patternMatches = new List<ProtocolMatch>();
    private int _patternMatchIndex = 123;
    private readonly FakeText SearchStatus = new FakeText();
    private readonly FakeText TimelineHeaderText = new FakeText();
    private readonly FakeStrip TimelineStrip = new FakeStrip();
    private sealed class FakeText { public string Text; }
    private sealed class FakeStrip { public EventDatabase Last; public void SetEvents(EventDatabase events) { Last = events; } }
    private void SyncTimelineWindow() { }
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static void Level(List<uint> w, int clk, int data, int cs, int count)
    { uint v = (uint)(clk | data << 1 | cs << 2); for (int i = 0; i < count; i++) w.Add(v); }
    private static void One(List<uint> w, int bits, uint value, int cpol, int cpha, int active, bool lsb)
    {
        for (int i = 0; i < bits; i++)
        {
            int shift = lsb ? i : bits - i - 1;
            int bit = (int)((value >> shift) & 1u);
            if (cpha == 0)
            {
                Level(w, cpol, bit, active, 3); Level(w, 1 - cpol, bit, active, 3); Level(w, cpol, bit, active, 3);
            }
            else
            {
                Level(w, 1 - cpol, bit, active, 3); Level(w, cpol, bit, active, 3);
            }
        }
    }
    private static uint[] Wire(int bits, uint first, uint second, bool separate, int cpol = 0, int cpha = 0, bool activeHigh = false, bool lsb = false)
    {
        int active = activeHigh ? 1 : 0, idle = 1 - active;
        var w = new List<uint>(); Level(w, cpol, 0, idle, 6); Level(w, cpol, 0, active, 6);
        One(w, bits, first, cpol, cpha, active, lsb);
        if (separate) { Level(w, cpol, 0, idle, 6); Level(w, cpol, 0, active, 6); }
        One(w, bits, second, cpol, cpha, active, lsb); Level(w, cpol, 0, idle, 6); return w.ToArray();
    }
    private static DecoderResult Decode(int bits, bool separate, int cpol = 0, int cpha = 0, bool activeHigh = false, bool lsb = false)
    {
        var c = new DecoderConfig(); c.MapPin("sclk", 0); c.MapPin("mosi", 1); c.MapPin("cs", 2);
        c.SetOption("bits", bits.ToString(CultureInfo.InvariantCulture));
        c.SetOption("cpol", cpol.ToString(CultureInfo.InvariantCulture)); c.SetOption("cpha", cpha.ToString(CultureInfo.InvariantCulture));
        c.SetOption(SpiDecoder.CsPolarityOption, activeHigh ? "high" : "low"); c.SetOption(SpiDecoder.BitOrderOption, lsb ? "lsb" : "msb");
        return new SpiDecoder().Decode(new LogicCapture(Wire(bits, 0x55, 0x33, separate, cpol, cpha, activeHigh, lsb), 80000000, 3), c);
    }
    private static int Matches(UnifiedCapture capture, string bytes)
    {
        var p = ProtocolPattern.Parse(bytes); p.Source = "spi-mosi";
        return ProtocolMatcher.Find(new EventDatabase(capture), p).Count;
    }
    private static UnifiedCapture Feed(DecoderResult r)
    {
        var capture = new UnifiedCapture(); DecodeEvents.AddTo(capture, "spi-1", r); return capture;
    }
    private static int Matches(DecoderResult r, string bytes) { return Matches(Feed(r), bytes); }
    public static int Main()
    {
        int wrong = 0; string first = "";
        for (int bits = 1; bits <= 32; bits++)
        {
            DecoderResult r = Decode(bits, false);
            bool valid = r.Error == null && r.Rows.Count == 2;
            if (valid) foreach (DecoderRow row in r.Rows)
            {
                bool eligible = ProtocolMatcher.ParseLabelByte(row.Text).HasValue;
                valid &= eligible == (bits == 8);
                valid &= bits == 8 ? !row.Text.Contains("[non-byte:") : row.Text.Contains("[non-byte:");
            }
            if (!valid) { wrong++; if (first.Length == 0) first = bits + " bits: " + (r.Rows.Count > 0 ? r.Rows[0].Text : "no row"); }
        }
        Check("all 1..32-bit SPI words retain their width and only 8-bit words are byte-searchable", wrong == 0, "wrong=" + wrong + " " + first);
        DecoderResult seven = Decode(7, false), eight = Decode(8, false), separate = Decode(8, true);
        Check("7-bit 0x55,0x33 cannot satisfy a byte pattern", Matches(seven, "55 33") == 0, "matches=" + Matches(seven, "55 33"));
        Check("8-bit 0x55,0x33 in one CS frame still matches", Matches(eight, "55 33") == 1, "matches=" + Matches(eight, "55 33"));
        Check("byte matcher must not join adjacent separate CS transactions", Matches(separate, "55 33") == 0, "matches=" + Matches(separate, "55 33"));
        Check("a byte in either individual transaction remains searchable", Matches(separate, "55") == 1 && Matches(separate, "33") == 1);

        // Two independent decode results can share the human source, lane and
        // observed CS time. The actual UI timeline method must not combine them.
        var firstInstance = new DecoderResult(); firstInstance.Rows.Add(eight.Rows[0]);
        var secondInstance = new DecoderResult(); secondInstance.Rows.Add(eight.Rows[1]);
        var failedInstance = new DecoderResult { Error = "synthetic failure" };
        var stack = new List<KeyValuePair<string, DecoderResult>> {
            new KeyValuePair<string, DecoderResult>("SPI", firstInstance),
            new KeyValuePair<string, DecoderResult>("SPI", failedInstance),
            new KeyValuePair<string, DecoderResult>("SPI", null),
            new KeyValuePair<string, DecoderResult>("SPI", secondInstance) };
        var ui = new SpiByteEligibility();
        ui._capture = new LogicCapture(Wire(8, 0x55, 0x33, false), 80000000, 3);
        ui._patternMatches.Add(new ProtocolMatch()); ui.RebuildTimeline(stack);
        UnifiedCapture instances = ui._eventCapture;
        Check("separate timeline decoder instances never join shared CS-time frames", instances != null
            && instances.Events.Count == 2 && instances.Events[0].Source == "spi-mosi" && instances.Events[1].Source == "spi-mosi"
            && instances.Events[0].FrameGroup != instances.Events[1].FrameGroup
            && Matches(instances, "55 33") == 0 && Matches(instances, "55") == 1 && Matches(instances, "33") == 1
            && ui._patternMatchIndex == -1 && ui._patternMatches.Count == 0 && ui.SearchStatus.Text == ""
            && Object.ReferenceEquals(ui.TimelineStrip.Last, ui._events) && ui.TimelineHeaderText.Text.Length > 0);
        CaptureFile.SaveUnifiedNew("spi-instance-roundtrip.enfcap", instances);
        UnifiedCapture restoredInstances = CaptureFile.LoadUnified("spi-instance-roundtrip.enfcap");
        Check("instance scopes survive save/load and still keep matches separate", restoredInstances.Events.Count == 2
            && restoredInstances.Events[0].FrameGroup == instances.Events[0].FrameGroup
            && restoredInstances.Events[1].FrameGroup == instances.Events[1].FrameGroup
            && Matches(restoredInstances, "55 33") == 0);
        var sameInstance = new List<KeyValuePair<string, DecoderResult>> { new KeyValuePair<string, DecoderResult>("SPI", eight) };
        ui.RebuildTimeline(sameInstance);
        Check("one timeline decoder instance can still match bytes within its frame", Matches(ui._eventCapture, "55 33") == 1);
        // OPEN diagnostic, not a behavior pass: a foreign BYTE currently
        // resets the single active matcher run even when it belongs to a
        // separately scoped decoder. A valid match in instance A can vanish.
        var interloper = new DecoderResult();
        double between = (eight.Rows[0].EndSeconds + eight.Rows[1].StartSeconds) / 2.0;
        interloper.Rows.Add(new DecoderRow(between, between, "spi-mosi", "0x99", 1, null,
            eight.Rows[0].TransactionStartSeconds));
        var interleavedStack = new List<KeyValuePair<string, DecoderResult>> {
            new KeyValuePair<string, DecoderResult>("SPI", eight),
            new KeyValuePair<string, DecoderResult>("SPI", interloper) };
        ui.RebuildTimeline(interleavedStack);
        Check("OPEN diagnostic: interleaved foreign bytes currently hide a same-instance match",
            Matches(ui._eventCapture, "55 33") == 0, "known false-negative, not a pass for multi-instance search");
        var noKind = new DecoderResult(); noKind.Rows.Add(new DecoderRow(0.0, 0.0, "", "0x11", 1, null, 0.0));
        ui.RebuildTimeline(new List<KeyValuePair<string, DecoderResult>> { new KeyValuePair<string, DecoderResult>("custom-source", noKind) });
        Check("timeline frame scope never changes the event source fallback", ui._eventCapture.Events.Count == 1
            && ui._eventCapture.Events[0].Source == "custom-source");

        int errors = 0, cases = 0; string detail = "";
        for (int cp = 0; cp < 2; cp++) for (int phase = 0; phase < 2; phase++)
            for (int active = 0; active < 2; active++) for (int order = 0; order < 2; order++)
            {
                DecoderResult together = Decode(8, false, cp, phase, active == 1, order == 1);
                DecoderResult apart = Decode(8, true, cp, phase, active == 1, order == 1); cases++;
                bool ok = together.Error == null && apart.Error == null && together.Rows.Count == 2 && apart.Rows.Count == 2;
                if (ok)
                {
                    var one = DecodeEvents.FromDecoderResult("spi-1", together); var two = DecodeEvents.FromDecoderResult("spi-1", apart);
                    ok = one[0].FrameGroup != null && one[0].FrameGroup == one[1].FrameGroup
                        && two[0].FrameGroup != null && two[1].FrameGroup != null && two[0].FrameGroup != two[1].FrameGroup
                        && Matches(together, "55 33") == 1 && Matches(apart, "55 33") == 0;
                }
                if (!ok) { errors++; detail = " mode=" + cp + phase + " active=" + active + " order=" + order; }
            }
        Check("same/separate CS semantics across CPOL/CPHA, CS polarity and bit order", errors == 0, cases + " cases, errors=" + errors + detail);

        UnifiedCapture cap = Feed(separate); string path = "spi-frame-roundtrip.enfcap";
        CaptureFile.SaveUnifiedNew(path, cap); UnifiedCapture loaded = CaptureFile.LoadUnified(path);
        bool preserved = loaded.Events.Count == 2 && loaded.Events[0].FrameGroup == cap.Events[0].FrameGroup
            && loaded.Events[1].FrameGroup == cap.Events[1].FrameGroup && Matches(loaded, "55 33") == 0
            && Matches(loaded, "55") == 1 && Matches(loaded, "33") == 1;
        Check("frame identity survives actual unified save/load (Framework reader model)", preserved);
        UnifiedCapture old = Feed(eight); foreach (CaptureEvent e in old.Events) e.FrameGroup = null;
        CaptureFile.SaveUnifiedNew("spi-legacy.enfcap", old); UnifiedCapture oldLoaded = CaptureFile.LoadUnified("spi-legacy.enfcap");
        Check("legacy events load with unknown frame identity and retain historical search behavior", oldLoaded.Events.Count == 2
            && oldLoaded.Events[0].FrameGroup == null && Matches(oldLoaded, "55 33") == 1);

        DecoderResult shifted = OffsetDecoderResult(separate, 1000.0);
        List<CaptureEvent> shiftedEvents = DecodeEvents.FromDecoderResult("spi-1", shifted);
        Check("actual live offset preserves and shifts the CS identities", shifted.Rows.Count == 2
            && shifted.Rows[0].TransactionStartSeconds == separate.Rows[0].TransactionStartSeconds + 1000.0
            && shifted.Rows[1].TransactionStartSeconds == separate.Rows[1].TransactionStartSeconds + 1000.0
            && shiftedEvents[0].FrameGroup != shiftedEvents[1].FrameGroup && Matches(shifted, "55 33") == 0);
        Check("zero-offset live method leaves the same result and frame identities", Object.ReferenceEquals(OffsetDecoderResult(eight, 0), eight)
            && Matches(OffsetDecoderResult(eight, 0), "55 33") == 1);
        Console.WriteLine("SPI BYTE/FRAME: " + pass + " passed / " + fail + " failed assertions; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}

// Stand-in only for text supplied by the UI localization service.
namespace Enf.OcsFFT.App { internal static class Loc { public static string Get(string key) { return key; } } }
