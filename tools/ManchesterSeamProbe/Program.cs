// Independent waveform constructor for Manchester seam tests. Synthetic only;
// not an IEEE-conformance certificate or proof of hardware timing/loss.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class ManchesterSeamProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    // Independently construct half-bit levels: 0 rising, 1 falling for IEEE.
    private static uint[] Wave(byte[] bytes, bool boundary, bool twoLanes)
    {
        var w = new List<uint>();
        int firstBit = (bytes[0] >> 7) & 1;
        if (boundary) for (int i = 0; i < 4; i++) w.Add((uint)(firstBit == 1 ? 0 : 1) * (twoLanes ? 3u : 1u));
        foreach (byte b in bytes) for (int k = 7; k >= 0; k--)
        {
            int bit = (b >> k) & 1;
            for (int half = 0; half < 2; half++)
            {
                uint level = (uint)(half == 0 ? bit : 1 - bit);
                for (int j = 0; j < 4; j++) w.Add(level * (twoLanes ? 3u : 1u));
            }
        }
        // A retained post-byte sample allows the last complete cell to end.
        w.Add(w[w.Count - 1]); return w.ToArray();
    }
    private static DecoderResult Run(LogicCapture capture, string start = "mid", bool twoLanes = false, string convention = "ieee8023")
    {
        var c = new DecoderConfig(); c.MapPin("rx", 0); if (twoLanes) c.MapPin("tx", 1);
        c.SetOption("bitrate", "1000"); c.SetOption("start", start); c.SetOption("convention", convention);
        return new ManchesterDecoder().Decode(capture, c);
    }
    private static bool Warning(DecoderResult r)
    { foreach (string w in r.Warnings) if (w.IndexOf("discontinu", StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }
    private static bool OnlyBefore(DecoderResult r, int seam)
    {
        foreach (DecoderRow row in r.Rows) if (row.StartSeconds < 0 || row.EndSeconds > seam / 8000.0 + 1e-12) return false;
        foreach (DecoderAnnotation a in r.Annotations) if (a.StartSeconds < 0 || a.EndSeconds > seam / 8000.0 + 1e-12) return false;
        return true;
    }
    public static int Main()
    {
        uint[] data = Wave(new byte[] { 0xA5, 0x3C }, false, false);
        var clean = Run(new LogicCapture(data, 8000, 1));
        Check("continuous IEEE waveform still decodes its two bytes", clean.Error == null && clean.Rows.Count == 2
            && clean.Rows[0].Text.StartsWith("0xA5") && clean.Rows[1].Text.StartsWith("0x3C"));
        var inverse = Run(new LogicCapture(data, 8000, 1), convention: "thomas");
        Check("continuous Thomas polarity remains inverse", inverse.Error == null && inverse.Rows.Count == 2
            && inverse.Rows[0].Text.StartsWith("0x5A") && inverse.Rows[1].Text.StartsWith("0xC3"));
        bool partial = true, warned = true;
        foreach (int seam in new int[] { 1, 4, 8, 17, 31, 32, 33, 40, 55, 60, 63 })
        {
            var cap = new LogicCapture(data, 8000, 1) { SegmentStarts = new int[] { seam } };
            var r = Run(cap); partial &= r.Error == null && r.Rows.Count == 0 && r.Annotations.Count == 0; warned &= Warning(r);
        }
        Check("eleven seam positions within first byte never join across gap or resume unframed", partial);
        Check("each partial-seam case names the discontinuity and unavailable alignment", warned);
        foreach (int seam in new int[] { 64, 65, 100, 127 })
        {
            var cap = new LogicCapture(data, 8000, 1) { SegmentStarts = new int[] { seam } };
            var r = Run(cap);
            Check("complete prefix preserved; no row/annotation crosses seam " + seam,
                r.Rows.Count == 1 && r.Rows[0].Text.StartsWith("0xA5") && r.Annotations.Count == 1 && OnlyBefore(r, seam) && Warning(r));
        }
        var uniform = new LogicCapture(data, 8000, 1) { SegmentLength = 64, SegmentOffset = 0 };
        var ur = Run(uniform);
        Check("uniform segment seams follow same no-crossing rule", ur.Rows.Count == 1 && OnlyBefore(ur, 64) && Warning(ur));
        uint[] b = Wave(new byte[] { 0xA5, 0x3C }, true, true);
        var bc = new LogicCapture(b, 8000, 2) { SegmentStarts = new int[] { 68 } };
        var br = Run(bc, "boundary", true);
        Check("boundary-start phase and both lanes preserve complete prefix only", br.Rows.Count == 2 && br.Annotations.Count == 2
            && OnlyBefore(br, 68) && Warning(br));
        Console.WriteLine("MANCHESTER SEAM: " + pass + " passed / " + fail + " failed (synthetic; no standard certification/board)");
        return fail == 0 ? 0 : 1;
    }
}
