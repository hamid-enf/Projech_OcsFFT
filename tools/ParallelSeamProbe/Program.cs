// Product ParallelBusDecoder with independently generated sample streams.
// This synthetic oracle does not establish device timing or continuity.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class ParallelSeamProbe
{
    private static int pass, fail;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) pass++; else fail++; }
    private static DecoderConfig Config(bool clock, bool rising = true)
    {
        var c = new DecoderConfig(); c.MapPin("d0", 0); c.SetOption("width", "1");
        if (clock) { c.MapPin("clk", 1); c.SetOption("edge", rising ? "rising" : "falling"); }
        return c;
    }
    private sealed class Span { public int Start, End, Value; public bool Uncertain; }
    private static List<Span> Reference(uint[] words, int[] seams, bool clock, bool rising = true)
    {
        var result = new List<Span>(); var starts = new List<int>(); starts.Add(0); starts.AddRange(seams); starts.Add(words.Length);
        for (int segment = 0; segment < starts.Count - 1; segment++)
        {
            int lo = starts[segment], hi = starts[segment + 1]; var events = new List<int>();
            if (!clock) for (int i = lo; i < hi; i++) events.Add(i);
            else for (int i = lo + 1; i < hi; i++)
            {
                bool before = (words[i - 1] & 2) != 0, after = (words[i] & 2) != 0;
                if (rising ? (!before && after) : (before && !after)) events.Add(i);
            }
            Span active = null;
            foreach (int at in events)
            {
                int value = (int)(words[at] & 1);
                bool uncertain = clock && ((words[at - 1] ^ words[at]) & 1) != 0;
                if (active == null || value != active.Value || uncertain != active.Uncertain)
                {
                    if (active != null) { active.End = at; result.Add(active); }
                    active = new Span { Start = at, Value = value, Uncertain = uncertain };
                }
            }
            if (active != null) { active.End = hi; result.Add(active); }
        }
        return result;
    }
    private static bool Same(DecoderResult result, List<Span> expected)
    {
        if (result.Error != null || result.Rows.Count != expected.Count || result.Annotations.Count != expected.Count) return false;
        for (int i = 0; i < expected.Count; i++)
        {
            DecoderRow row = result.Rows[i]; DecoderAnnotation a = result.Annotations[i]; Span e = expected[i];
            string text = "0x" + e.Value + (e.Uncertain ? " [uncertain: clock/data transition]" : "");
            if (row.Kind != "bus" || row.Text != text || a.Label != text || row.StartSeconds != e.Start || row.EndSeconds != e.End
                || a.StartSeconds != e.Start || a.EndSeconds != e.End || a.Lane != 0) return false;
        }
        return true;
    }
    public static int Main(string[] args)
    {
        bool quick = args.Length == 1 && args[0] == "--quick";
        if (args.Length > 0 && !quick) throw new ArgumentException("Only --quick is supported.");
        var decoder = new ParallelBusDecoder();
        uint[] levels = { 0, 0, 0, 0, 0, 0, 1, 1 };
        var freeCapture = new LogicCapture(levels, 1, 2) { SegmentStarts = new[] { 4 } };
        var free = decoder.Decode(freeCapture, Config(false));
        Check("same-valued free-running spans split at the seam", Same(free, Reference(levels, new[] { 4 }, false))
            && free.Warnings.Count > 0, "rows=" + free.Rows.Count);
        uint[] clocks = { 0, 2, 2, 0, 3, 1, 3, 3 };
        var clockCapture = new LogicCapture(clocks, 1, 2) { SegmentStarts = new[] { 4 } };
        var clocked = decoder.Decode(clockCapture, Config(true));
        Check("a clock change across a seam is not an observed sampling edge", Same(clocked, Reference(clocks, new[] { 4 }, true))
            && clocked.Warnings.Count > 0, "rows=" + clocked.Rows.Count);
        var uniform = new LogicCapture(levels, 1, 2) { SegmentLength = 4 };
        Check("uniform hardware boundaries split value spans", Same(decoder.Decode(uniform, Config(false)), Reference(levels, new[] { 4 }, false)));
        var random = new Random(443); bool exact = true; int cases = 0;
        for (int test = 0; test < 1000; test++)
        {
            int n = random.Next(1, 201); var words = new uint[n];
            for (int i = 0; i < n; i++) words[i] = (uint)random.Next(4);
            var seams = new List<int>(); for (int i = 1; i < n; i++) if (random.Next(20) == 0) seams.Add(i);
            for (int mode = 0; mode < 3; mode++)
            {
                bool clock = mode != 0, rising = mode != 2;
                var c = new LogicCapture(words, 1, 2) { SegmentStarts = seams.ToArray() };
                exact &= Same(decoder.Decode(c, Config(clock, rising)), Reference(words, seams.ToArray(), clock, rising)); cases++;
            }
        }
        Check("3000 independent segmented free/rising/falling streams preserve every retained span", exact, "cases=" + cases);
        uint[] boundary = new uint[4096]; for (int i = 0; i < boundary.Length; i++) boundary[i] = (uint)(i & 1);
        var exactly = decoder.Decode(new LogicCapture(boundary, 1, 2), Config(false));
        Check("exactly 4096 spans need no truncation note", exactly.Rows.Count == 4096 && exactly.Rows[4095].Kind == "bus"
            && exactly.Rows[4095].EndSeconds == 4096);
        uint[] over = new uint[4097]; for (int i = 0; i < over.Length; i++) over[i] = (uint)(i & 1);
        var more = decoder.Decode(new LogicCapture(over, 1, 2), Config(false));
        Check("4097th span produces a visible cap note and preserves the preceding end", more.Rows.Count == 4097
            && more.Rows[4095].EndSeconds == 4096 && more.Rows[4096].Kind == "note");
        if (!quick)
        {
            var storm = new uint[2000000]; for (int i = 0; i < storm.Length; i++) storm[i] = (uint)(i & 1);
            var stormCapture = new LogicCapture(storm, 1, 2); var cfg = Config(false);
            var capped = decoder.Decode(stormCapture, cfg);
            Check("two-million-sample storm retains the documented row cap and note", capped.Rows.Count == 4097
                && capped.Rows[4096].Kind == "note" && capped.Rows[4095].EndSeconds == 4096);
        }
        Console.WriteLine("PARALLEL SEAM PROBE: " + pass + " passed / " + fail + " failed; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
