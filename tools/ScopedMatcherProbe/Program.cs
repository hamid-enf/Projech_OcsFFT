// Synthetic behavioral and independent-model checks of protocol matching.
// No Windows, WPF, connected device or throughput claim.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;

internal static class ScopedMatcherProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static void Row(UnifiedCapture cap, double t, string label, string group, string source = "spi-mosi", int lane = 1, double span = .001)
    { var e = cap.AddSpanEvent(t, t + span, "decode", source, label); e.FrameGroup = group; e.Lane = lane; }
    private static List<ProtocolMatch> Find(UnifiedCapture cap, string bytes = "55 33", string source = "spi-mosi", double? start = null, double? end = null, double? maxGap = null)
    { var p = ProtocolPattern.Parse(bytes); p.Source = source; return ProtocolMatcher.Find(new EventDatabase(cap), p, start, end, maxGap); }
    private static bool At(double a, double b) { return Math.Abs(a - b) < 1e-9; }

    private sealed class RefState { public readonly List<CaptureEvent> Bytes = new List<CaptureEvent>(); public int LastIndex = -1; }
    private sealed class RefHit { public double Start, End; public string Source; public int? Lane; public int LastIndex; }
    private static int? Value(CaptureEvent e)
    {
        if (e.Label == null || !e.Label.StartsWith("0x", StringComparison.Ordinal) || e.Label.Length != 4) return null;
        int value; return int.TryParse(e.Label.Substring(2), System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out value) ? (int?)value : null;
    }
    private static void AddRef(RefState state, CaptureEvent e, int index, List<RefHit> hits)
    {
        state.Bytes.Add(e); if (state.Bytes.Count > 2) state.Bytes.RemoveAt(0);
        state.LastIndex = index;
        if (state.Bytes.Count == 2 && Value(state.Bytes[0]) == 0x55 && Value(state.Bytes[1]) == 0x33)
            hits.Add(new RefHit { Start = state.Bytes[0].TimeSeconds, End = e.EndSeconds ?? e.TimeSeconds,
                Source = e.Source, Lane = e.Lane, LastIndex = index });
    }
    private static List<RefHit> Independent(UnifiedCapture cap)
    {
        var hits = new List<RefHit>(); var groups = new Dictionary<Tuple<string, int, string>, RefState>();
        var barriers = new Dictionary<Tuple<string, int>, int>();
        var legacy = new RefState(); string oldSource = null; int? oldLane = null; bool have = false;
        for (int index = 0; index < cap.Events.Count; index++)
        {
            CaptureEvent e = cap.Events[index]; int? val = Value(e); var stream = Tuple.Create(e.Source, e.Lane);
            if (e.FrameGroup != null)
            {
                if (val.HasValue) { legacy.Bytes.Clear(); have = false; }
                var key = Tuple.Create(e.Source, e.Lane, e.FrameGroup); RefState s;
                if (!groups.TryGetValue(key, out s)) { s = new RefState(); groups.Add(key, s); }
                int barrier; if (barriers.TryGetValue(stream, out barrier) && barrier > s.LastIndex) s.Bytes.Clear();
                if (!val.HasValue) { s.Bytes.Clear(); s.LastIndex = index; continue; }
                AddRef(s, e, index, hits); continue;
            }
            barriers[stream] = index;
            bool same = have && oldSource == e.Source && oldLane == e.Lane;
            if (!val.HasValue && have && !same) continue;
            if (!same) { legacy.Bytes.Clear(); oldSource = e.Source; oldLane = e.Lane; have = true; }
            if (!val.HasValue) { legacy.Bytes.Clear(); continue; }
            AddRef(legacy, e, index, hits);
        }
        hits.Sort((a,b) => { int order = a.Start.CompareTo(b.Start); return order != 0 ? order : a.LastIndex.CompareTo(b.LastIndex); });
        return hits;
    }
    public static int Main()
    {
        var c = new UnifiedCapture();
        Row(c, .010, "0x55", "A"); Row(c, .020, "0x99", "B"); Row(c, .030, "0x33", "A");
        var r = Find(c); Check("interleaved foreign instance does not hide the own-frame match", r.Count == 1 && At(r[0].StartSeconds,.010));
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"0x55","B"); Row(c,.030,"0x33","A"); Row(c,.040,"0x33","B");
        r = Find(c); Check("both interleaved frame instances match in completion order", r.Count == 2 && At(r[0].StartSeconds,.010) && At(r[1].StartSeconds,.020));
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"0x55","B"); Row(c,.030,"0x33","B"); Row(c,.040,"0x33","A");
        r = Find(c); var next = ProtocolMatcher.FindNext(new EventDatabase(c), ProtocolPattern.Parse("55 33"), 0);
        Check("navigation and FindNext order by first-byte start, not completion", r.Count == 2 && At(r[0].StartSeconds,.010)
            && At(r[1].StartSeconds,.020) && next != null && At(next.StartSeconds,.010));
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"0x33","B");
        Check("different frames cannot combine into one match", Find(c).Count == 0);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"[non-byte: 7-bit SPI word]","A"); Row(c,.030,"0x33","A");
        Check("unknown content breaks its own scoped frame", Find(c).Count == 0);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"unknown",null); Row(c,.030,"0x33","A");
        Check("unscoped same-source same-lane content conservatively breaks a frame", Find(c).Count == 0);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"0x99",null,"uart-rx",2); Row(c,.030,"0x33","A");
        Check("unrelated unscoped byte does not break observed scoped frame", Find(c,"55 33",null).Count == 1);
        c = new UnifiedCapture(); Row(c,.010,"0x55",null); Row(c,.020,"0x99",null,"uart-rx",2); Row(c,.030,"0x33",null); Row(c,.040,"0x22","other");
        Check("legacy unscoped foreign byte still breaks its single run", Find(c,"55 33",null).Count == 0);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"START",null,"i2c-cond",3); Row(c,.030,"0x33","A");
        Check("foreign non-byte markers remain invisible", Find(c,"55 33",null).Count == 1);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.200,"0x33","A");
        Check("explicit max gap remains per frame", Find(c,"55 33","spi-mosi",null,null,.05).Count == 0
            && Find(c,"55 33","spi-mosi",null,null,.5).Count == 1);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"0x33","A");
        Check("time bounds cannot match a byte before the requested window", Find(c,"55 33","spi-mosi",.015,null,null).Count == 0);
        c = new UnifiedCapture(); c.Digital.Add(new DigitalGroup { Name="LA", Words=new uint[10], LaneCount=4, SampleRateHz=1000, SegmentStarts=new[]{2} });
        Row(c,.001,"0x55","A",span:.0005); Row(c,.003,"0x33","A",span:.0005);
        Check("declared seam breaks a scoped byte run", Find(c).Count == 0);
        c = new UnifiedCapture(); c.Digital.Add(new DigitalGroup { Name="LA", Words=new uint[10], LaneCount=4, SampleRateHz=1000, SegmentStarts=new[]{2} });
        Row(c,.001,"0x55","A",span:.002);
        Check("byte spanning a declared seam is not matchable", Find(c,"55").Count == 0);
        c = new UnifiedCapture(); Row(c,.010,"0x55","A"); Row(c,.020,"0x55","A"); Row(c,.030,"0x55","A");
        r=Find(c,"55 55"); Check("overlapping matches in one frame are retained", r.Count == 2 && At(r[0].StartSeconds,.010) && At(r[1].StartSeconds,.020));
        c = new UnifiedCapture(); for (int i=0;i<4096;i++) Row(c,i*.01,"0x55","frame-"+i);
        var wide = new ProtocolPattern { Source="spi-mosi", Bytes=new byte[10000] };
        Check("many short frames with a long pattern never fabricate a match", ProtocolMatcher.Find(new EventDatabase(c),wide).Count == 0);
        var rng = new Random(458); int wrong = 0; string first = "";
        for (int test=0;test<500;test++)
        {
            c = new UnifiedCapture();
            for (int i=0;i<70;i++)
            {
                int t=rng.Next(0,4), g=rng.Next(0,4); string label=t==0?"0x55":t==1?"0x33":t==2?"0x99":"?";
                string source=rng.Next(0,2)==0?"spi-mosi":"uart-rx"; int lane=rng.Next(0,2)+1;
                Row(c,i*.01,label,g==0?null:"G"+g,source,lane);
            }
            List<RefHit> expected=Independent(c); var p=ProtocolPattern.Parse("55 33");
            List<ProtocolMatch> actual=ProtocolMatcher.Find(new EventDatabase(c),p,null,null,1.0);
            bool equal=expected.Count==actual.Count;
            if(equal) for(int j=0;j<actual.Count;j++) equal &= At(expected[j].Start,actual[j].StartSeconds)
                && At(expected[j].End,actual[j].EndSeconds) && expected[j].Source==actual[j].Source && expected[j].Lane==actual[j].Lane;
            if(!equal) { wrong++; if(first.Length==0) first="case="+test+" expected="+expected.Count+" actual="+actual.Count; }
        }
        Check("500 randomized mixed streams equal an independent per-frame model", wrong==0, "wrong="+wrong+" "+first);
        wrong = 0; first = "";
        for (int test=0;test<3000;test++)
        {
            var scoped = new UnifiedCapture(); var legacy = new UnifiedCapture(); double time = 0;
            for (int i=0;i<50;i++)
            {
                time += rng.Next(0,8)*.001; double span = rng.Next(0,4)*.001;
                int v=rng.Next(0,4); string label=v==0?"0x55":v==1?"0x33":v==2?"0x99":"?";
                Row(scoped,time,label,"A",span:span); Row(legacy,time,label,null,span:span);
            }
            string[] patterns={"55", "55 33", "55 55 33", "99 33 55 99"};
            string pattern=patterns[rng.Next(patterns.Length)]; double? maxGap=test%2==0?(double?)null:rng.Next(0,20)*.001;
            var a=Find(scoped,pattern,null,null,null,maxGap); var b=Find(legacy,pattern,null,null,null,maxGap);
            bool equal=a.Count==b.Count;
            if(equal) for(int j=0;j<a.Count;j++) equal &= At(a[j].StartSeconds,b[j].StartSeconds)
                && At(a[j].EndSeconds,b[j].EndSeconds) && a[j].Source==b[j].Source && a[j].Lane==b[j].Lane;
            if(!equal) {wrong++; if(first.Length==0) first="case="+test+" scoped="+a.Count+" legacy="+b.Count;}
        }
        Check("3000 randomized single frames preserve the legacy adaptive and fixed-gap laws", wrong==0, "wrong="+wrong+" "+first);
        Console.WriteLine("SCOPED MATCHER: "+pass+" passed / "+fail+" failed; synthetic only"); return fail==0?0:1;
    }
}
