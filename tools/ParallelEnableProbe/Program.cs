// Two original report vectors and independent enable-level safety checks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class ParallelEnableProbe
{
    private static int pass, fail;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) pass++; else fail++; }
    private static DecoderConfig Config(bool enable, bool low = false)
    {
        var c = new DecoderConfig(); c.MapPin("d0", 1); c.MapPin("clk", 0); c.SetOption("width", "4");
        if (enable) { c.MapPin("en", 5); c.SetOption("enable_level", low ? "low" : "high"); }
        return c;
    }
    private static uint[] Words(JsonElement v)
    {
        int n = v.GetProperty("total_samples").GetInt32(), at = 0; var a = new uint[n];
        foreach (JsonElement r in v.GetProperty("rle").EnumerateArray())
        { uint value = r[0].GetUInt32(); int count = r[1].GetInt32(); if (count <= 0 || at > n - count) throw new InvalidDataException("bad RLE"); for (int k = 0; k < count; k++) a[at++] = value; }
        if (at != n) throw new InvalidDataException("bad RLE length"); return a;
    }
    private static bool Values(DecoderResult r, JsonElement expected)
    {
        if (r.Error != null || r.Rows.Count != expected.GetArrayLength()) return false;
        int i = 0; foreach (JsonElement e in expected.EnumerateArray())
            if (r.Rows[i++].Text != "0x" + e.GetInt32().ToString("X1")) return false;
        return true;
    }
    public static int Main(string[] args)
    {
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(args[0])))
        {
            var decoder = new ParallelBusDecoder(); var vectors = doc.RootElement;
            JsonElement normal = vectors[0], gated = vectors[1]; uint[] plain = Words(normal), w = Words(gated);
            var noGate = decoder.Decode(new LogicCapture(plain, normal.GetProperty("sample_rate_hz").GetDouble(), 6), Config(false));
            Check("report parallel4 clocked vector", Values(noGate, normal.GetProperty("expected").GetProperty("values")), "rows=" + noGate.Rows.Count);
            // Keep the sampled bus value but make its last setup sample
            // disagree: clock and data then change in the same interval.
            int fifthEdge = -1, seen = 0;
            for (int i = 1; i < plain.Length; i++)
                if ((plain[i - 1] & 1) == 0 && (plain[i] & 1) != 0 && ++seen == 5) { fifthEdge = i; break; }
            if (fifthEdge < 1) throw new InvalidDataException("missing report sampling edge");
            uint[] ambiguous = (uint[])plain.Clone(); ambiguous[fifthEdge - 1] ^= 1u << 1;
            DecoderResult uncertain = decoder.Decode(new LogicCapture(ambiguous, normal.GetProperty("sample_rate_hz").GetDouble(), 6), Config(false));
            bool sameSample = uncertain.Error == null && uncertain.Rows.Count == 18 && uncertain.Annotations.Count == 18
                && uncertain.Rows[4].Text.StartsWith("0x4", StringComparison.Ordinal)
                && uncertain.Rows[4].Text.Contains("[uncertain: clock/data transition]")
                && !ProtocolMatcher.ParseLabelByte(uncertain.Rows[4].Text).HasValue
                && uncertain.Annotations[4].Label.Contains("[uncertain: clock/data transition]")
                && ProtocolMatcher.ParseLabelByte(uncertain.Rows[3].Text) == 3
                && ProtocolMatcher.ParseLabelByte(uncertain.Rows[5].Text) == 5;
            bool dataWarning = false; foreach (string warning in uncertain.Warnings) if (warning.Contains("physical edge order")) dataWarning = true;
            Check("parallel data transition coincident with sampling stays visible but unverified", sameSample && dataWarning);
            uint[] repeated = { 0, 1, 1, 0, 3, 3, 2, 3, 3, 2, 3 };
            var repeatedCfg = new DecoderConfig(); repeatedCfg.MapPin("clk", 0); repeatedCfg.MapPin("d0", 1); repeatedCfg.SetOption("width", "1");
            var quality = decoder.Decode(new LogicCapture(repeated, 1, 2), repeatedCfg);
            Check("equal samples with different certainty split into separate spans", quality.Error == null && quality.Rows.Count == 3
                && quality.Rows[1].StartSeconds == 4 && quality.Rows[1].EndSeconds == 7 && quality.Rows[1].Text.Contains("[uncertain:")
                && quality.Rows[2].StartSeconds == 7 && quality.Rows[2].EndSeconds == 11 && quality.Rows[2].Text == "0x1");
            var cap = new LogicCapture(w, gated.GetProperty("sample_rate_hz").GetDouble(), 6);
            var high = decoder.Decode(cap, Config(true));
            Check("report active-high enable vector excludes 3 and 4", Values(high, gated.GetProperty("expected").GetProperty("values")), "rows=" + high.Rows.Count);
            var inverted = (uint[])w.Clone(); for (int i = 0; i < inverted.Length; i++) inverted[i] ^= 1u << 5;
            var low = decoder.Decode(new LogicCapture(inverted, cap.SampleRateHz, 6), Config(true, true));
            Check("active-low gate gives the same accepted report values", Values(low, gated.GetProperty("expected").GetProperty("values")));
            uint[] freeWords = { 2, 2, 3, 1, 1, 2, 3 }; var free = new DecoderConfig(); free.MapPin("d0", 0); free.MapPin("en", 1); free.SetOption("width", "1");
            var r = decoder.Decode(new LogicCapture(freeWords, 1, 2), free);
            bool spans = r.Error == null && r.Rows.Count == 4;
            if (spans) spans = r.Rows[0].StartSeconds == 0 && r.Rows[0].EndSeconds == 2 && r.Rows[1].StartSeconds == 2 && r.Rows[1].EndSeconds == 3
                    && r.Rows[2].StartSeconds == 5 && r.Rows[2].EndSeconds == 6 && r.Rows[3].StartSeconds == 6 && r.Rows[3].EndSeconds == 7;
            Check("free-running gate ends spans during disabled samples", spans, "rows=" + r.Rows.Count);
            bool[] mask = { true, true, true, true, true, false };
            var disabled = decoder.Decode(cap, Config(true), mask); var bad = Config(true); bad.MapPin("en", 1);
            var overlap = decoder.Decode(cap, bad); bad.MapPin("en", 0); var overlapClock = decoder.Decode(cap, bad);
            bad.MapPin("en", 5); bad.SetOption("enable_level", "sometimes"); var badLevel = decoder.Decode(cap, bad);
            Check("disabled, overlapping and malformed enable configurations fail closed", disabled.Error != null && overlap.Error != null && overlapClock.Error != null && badLevel.Error != null);
            uint[] same = { 0, 5, 6, 7, 6, 7 }; var a = new DecoderConfig(); a.MapPin("clk", 0); a.MapPin("d0", 1); a.MapPin("en", 2); a.SetOption("width", "1");
            var coincident = decoder.Decode(new LogicCapture(same, 1, 3), a); bool warned = false;
            foreach (string warning in coincident.Warnings) if (warning.Contains("physical edge order")) warned = true;
            Check("enable transition at the clock edge is omitted with an explicit warning", coincident.Error == null && coincident.Rows.Count == 1
                && coincident.Rows[0].StartSeconds == 3 && coincident.Rows[0].Text == "0x1" && warned);
            Console.WriteLine("PARALLEL ENABLE PROBE: " + pass + " passed / " + fail + " failed; synthetic only");
            return fail == 0 ? 0 : 1;
        }
    }
}
