// Report PS/2 vector plus independent seam/uncertainty controls.
// All values are synthetic; no board, Windows or protocol certification.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class Ps2SeamProbe
{
    private static int pass, fail;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) pass++; else fail++; }
    private static bool Has(DecoderResult r, string text)
    { foreach (string warning in r.Warnings) if (warning.Contains(text)) return true; return false; }
    private static bool Crosses(DecoderResult r, int seam, double fs)
    {
        foreach (DecoderRow row in r.Rows) if (row.StartSeconds * fs < seam - 1e-6 && row.EndSeconds * fs > seam + 1e-6) return true;
        foreach (DecoderAnnotation a in r.Annotations) if (a.StartSeconds * fs < seam - 1e-6 && a.EndSeconds * fs > seam + 1e-6) return true;
        foreach (DecoderAnnotation a in r.BitAnnotations) if (a.StartSeconds * fs < seam - 1e-6 && a.EndSeconds * fs > seam + 1e-6) return true;
        return false;
    }
    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("expected report vector JSON");
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(args[0])))
        {
            JsonElement v = doc.RootElement; double fs = v.GetProperty("sample_rate_hz").GetDouble();
            int n = v.GetProperty("total_samples").GetInt32(); var words = new uint[n]; int at = 0;
            foreach (JsonElement run in v.GetProperty("rle").EnumerateArray())
            {
                uint value = run[0].GetUInt32(); int count = run[1].GetInt32();
                if (count <= 0 || at > n - count) throw new InvalidDataException("bad RLE");
                for (int i = 0; i < count; i++) words[at++] = value;
            }
            if (at != n) throw new InvalidDataException("bad length");
            var expected = new List<int>(); foreach (JsonElement b in v.GetProperty("expected").GetProperty("bytes").EnumerateArray()) expected.Add(b.GetInt32());
            var edges = new List<int>(); for (int i = 1; i < n; i++) if ((words[i - 1] & 1) != 0 && (words[i] & 1) == 0) edges.Add(i);
            var cfg = new DecoderConfig(); cfg.MapPin("clk", 0); cfg.MapPin("dat", 1); var d = new Ps2Decoder();
            var clean = d.Decode(new LogicCapture(words, fs, 2), cfg); bool bytes = clean.Error == null && clean.Rows.Count == expected.Count && edges.Count == expected.Count * 11;
            if (bytes) for (int i = 0; i < expected.Count; i++)
                bytes &= clean.Rows[i].Kind == "ps2-byte" && ProtocolMatcher.ParseLabelByte(clean.Rows[i].Text) == expected[i]
                    && Math.Abs(clean.Rows[i].StartSeconds * fs - edges[11 * i]) < 1e-6
                    && Math.Abs(clean.Rows[i].EndSeconds * fs - (edges[11 * i + 10] + 1)) < 1e-6;
            Check("report PS/2 bytes, parity and sampled-edge spans", bytes && !Has(clean, "uncertain"), "rows=" + clean.Rows.Count);
            if (edges.Count != expected.Count * 11) throw new InvalidDataException("unexpected report edges");
            int middle = edges[4] + 1;
            var mid = d.Decode(new LogicCapture(words, fs, 2) { SegmentStarts = new[] { middle } }, cfg);
            bool unverified = mid.Error == null && !Crosses(mid, middle, fs) && Has(mid, "discontinu");
            foreach (DecoderRow row in mid.Rows) if (row.Kind == "ps2-byte" && row.StartSeconds * fs >= middle)
                unverified &= row.Text.Contains("[uncertain:") && !ProtocolMatcher.ParseLabelByte(row.Text).HasValue;
            foreach (DecoderAnnotation a in mid.Annotations) if (a.StartSeconds * fs >= middle)
                unverified &= a.Label.Contains("[uncertain:");
            Check("a cut frame cannot bridge a seam or produce verified post-gap bytes", unverified, "rows=" + mid.Rows.Count);
            int between = edges[11] - 40;
            var next = d.Decode(new LogicCapture(words, fs, 2) { SegmentStarts = new[] { between } }, cfg);
            bool retains = next.Error == null && next.Rows.Count >= expected.Count && !Crosses(next, between, fs)
                && ProtocolMatcher.ParseLabelByte(next.Rows[0].Text) == expected[0];
            int uncertain = 0;
            foreach (DecoderRow row in next.Rows) if (row.Kind == "ps2-byte" && row.StartSeconds * fs >= between)
            { uncertain++; retains &= row.Text.Contains("[uncertain:") && !ProtocolMatcher.ParseLabelByte(row.Text).HasValue; }
            Check("post-gap bytes remain visible but cannot be used as verified matches", retains && uncertain >= expected.Count - 1, "uncertain=" + uncertain);
            int atEdge = edges[11]; var seamEdge = d.Decode(new LogicCapture(words, fs, 2) { SegmentStarts = new[] { atEdge } }, cfg);
            bool ignored = seamEdge.Error == null && !Crosses(seamEdge, atEdge, fs);
            foreach (DecoderRow row in seamEdge.Rows) if (Math.Abs(row.StartSeconds * fs - atEdge) < 1e-6) ignored = false;
            Check("a falling clock at the seam is not treated as an observed edge", ignored);
            uint[] closeEdges = { 3, 2, 3, 2, 3 };
            var fastAcrossGap = d.Decode(new LogicCapture(closeEdges, fs, 2) { SegmentStarts = new[] { 2 } }, cfg);
            Check("rate guard does not compare clocks from different segments", fastAcrossGap.Error == null && !Crosses(fastAcrossGap, 2, fs) && Has(fastAcrossGap, "discontinu"));
            uint[] ambiguous = (uint[])words.Clone(); int sampled = edges[3]; ambiguous[sampled - 1] ^= 2u;
            var simultaneous = d.Decode(new LogicCapture(ambiguous, fs, 2), cfg);
            Check("a data transition coincident with sampling marks the byte unverified", simultaneous.Error == null && simultaneous.Rows.Count > 0
                && simultaneous.Rows[0].Text.Contains("[uncertain:") && !ProtocolMatcher.ParseLabelByte(simultaneous.Rows[0].Text).HasValue
                && simultaneous.Annotations[0].Label.Contains("[uncertain:") && Has(simultaneous, "physical edge order"));
            uint[] original = (uint[])words.Clone(); var rnd = new Random(444); bool noBridges = true;
            for (int i = 0; i < 500; i++)
            {
                int seam = rnd.Next(1, n); var r = d.Decode(new LogicCapture(words, fs, 2) { SegmentStarts = new[] { seam } }, cfg);
                noBridges &= r.Error == null && !Crosses(r, seam, fs);
            }
            bool unchanged = true; for (int i = 0; i < n; i++) unchanged &= words[i] == original[i];
            Check("500 seam placements never create crossing output or modify raw samples", noBridges && unchanged);
            Console.WriteLine("PS2 SEAM PROBE: " + pass + " passed / " + fail + " failed; synthetic only");
            return fail == 0 ? 0 : 1;
        }
    }
}
