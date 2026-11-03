// Four supplied SPI report vectors through the ACTUAL C# decoder, plus
// independent clock-edge, seam, capture-quality and encoder-safety checks.
// These data are synthetic; the report vectors are internal round-trips.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Core.Capture;

internal static class SpiAuditProbe
{
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) passed++; else failed++; }
    private static bool At(double seconds, double fs, int index) { return Math.Abs(seconds * fs - index) < 1e-6; }
    private static uint[] Expand(JsonElement v)
    {
        int n = v.GetProperty("total_samples").GetInt32(), pos = 0; var words = new uint[n];
        foreach (JsonElement r in v.GetProperty("rle").EnumerateArray())
        {
            uint w = r[0].GetUInt32(); int count = r[1].GetInt32();
            if (count < 1 || pos > n - count) throw new InvalidDataException("invalid run");
            for (int k = 0; k < count; k++) words[pos++] = w;
        }
        if (pos != n) throw new InvalidDataException("bad vector length"); return words;
    }
    private static int[] Integers(JsonElement e)
    { var a = new List<int>(); foreach (var x in e.EnumerateArray()) a.Add(x.GetInt32()); return a.ToArray(); }
    private static int Level(uint w, int lane) { return (int)((w >> lane) & 1u); }
    private static DecoderConfig Config(int cpol, int cpha, bool cs = true)
    {
        var cfg = new DecoderConfig(); cfg.MapPin("sclk", 0); cfg.MapPin("mosi", 1); cfg.MapPin("miso", 2);
        if (cs) cfg.MapPin("cs", 3);
        cfg.SetOption("cpol", cpol.ToString(CultureInfo.InvariantCulture));
        cfg.SetOption("cpha", cpha.ToString(CultureInfo.InvariantCulture)); return cfg;
    }
    private static List<int> Edges(uint[] words, int cpol, int cpha, bool sample, int csActive = 0)
    {
        var edges = new List<int>();
        for (int i = 1; i < words.Length; i++)
        {
            int a = Level(words[i - 1], 0), b = Level(words[i], 0);
            bool leading = a == cpol && b != cpol, trailing = a != cpol && b == cpol;
            bool wanted = sample ? (cpha == 0 ? leading : trailing) : (cpha == 0 ? trailing : leading);
            if (wanted && (Level(words[i], 3) == csActive || (!sample && Level(words[i - 1], 3) == csActive))) edges.Add(i);
        }
        return edges;
    }
    private static bool WordRows(DecoderResult r, int[] mosi, int[] miso, List<int> edges, double fs, int sampleOffset = 0)
    {
        if (r.Error != null || r.Rows.Count != mosi.Length + miso.Length || edges.Count < mosi.Length * 8) return false;
        for (int lane = 0; lane < 2; lane++)
        {
            int[] vals = lane == 0 ? mosi : miso;
            for (int i = 0; i < vals.Length; i++)
            {
                var row = r.Rows[lane * vals.Length + i];
                if (row.Lane != lane + 1 || row.Kind != (lane == 0 ? "spi-mosi" : "spi-miso")
                    || !row.Text.StartsWith("0x" + vals[i].ToString("X2", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    || !At(row.StartSeconds, fs, edges[8 * i] + sampleOffset)
                    || !At(row.EndSeconds, fs, edges[8 * i + 7] + sampleOffset)) return false;
            }
        }
        return true;
    }
    private static bool ExactObservedGuides(DecoderResult r, uint[] words, int cpol, int cpha, double fs,
        int wordBits = 8, bool msbFirst = true, int csActive = 0)
    {
        List<int> samples = Edges(words, cpol, cpha, true, csActive), launches = Edges(words, cpol, cpha, false, csActive);
        int pos = 0;
        for (int lane = 1; lane <= 2; lane++)
        {
            for (int bit = 0; bit < samples.Count; bit++)
            {
                int prev = -1, next = -1;
                foreach (int edge in launches)
                {
                    if (edge < samples[bit]) prev = edge;
                    else if (edge > samples[bit]) { next = edge; break; }
                }
                if (prev < 0 || next < 0) continue; // one or both clock boundaries were not observed
                if (pos >= r.BitAnnotations.Count) return false;
                var a = r.BitAnnotations[pos++];
                int bitIndex = msbFirst ? wordBits - 1 - bit % wordBits : bit % wordBits;
                string want = "b" + bitIndex + "=" + Level(words[samples[bit]], lane);
                if (a.Lane != lane || a.Track != 1 || a.Label != want
                    || !At(a.StartSeconds, fs, prev) || !At(a.EndSeconds, fs, next)) return false;
            }
        }
        return pos == r.BitAnnotations.Count;
    }
    private static uint[] Stretch(uint[] words)
    {
        // Preserve observed levels and transitions but deliberately vary periods.
        var output = new List<uint>();
        for (int i = 0; i < words.Length; i++)
            for (int j = 0; j < 1 + ((i * 7 + 3) % 3); j++) output.Add(words[i]);
        return output.ToArray();
    }
    private static bool Has(DecoderResult r, string fragment)
    { foreach (string s in r.Warnings) if (s.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }
    private static void Vector(JsonElement v)
    {
        var expected = v.GetProperty("expected"); string name = v.GetProperty("name").GetString();
        int cpol = expected.GetProperty("cpol").GetInt32(), cpha = expected.GetProperty("cpha").GetInt32();
        int[] mosi = Integers(expected.GetProperty("mosi")), miso = Integers(expected.GetProperty("miso"));
        double fs = v.GetProperty("sample_rate_hz").GetDouble(); uint[] words = Expand(v);
        var cfg = Config(cpol, cpha); var decoder = new SpiDecoder();
        List<int> edges = Edges(words, cpol, cpha, true); int[] suppliedEdges = Integers(expected.GetProperty("sample_edge_index"));
        bool sameEdges = edges.Count == suppliedEdges.Length;
        if (sameEdges) for (int i = 0; i < edges.Count; i++) sameEdges &= edges[i] == suppliedEdges[i];
        DecoderResult decoded = decoder.Decode(new LogicCapture(words, fs, 4), cfg);
        Check(name + " report bytes, lanes, sample edges and row spans", sameEdges && WordRows(decoded, mosi, miso, edges, fs),
            "rows=" + decoded.Rows.Count + " edges=" + edges.Count + " error=" + decoded.Error);
        Check(name + " bit guides use observed launch edges", ExactObservedGuides(decoded, words, cpol, cpha, fs),
            "guides=" + decoded.BitAnnotations.Count);
        uint[] uneven = Stretch(words); List<int> unevenEdges = Edges(uneven, cpol, cpha, true);
        DecoderResult changed = decoder.Decode(new LogicCapture(uneven, fs, 4), cfg);
        Check(name + " nonuniform clock keeps bytes and real guide edges", WordRows(changed, mosi, miso, unevenEdges, fs)
            && ExactObservedGuides(changed, uneven, cpol, cpha, fs));
        var doubled = new uint[words.Length * 2]; Array.Copy(words, doubled, words.Length); Array.Copy(words, 0, doubled, words.Length, words.Length);
        int seam = edges[2] + 1; var gapCap = new LogicCapture(doubled, fs, 4) { SegmentStarts = new[] { seam } };
        DecoderResult gap = decoder.Decode(gapCap, cfg); bool crosses = false;
        foreach (var row in gap.Rows) if (row.StartSeconds * fs < seam && row.EndSeconds * fs > seam) crosses = true;
        foreach (var a in gap.BitAnnotations) if (a.StartSeconds * fs < seam && a.EndSeconds * fs > seam) crosses = true;
        bool allAfter = gap.Rows.Count == 8;
        foreach (var row in gap.Rows) if (row.StartSeconds * fs < words.Length) allAfter = false;
        Check(name + " gap aborts CS-active partial and resynchronizes only on next CS", !crosses && allAfter && Has(gap, "discontinuity"), "rows=" + gap.Rows.Count);
    }
    private static void Emit(List<uint> words, int clock, int mosi, int miso, int cs, int count)
    {
        uint w = (uint)(clock | (mosi << 1) | (miso << 2) | (cs << 3));
        for (int i = 0; i < count; i++) words.Add(w);
    }
    private static uint[] HandBuilt(int cpol, int cpha, bool msbFirst, int csActive,
        int bits, uint mosi, uint miso, int half, out List<int> sampleIndices, bool vary = true)
    {
        // A second, direct edge/level fixture: it does not use the product's
        // SpiPattern or the report's generator. Each data value is stable
        // before the selected sampling edge, with optional nonuniform halves.
        var words = new List<uint>(); sampleIndices = new List<int>();
        Emit(words, cpol, 0, 0, 1 - csActive, 5);
        Emit(words, cpol, 0, 0, csActive, 5);
        int lastMosi = 0, lastMiso = 0;
        for (int i = 0; i < bits; i++)
        {
            int bit = msbFirst ? bits - 1 - i : i;
            lastMosi = (int)((mosi >> bit) & 1u); lastMiso = (int)((miso >> bit) & 1u);
            if (cpha == 0)
            {
                Emit(words, cpol, lastMosi, lastMiso, csActive, half + (vary ? i % 2 : 0));
                sampleIndices.Add(words.Count);
                Emit(words, 1 - cpol, lastMosi, lastMiso, csActive, half + (vary ? (i + 1) % 2 : 0));
            }
            else
            {
                Emit(words, 1 - cpol, lastMosi, lastMiso, csActive, half + (vary ? i % 2 : 0));
                sampleIndices.Add(words.Count);
                Emit(words, cpol, lastMosi, lastMiso, csActive, half + (vary ? (i + 1) % 2 : 0));
            }
        }
        Emit(words, cpol, lastMosi, lastMiso, csActive, 5);
        Emit(words, cpol, lastMosi, lastMiso, 1 - csActive, 5);
        return words.ToArray();
    }
    private static void HandMatrix()
    {
        int total = 0, bad = 0; string detail = ""; const double fs = 1000000;
        foreach (int bits in new[] { 1, 4, 7, 8, 12, 24, 32 })
        for (int cpol = 0; cpol < 2; cpol++) for (int cpha = 0; cpha < 2; cpha++)
        for (int order = 0; order < 2; order++) for (int active = 0; active < 2; active++)
        {
            bool msb = order == 0; uint mask = bits == 32 ? uint.MaxValue : ((1u << bits) - 1);
            uint a = 0xA5B36C9Du & mask, b = 0x69D25A3Cu & mask;
            List<int> indices; uint[] words = HandBuilt(cpol, cpha, msb, active, bits, a, b, 3, out indices);
            var cfg = Config(cpol, cpha); cfg.SetOption("bits", bits.ToString(CultureInfo.InvariantCulture));
            cfg.SetOption("bit-order", msb ? "msb" : "lsb"); cfg.SetOption("cs-polarity", active == 0 ? "low" : "high");
            DecoderResult r = new SpiDecoder().Decode(new LogicCapture(words, fs, 4), cfg);
            string fmt = "X" + ((bits + 3) / 4).ToString(CultureInfo.InvariantCulture);
            bool ok = r.Error == null && r.Rows.Count == 2 && indices.Count == bits
                && r.Rows[0].Text.StartsWith("0x" + a.ToString(fmt, CultureInfo.InvariantCulture), StringComparison.Ordinal)
                && r.Rows[1].Text.StartsWith("0x" + b.ToString(fmt, CultureInfo.InvariantCulture), StringComparison.Ordinal)
                && At(r.Rows[0].StartSeconds, fs, indices[0]) && At(r.Rows[0].EndSeconds, fs, indices[bits - 1])
                && r.Rows[0].Lane == 1 && r.Rows[1].Lane == 2
                && !Has(r, "share a sample interval")
                && ExactObservedGuides(r, words, cpol, cpha, fs, bits, msb, active);
            total++; if (!ok) { bad++; if (detail.Length == 0) detail = "bits=" + bits + " mode=" + cpol + cpha + " order=" + order + " active=" + active + " rows=" + r.Rows.Count; }
        }
        Check("independent edge fixture: modes, bit orders, CS polarities and 1..32-bit duplex words", total == 112 && bad == 0,
            "cases=" + total + " failed=" + bad + " " + detail);
        // Exact 4- versus 10-sample full clock periods, built without the encoder.
        List<int> ignored; var sparse = HandBuilt(0, 0, true, 0, 8, 0xA5, 0x5A, 2, out ignored, false);
        var good = HandBuilt(0, 0, true, 0, 8, 0xA5, 0x5A, 5, out ignored, false);
        var decoder = new SpiDecoder(); var cfg8 = Config(0, 0);
        DecoderResult slow = decoder.Decode(new LogicCapture(sparse, fs, 4), cfg8);
        DecoderResult dense = decoder.Decode(new LogicCapture(good, fs, 4), cfg8);
        Check("low sampled SPI clock warns; sufficiently dense synthetic clock clears only that warning",
            Has(slow, "sampling is sparse") && !Has(dense, "sampling is sparse") && slow.Rows.Count == 2 && dense.Rows.Count == 2);
        // Same observed four-sample period at two rates. This is an
        // arithmetic target for the observed clock, not a physical guarantee.
        DecoderResult high = decoder.Decode(new LogicCapture(sparse, 20000000.0, 4), cfg8);
        DecoderResult enormous = decoder.Decode(new LogicCapture(sparse, double.MaxValue, 4), cfg8);
        Check("SPI sparse rate target uses actual observed clock and never promises hardware support",
            Has(slow, "target at least 2000000 S/s") && Has(high, "target at least 40000000 S/s")
            && Has(high, "may exceed hardware limits") && high.Rows.Count == slow.Rows.Count
            && Has(enormous, "target exceeds representable range"));
        // Apparent short interval is only across a known discontinuity.
        // Within each half, all *observed* full periods are ten samples.
        var seamClock = new List<uint>(); Emit(seamClock, 0, 0, 0, 1, 3); Emit(seamClock, 0, 0, 0, 0, 5);
        for (int i = 0; i < 5; i++) { Emit(seamClock, 1, 0, 0, 0, 5); if (i < 4) Emit(seamClock, 0, 0, 0, 0, 5); }
        int clockSeam = seamClock.Count; Emit(seamClock, 0, 0, 0, 0, 1);
        for (int i = 0; i < 5; i++) { Emit(seamClock, 1, 0, 0, 0, 5); Emit(seamClock, 0, 0, 0, 0, 5); }
        Emit(seamClock, 0, 0, 0, 1, 3);
        uint[] seamWords = seamClock.ToArray();
        var across = new LogicCapture(seamWords, fs, 4);
        var separated = new LogicCapture(seamWords, fs, 4) { SegmentStarts = new[] { clockSeam } };
        Check("SPI sample-rate target never measures a clock period across a seam",
            Has(decoder.Decode(across, cfg8), "sampling is sparse")
            && !Has(decoder.Decode(separated, cfg8), "sampling is sparse"));
        var tooFew = new List<uint>(); Emit(tooFew, 0, 0, 0, 1, 3); Emit(tooFew, 0, 0, 0, 0, 3);
        for (int i = 0; i < 4; i++) { Emit(tooFew, 1, 0, 0, 0, 2); Emit(tooFew, 0, 0, 0, 0, 2); }
        Emit(tooFew, 0, 0, 0, 1, 3);
        Check("SPI sparse target requires four observed full periods",
            !Has(decoder.Decode(new LogicCapture(tooFew.ToArray(), fs, 4), cfg8), "sampling is sparse"));
        var changingRate = new List<uint>(); Emit(changingRate, 0, 0, 0, 1, 5); Emit(changingRate, 0, 0, 0, 0, 5);
        for (int i = 0; i < 5000; i++) { Emit(changingRate, 1, 0, 0, 0, 10); Emit(changingRate, 0, 0, 0, 0, 10); }
        for (int i = 0; i < 8; i++) { Emit(changingRate, 1, 0, 0, 0, 2); Emit(changingRate, 0, 0, 0, 0, 2); }
        Emit(changingRate, 0, 0, 0, 1, 5);
        var oneLane = new DecoderConfig(); oneLane.MapPin(SpiDecoder.SclkPin, 0); oneLane.MapPin(SpiDecoder.MosiPin, 1); oneLane.MapPin(SpiDecoder.CsPin, 3);
        DecoderResult lateFast = decoder.Decode(new LogicCapture(changingRate.ToArray(), fs, 4), oneLane);
        Check("late sparse SCLK burst is warned even after more than 4096 slow periods", Has(lateFast, "sampling is sparse"));
    }
    private static CompiledProtocolPlan Plan(int bytes, int mode)
    {
        var payload = new StringBuilder();
        for (int i = 0; i < bytes; i++) { if (i > 0) payload.Append(' '); payload.Append(((i * 37 + 0xA5) & 255).ToString("X2", CultureInfo.InvariantCulture)); }
        var commands = new List<ProtocolQueueCommand> { new ProtocolQueueCommand { Payload = payload.ToString(), PostGapTicks = 8 } };
        return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Spi, commands, 250000, 0,
            (mode >> 1) & 1, mode & 1, EncoderRepeatMode.SingleShot, 1,
            new[] { 0, 1, 2 }, new[] { 2, 3, 4 }, new[] { true, true, true });
    }
    private static CompiledProtocolPlan RatePlan(double rate)
    {
        return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Spi,
            new List<ProtocolQueueCommand> { new ProtocolQueueCommand { Payload = "A5 3C 00 FF", PostGapTicks = 8 } },
            rate, 0, 0, 0, EncoderRepeatMode.SingleShot, 1,
            new[] { 0, 1, 2 }, new[] { 2, 3, 4 }, new[] { true, true, true });
    }
    private static CompiledProtocolPlan TwoCommands()
    {
        var commands = new List<ProtocolQueueCommand> {
            new ProtocolQueueCommand { Payload = "A5 3C", PostGapTicks = 8 },
            new ProtocolQueueCommand { Payload = "80 01 F0", PostGapTicks = 8 }
        };
        return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Spi, commands, 250000, 0,
            0, 0, EncoderRepeatMode.SingleShot, 1, new[] { 0, 1, 2 },
            new[] { 2, 3, 4 }, new[] { true, true, true });
    }
    private static int CsTransactions(uint[] words)
    {
        int n = 0; for (int i = 1; i < words.Length; i++) if ((words[i - 1] & 4) != 0 && (words[i] & 4) == 0) n++; return n;
    }
    private static void Safety(JsonElement vector)
    {
        var expected = vector.GetProperty("expected"); int[] mosi = Integers(expected.GetProperty("mosi"));
        int[] miso = Integers(expected.GetProperty("miso")); uint[] words = Expand(vector);
        double fs = vector.GetProperty("sample_rate_hz").GetDouble(); var decoder = new SpiDecoder(); var cfg = Config(0, 0);
        uint[] badEdge = (uint[])words.Clone(); int[] sampleEdges = Integers(expected.GetProperty("sample_edge_index"));
        int first = sampleEdges[0], second = sampleEdges[1];
        badEdge[first - 1] &= ~(1u << 1); badEdge[first] |= 1u << 1; // MOSI and sampling SCLK change in one interval
        badEdge[second - 1] |= 1u << 1; badEdge[second] &= ~(1u << 1);
        DecoderResult uncertain = decoder.Decode(new LogicCapture(badEdge, fs, 4), cfg);
        bool firstMarked = uncertain.Rows.Count == 8 && uncertain.Rows[0].Text.IndexOf("uncertain", StringComparison.OrdinalIgnoreCase) >= 0
            && uncertain.Rows[1].Text.IndexOf("uncertain", StringComparison.OrdinalIgnoreCase) < 0
            && uncertain.Rows[4].Text.IndexOf("uncertain", StringComparison.OrdinalIgnoreCase) < 0;
        Check("sample-coincident MOSI change marks affected word and explains timing uncertainty", firstMarked && Has(uncertain, "sampling"),
            "first=" + (uncertain.Rows.Count > 0 ? uncertain.Rows[0].Text : "none") + " warnings=" + string.Join(" | ", uncertain.Warnings));
        bool bitMarked = false, cleanMiso = true;
        foreach (var cell in uncertain.BitAnnotations)
        {
            if (cell.Lane == 1 && cell.Label == "b6=0 ?") bitMarked = true;
            if (cell.Lane == 2 && cell.Label.EndsWith(" ?", StringComparison.Ordinal)) cleanMiso = false;
        }
        Check("uncertainty marks only the observed affected bit and lane", bitMarked && cleanMiso);
        Check("uncertain event label breaks byte matching rather than promoting the observed value",
            ProtocolMatcher.ParseLabelByte(uncertain.Rows[0].Text) == null
            && ProtocolMatcher.ParseLabelByte(uncertain.Rows[1].Text) == 0x3C
            && ProtocolMatcher.ParseLabelByte(uncertain.Rows[4].Text) == 0x5A);
        Check("non-byte SPI word label cannot satisfy a byte match",
            ProtocolMatcher.ParseLabelByte("0x55 " + SpiDecoder.NonByteWordPrefix + "7]") == null
            && ProtocolMatcher.ParseLabelByte("0x55") == 0x55);
        int activeStart = 0;
        while (activeStart < words.Length && Level(words[activeStart], 3) != 0) activeStart++;
        var activeThenClean = new List<uint>();
        for (int i = activeStart; i < words.Length; i++) activeThenClean.Add(words[i]);
        activeThenClean.AddRange(words);
        DecoderResult startActive = decoder.Decode(new LogicCapture(activeThenClean.ToArray(), fs, 4), cfg);
        Check("capture starting inside active CS marks uncertain alignment until a real new transaction",
            startActive.Rows.Count == 16 && startActive.Rows[0].Text.IndexOf("uncertain: frame alignment", StringComparison.Ordinal) >= 0
            && ProtocolMatcher.ParseLabelByte(startActive.Rows[0].Text) == null
            && ProtocolMatcher.ParseLabelByte(startActive.Rows[4].Text) == 0xA5);
        int firstIdle = activeStart;
        while (firstIdle < words.Length && Level(words[firstIdle], 3) == 0) firstIdle++;
        var idleAtSeam = new List<uint>();
        for (int i = activeStart; i < firstIdle; i++) idleAtSeam.Add(words[i]);
        int gapAtIdle = idleAtSeam.Count; idleAtSeam.Add(words[firstIdle]);
        for (int i = activeStart; i < words.Length; i++) idleAtSeam.Add(words[i]);
        var afterIdleGap = new LogicCapture(idleAtSeam.ToArray(), fs, 4) { SegmentStarts = new[] { gapAtIdle } };
        DecoderResult recovered = decoder.Decode(afterIdleGap, cfg);
        Check("observed inactive CS at a gap allows a later clean assertion to establish alignment",
            recovered.Rows.Count == 16 && ProtocolMatcher.ParseLabelByte(recovered.Rows[0].Text) == null
            && ProtocolMatcher.ParseLabelByte(recovered.Rows[4].Text) == 0xA5,
            "next=" + (recovered.Rows.Count > 4 ? recovered.Rows[4].Text : "none"));
        var noCsCfg = new DecoderConfig(); noCsCfg.MapPin(SpiDecoder.SclkPin, 0); noCsCfg.MapPin(SpiDecoder.MosiPin, 1);
        DecoderResult noCs = decoder.Decode(new LogicCapture(words, fs, 4), noCsCfg);
        Check("CS-less SPI rows remain visible but cannot be promoted to aligned byte matches",
            noCs.Rows.Count == 4 && noCs.Rows[0].Text.IndexOf("uncertain: frame alignment", StringComparison.Ordinal) >= 0
            && ProtocolMatcher.ParseLabelByte(noCs.Rows[0].Text) == null);
        uint[] simultaneousCs = (uint[])words.Clone();
        for (int i = activeStart; i < first; i++) simultaneousCs[i] |= 1u << 3; // CS asserts in the sampling-edge interval
        DecoderResult csCoincident = decoder.Decode(new LogicCapture(simultaneousCs, fs, 4), cfg);
        Check("coincident CS assertion and sampling clock marks the complete frame alignment uncertain",
            csCoincident.Rows.Count == 8 && csCoincident.Rows[0].Text.IndexOf("uncertain: frame alignment", StringComparison.Ordinal) >= 0
            && ProtocolMatcher.ParseLabelByte(csCoincident.Rows[0].Text) == null);
        uint[] idleMismatch = (uint[])words.Clone(); idleMismatch[idleMismatch.Length - 1] |= 1u;
        DecoderResult idle = decoder.Decode(new LogicCapture(idleMismatch, fs, 4), cfg);
        Check("end-only CPOL mismatch reports the actual end level", Has(idle, "idles high while CPOL=0"),
            "warnings=" + string.Join(" | ", idle.Warnings));
        bool allModes = true;
        for (int mode = 0; mode < 4; mode++)
        {
            var candidate = Plan(4, mode);
            DecoderResult v = ProtocolEncoderEngine.VerifyDecodeRoundTrip(candidate, 0, mode >> 1, mode & 1);
            allModes &= v.Error == null && v.Rows.Count == 4 && candidate.CommandSpans[0].VerifiedOk;
        }
        Check("each encoder mode verifies every requested byte", allModes);
        var good = Plan(4, 0); DecoderResult goodDecode = ProtocolEncoderEngine.VerifyDecodeRoundTrip(good, 0, 0, 0);
        Check("mode-0 preview recognizes the expected SPI bytes", goodDecode.Error == null && good.CommandSpans[0].VerifiedOk,
            "label=" + good.CommandSpans[0].DecodedLabel);
        var wrong = Plan(4, 0); DecoderResult wrongDecode = ProtocolEncoderEngine.VerifyDecodeRoundTrip(wrong, 0, 0, 1);
        Check("wrong-phase decode must not be advertised as a verified command", !wrong.CommandSpans[0].VerifiedOk,
            "label=" + wrong.CommandSpans[0].DecodedLabel + "; rows=" + wrongDecode.Rows.Count);
        var wrongPolAndPhase = Plan(4, 0);
        ProtocolEncoderEngine.VerifyDecodeRoundTrip(wrongPolAndPhase, 0, 1, 1);
        Check("coincidentally correct bytes in the wrong CPOL/CPHA pair are not verified", !wrongPolAndPhase.CommandSpans[0].VerifiedOk);
        var tampered = Plan(4, 0); int tick = tampered.CommandSpans[0].StartTick + 6;
        tampered.PreviewWords[tick] ^= 1u << 1; tampered.PreviewWords[tick + 1] ^= 1u << 1;
        ProtocolEncoderEngine.VerifyDecodeRoundTrip(tampered, 0, 0, 0);
        Check("corrupting a preview MOSI bit refuses byte verification", !tampered.CommandSpans[0].VerifiedOk,
            "label=" + tampered.CommandSpans[0].DecodedLabel);
        var multiple = TwoCommands();
        DecoderResult multiDecoded = ProtocolEncoderEngine.VerifyDecodeRoundTrip(multiple, 0, 0, 0);
        Check("multiple commands verify against their own payload and CS span", multiDecoded.Rows.Count == 5
            && multiple.CommandSpans.Count == 2 && multiple.CommandSpans[0].VerifiedOk && multiple.CommandSpans[1].VerifiedOk);
        int secondTick = multiple.CommandSpans[1].StartTick + 6;
        multiple.PreviewWords[secondTick] ^= 1u << 1; multiple.PreviewWords[secondTick + 1] ^= 1u << 1;
        ProtocolEncoderEngine.VerifyDecodeRoundTrip(multiple, 0, 0, 0);
        Check("tampering second command leaves the first verdict separate", multiple.CommandSpans[0].VerifiedOk && !multiple.CommandSpans[1].VerifiedOk);
        var maxPlan = Plan(127, 3);
        DecoderResult maxDecoded = ProtocolEncoderEngine.VerifyDecodeRoundTrip(maxPlan, 0, 1, 1);
        Check("largest atomic SPI payload is verified byte-for-byte", maxDecoded.Error == null
            && maxDecoded.Rows.Count == 127 && maxPlan.CommandSpans[0].VerifiedOk);
        bool clocks = true; string rateDetail = "";
        foreach (double rate in new[] { 250000.0, 1000000.0, 4000000.0, 8000000.0, 15000000.0, 25000000.0, 30000000.0 })
        {
            var high = RatePlan(rate); var decoded = ProtocolEncoderEngine.VerifyDecodeRoundTrip(high, 0, 0, 0);
            double solved = high.Clock.TimerClockHz / ((high.Clock.Psc + 1.0) * (high.Clock.Arr + 1.0));
            clocks &= high.Clock.Fout == solved && high.ActualBitRateHz == solved / 4.0
                && decoded.Error == null && high.CommandSpans[0].VerifiedOk;
            if (rate == 8000000.0) rateDetail = "8 MHz request => " + high.ActualBitRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz modeled actual";
        }
        bool aboveRefused = false;
        try { RatePlan(31000000.0); } catch (ArgumentException) { aboveRefused = true; }
        Check("SPI rate sweep uses the solved timer rate and refuses above its modeled limit", clocks && aboveRefused, rateDetail + "; physical DMA/pins not measured");
        foreach (int size in new[] { 120, 121, 127, 128 })
        {
            var p = Plan(size, 0); bool wantAtomic = size <= 127;
            bool shape = p.CommandSpans[0].HardwareAtomic == wantAtomic;
            if (wantAtomic)
            {
                shape &= p.Segments.Count == 1 && p.Segments[0].Points <= ProtocolEncoderEngine.MaxDmaPoints
                    && CsTransactions(p.Segments[0].Words) == 1;
            }
            Check("SPI " + size + " bytes fits/refuses atomic DMA truthfully", shape,
                "atomic=" + p.CommandSpans[0].HardwareAtomic + " segments=" + p.Segments.Count
                + " firstPoints=" + (p.Segments.Count > 0 ? p.Segments[0].Points : 0));
        }
        Check("report fixture has expected full-duplex source bytes", mosi.Length == 4 && miso.Length == 4);
    }
    private static uint[] LongMode0(int bits)
    {
        // Independent direct wire fixture, not the product encoder. 100 MS/s
        // with eight samples per clock represents a synthetic 12.5 MHz SCLK;
        // it makes no assertion about the user's board or analog timing.
        var words = new List<uint>(bits * 8 + 15);
        Emit(words, 0, 0, 0, 1, 5);
        Emit(words, 0, 0, 0, 0, 5);
        for (int i = 0; i < bits; i++)
        {
            int b = i / 8, shift = 7 - i % 8;
            int m = (((b * 73 + 37) & 255) >> shift) & 1;
            int s = (((b * 19 + 91) & 255) >> shift) & 1;
            Emit(words, 0, m, s, 0, 4); // drive during inactive clock
            Emit(words, 1, m, s, 0, 4); // sample on rising edge
        }
        Emit(words, 0, 0, 0, 1, 5); // observed final falling edge + deselect
        return words.ToArray();
    }
    private static bool EqualRows(DecoderResult a, DecoderResult b)
    {
        if (a.Error != b.Error || a.Rows.Count != b.Rows.Count || a.Annotations.Count != b.Annotations.Count) return false;
        for (int i = 0; i < a.Rows.Count; i++)
        {
            var x = a.Rows[i]; var y = b.Rows[i];
            if (x.Lane != y.Lane || x.Kind != y.Kind || x.Text != y.Text
                || x.StartSeconds != y.StartSeconds || x.EndSeconds != y.EndSeconds) return false;
        }
        for (int i = 0; i < a.Annotations.Count; i++)
        {
            var x = a.Annotations[i]; var y = b.Annotations[i];
            if (x.Lane != y.Lane || x.Label != y.Label || x.StartSeconds != y.StartSeconds || x.EndSeconds != y.EndSeconds) return false;
        }
        return true;
    }
    private static bool EqualGuides(DecoderResult a, DecoderResult b)
    {
        if (a.BitAnnotations.Count != b.BitAnnotations.Count) return false;
        for (int i = 0; i < a.BitAnnotations.Count; i++)
        {
            var x = a.BitAnnotations[i]; var y = b.BitAnnotations[i];
            if (x.Lane != y.Lane || x.Label != y.Label || x.StartSeconds != y.StartSeconds || x.EndSeconds != y.EndSeconds) return false;
        }
        return true;
    }
    private static void LongTransactions()
    {
        const double fs = 100000000.0;
        const int bytes = 3072, bits = bytes * 8, cap = 8192;
        var decoder = new SpiDecoder(); var cfg = Config(0, 0);
        uint[] wire = LongMode0(bits);
        var capture = new LogicCapture(wire, fs, 4);
        DecoderResult first = decoder.Decode(capture, cfg);
        DecoderResult latest = decoder.DecodeWithLatestBitGuides(capture, cfg);
        bool bytesOk = first.Error == null && first.Rows.Count == bytes * 2;
        if (bytesOk) for (int lane = 0; lane < 2; lane++) for (int i = 0; i < bytes; i++)
        {
            DecoderRow row = first.Rows[lane * bytes + i];
            int want = lane == 0 ? (i * 73 + 37) & 255 : (i * 19 + 91) & 255;
            bytesOk &= row.Lane == lane + 1 && ProtocolMatcher.ParseLabelByte(row.Text) == want
                && At(row.StartSeconds, fs, 10 + (i * 8) * 8 + 4)
                && At(row.EndSeconds, fs, 10 + (i * 8 + 7) * 8 + 4);
        }
        Check("long CS-framed synthetic 12.5 MHz SPI preserves every duplex byte and sampled-edge span",
            bytesOk && !Has(first, "sampling is sparse") && wire.Length < 250000,
            "bytes/lane=" + bytes + " samples=" + wire.Length + "; physical device not measured");
        Check("first/latest guide policy never changes decoded words, word annotations or timings", EqualRows(first, latest));
        bool locations = first.BitAnnotations.Count == cap * 2 && latest.BitAnnotations.Count == cap * 2;
        if (locations)
        {
            for (int lane = 0; lane < 2; lane++)
            {
                int start = lane * cap;
                locations &= first.BitAnnotations[start].Lane == lane + 1
                    && At(first.BitAnnotations[start].StartSeconds, fs, 18)
                    && latest.BitAnnotations[start].Lane == lane + 1
                    && At(latest.BitAnnotations[start].StartSeconds, fs, 10 + (bits - cap) * 8)
                    && At(latest.BitAnnotations[start + cap - 1].EndSeconds, fs, 10 + bits * 8);
            }
        }
        Check("bounded guides retain the first or latest observed cells, on both lanes", locations
            && Has(first, "first 8192") && Has(first, "later")
            && Has(latest, "latest 8192") && Has(latest, "earlier"),
            "first=" + first.BitAnnotations.Count + " latest=" + latest.BitAnnotations.Count);
        DecoderDisplayOrder.SortChronologically(latest);
        bool clipped = DecoderDisplayOrder.KeepLatest(latest, cap);
        bool tailOnBoth = false;
        if (clipped && latest.BitAnnotations.Count == cap)
        {
            bool mosi = false, miso = false;
            foreach (DecoderAnnotation a in latest.BitAnnotations) { mosi |= a.Lane == 1; miso |= a.Lane == 2; }
            tailOnBoth = mosi && miso
                && At(latest.BitAnnotations[latest.BitAnnotations.Count - 1].EndSeconds, fs, 10 + bits * 8);
        }
        Check("live chronological display cap includes recent guides on both lanes", tailOnBoth);
        var shortCapture = new LogicCapture(LongMode0(64), fs, 4);
        DecoderResult smallFirst = decoder.Decode(shortCapture, cfg), smallLatest = decoder.DecodeWithLatestBitGuides(shortCapture, cfg);
        Check("below the cap, first/latest guide policies are exactly identical", EqualRows(smallFirst, smallLatest)
            && EqualGuides(smallFirst, smallLatest) && !Has(smallLatest, "capped"));
        var exactly = new LogicCapture(LongMode0(cap + 1), fs, 4);
        DecoderResult exactFirst = decoder.Decode(exactly, cfg), exactLatest = decoder.DecodeWithLatestBitGuides(exactly, cfg);
        Check("exactly 8192 observed guides do not claim that a cap dropped data", exactFirst.BitAnnotations.Count == cap * 2
            && EqualGuides(exactFirst, exactLatest) && !Has(exactFirst, "capped") && !Has(exactLatest, "capped"));
        var oneOver = new LogicCapture(LongMode0(cap + 2), fs, 4);
        DecoderResult oneFirst = decoder.Decode(oneOver, cfg), oneLatest = decoder.DecodeWithLatestBitGuides(oneOver, cfg);
        Check("one guide beyond the cap reports exactly one omitted per lane", Has(oneFirst, "1 later observed guide")
            && Has(oneLatest, "1 earlier observed guide") && EqualRows(oneFirst, oneLatest)
            && At(oneLatest.BitAnnotations[0].StartSeconds - oneFirst.BitAnnotations[0].StartSeconds, fs, 8));
        int seam = 10 + 1001 * 8 + 4;
        var discontinuous = new LogicCapture(wire, fs, 4) { SegmentStarts = new[] { seam } };
        DecoderResult seamFirst = decoder.Decode(discontinuous, cfg), seamLatest = decoder.DecodeWithLatestBitGuides(discontinuous, cfg);
        bool doesNotCross = EqualRows(seamFirst, seamLatest) && Has(seamLatest, "discontinuity");
        foreach (DecoderRow row in seamLatest.Rows) if (row.EndSeconds * fs >= seam) doesNotCross = false;
        foreach (DecoderAnnotation cell in seamLatest.BitAnnotations) if (cell.EndSeconds * fs >= seam) doesNotCross = false;
        Check("latest-guide mode cannot bridge an unobserved seam or fabricate post-gap framing", doesNotCross);
        DecoderResult unframed = decoder.DecodeWithLatestBitGuides(capture, Config(0, 0, false));
        Check("long no-CS capture remains alignment-uncertain in latest-guide mode", unframed.Rows.Count == bytes * 2
            && unframed.Rows[0].Text.Contains(SpiDecoder.AlignmentUncertaintyTag)
            && ProtocolMatcher.ParseLabelByte(unframed.Rows[0].Text) == null);
    }
    private static void CoincidentDeselect()
    {
        var decoder = new SpiDecoder(); bool safe = true; int cases = 0;
        for (int cpol = 0; cpol <= 1; cpol++) for (int cpha = 0; cpha <= 1; cpha++)
        for (int active = 0; active <= 1; active++)
        {
            List<int> samples; uint[] wire = HandBuilt(cpol, cpha, true, active, 16, 0xA55Au, 0x3CC3u, 4, out samples);
            int last = samples[15];
            for (int i = last; i < wire.Length; i++)
                wire[i] = active == 0 ? wire[i] | 8u : wire[i] & ~8u;
            DecoderConfig cfg = Config(cpol, cpha); cfg.SetOption("cs-polarity", active == 0 ? "low" : "high");
            DecoderResult r = decoder.Decode(new LogicCapture(wire, 100000000.0, 4), cfg);
            safe &= r.Error == null && r.Rows.Count == 2 && Has(r, "deselection and SCLK")
                && Has(r, "physical edge order") && Has(r, "partial word");
            foreach (DecoderRow row in r.Rows) safe &= row.EndSeconds * 100000000.0 < last;
            cases++;
        }
        Check("CS deassertion at a sampling edge warns and never completes the partial word", safe, "modes/polarities=" + cases);
        bool guideSafe = true; int guideCases = 0;
        for (int cpol = 0; cpol <= 1; cpol++) for (int active = 0; active <= 1; active++)
        {
            List<int> samples; uint[] wire = HandBuilt(cpol, 0, true, active, 8, 0xA5u, 0x3Cu, 4, out samples);
            int launch = samples[7] + 1;
            while (launch < wire.Length && Level(wire[launch - 1], 0) == Level(wire[launch], 0)) launch++;
            if (launch >= wire.Length) throw new InvalidDataException("missing last launch boundary");
            for (int i = launch; i < wire.Length; i++) wire[i] = active == 0 ? wire[i] | 8u : wire[i] & ~8u;
            DecoderConfig cfg = Config(cpol, 0); cfg.SetOption("cs-polarity", active == 0 ? "low" : "high");
            DecoderResult r = decoder.Decode(new LogicCapture(wire, 100000000.0, 4), cfg);
            int uncertainGuides = 0;
            foreach (DecoderAnnotation guide in r.BitAnnotations)
                if (At(guide.EndSeconds, 100000000.0, launch) && guide.Label.EndsWith(" ?", StringComparison.Ordinal)) uncertainGuides++;
            guideSafe &= r.Error == null && r.Rows.Count == 2 && uncertainGuides == 2 && Has(r, "deselection and SCLK");
            guideCases++;
        }
        Check("a bit guide ending at coincident CS deassertion stays visible but uncertain", guideSafe, "polarities=" + guideCases);
    }
    private static bool OracleSeams(int n, int length, int offset)
    {
        long phase = (long)offset % length;
        if (phase < 0) phase += length;
        var want = new List<int>();
        for (int i = 1; i < n; i++) if (((long)i + phase) % length == 0) want.Add(i);
        int[] got = LogicFilter.BuildSeamIndexArray(n, length, offset, null);
        if (got.Length != want.Count) return false;
        for (int i = 0; i < got.Length; i++) if (got[i] != want[i]) return false;
        return true;
    }
    private static void UniformSeamBoundaries()
    {
        int[] lengths = { 2, 3, 16, 1000, 1073741824, 2000000000, int.MaxValue };
        int[] offsets = { int.MinValue, -2000000001, -1, 0, 1, 999,
            1073741823, 1999999997, 1999999999, int.MaxValue - 1, int.MaxValue };
        bool edges = true; int count = 0;
        foreach (int length in lengths) foreach (int offset in offsets)
        {
            try { edges &= OracleSeams(31, length, offset); }
            catch (Exception) { edges = false; }
            count++;
        }
        Check("uniform seam phase handles full Int32 offsets without overflow", edges, "cases=" + count);
        var random = new Random(0x51EA); bool fuzz = true;
        for (int i = 0; i < 10000; i++)
        {
            int length = (i % 3 == 0) ? 2 + random.Next(200) : 2 + random.Next(int.MaxValue - 2);
            int offset = random.Next(int.MaxValue);
            if ((i & 1) != 0) offset = -offset;
            try { fuzz &= OracleSeams(31, length, offset); }
            catch (Exception) { fuzz = false; }
        }
        Check("uniform seam phase matches independent Int64 oracle", fuzz, "deterministic cases=10000");

        bool spi = true; int cases = 0; var decoder = new SpiDecoder(); const double fs = 1000000.0;
        for (int cpol = 0; cpol < 2; cpol++) for (int cpha = 0; cpha < 2; cpha++)
        for (int active = 0; active < 2; active++)
        {
            List<int> samples; uint[] transaction = HandBuilt(cpol, cpha, true, active, 16, 0xA55Au, 0x3CC3u, 4, out samples);
            uint[] wire = new uint[transaction.Length * 2];
            Array.Copy(transaction, wire, transaction.Length); Array.Copy(transaction, 0, wire, transaction.Length, transaction.Length);
            int seam = samples[2] + 1; const int length = 2000000000;
            var explicitCapture = new LogicCapture(wire, fs, 4) { SegmentStarts = new[] { seam } };
            var uniformCapture = new LogicCapture(wire, fs, 4) { SegmentLength = length, SegmentOffset = length - seam };
            var cfg = Config(cpol, cpha); cfg.SetOption("cs-polarity", active == 0 ? "low" : "high");
            foreach (bool latest in new[] { false, true })
            {
                try
                {
                    DecoderResult expected = latest ? decoder.DecodeWithLatestBitGuides(explicitCapture, cfg) : decoder.Decode(explicitCapture, cfg);
                    DecoderResult actual = latest ? decoder.DecodeWithLatestBitGuides(uniformCapture, cfg) : decoder.Decode(uniformCapture, cfg);
                    bool same = Has(expected, "discontinuity") && Has(actual, "discontinuity")
                        && EqualRows(expected, actual) && EqualGuides(expected, actual);
                    foreach (DecoderRow row in actual.Rows) if (row.StartSeconds * fs < seam && row.EndSeconds * fs > seam) same = false;
                    foreach (DecoderAnnotation bit in actual.BitAnnotations) if (bit.StartSeconds * fs < seam && bit.EndSeconds * fs > seam) same = false;
                    spi &= same;
                }
                catch (Exception) { spi = false; }
                cases++;
            }
        }
        Check("large uniform phase preserves observed SPI seam for all modes and guide policies", spi,
            "modes/polarities/policies=" + cases);
    }
    public static int Main(string[] args)
    {
        using (var doc = JsonDocument.Parse(File.ReadAllText(args[0])))
        {
            JsonElement first = default(JsonElement); int count = 0;
            foreach (JsonElement v in doc.RootElement.EnumerateArray())
            { if (count == 0) first = v; Vector(v); count++; }
            Check("exactly four report SPI modes exercised", count == 4); HandMatrix(); Safety(first); LongTransactions(); CoincidentDeselect(); UniformSeamBoundaries();
        }
        Console.WriteLine("SPI AUDIT: " + passed + " passed / " + failed + " failed (synthetic only; no board/WPF)");
        return failed == 0 ? 0 : 1;
    }
}
