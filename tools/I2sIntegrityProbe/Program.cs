// Actual I2S decoder; report fixture plus separately generated clock/WS wire.
// The synthetic fixtures are not a board test or protocol certification.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class I2sIntegrity
{
    private static int pass, fail;
    private const double Fs = 1000000;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static bool Warning(DecoderResult r, string text)
    { foreach (string w in r.Warnings) if (w.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }
    private static DecoderConfig Config(int width)
    {
        var c = new DecoderConfig(); c.MapPin("sck", 0); c.MapPin("ws", 1); c.MapPin("sd", 2);
        c.SetOption("format", "i2s"); c.SetOption("word-bits", width.ToString()); return c;
    }
    private static DecoderResult Decode(uint[] w, int width, double fs, int seam = -1)
    {
        var c = new LogicCapture(w, fs, 3);
        if (seam > 0 && seam < w.Length) c.SegmentStarts = new[] { seam };
        return new I2sDecoder().Decode(c, Config(width));
    }
    private static void Clock(List<uint> wire, int ws, int sd)
    {
        uint v = (uint)((ws << 1) | (sd << 2));
        for (int i = 0; i < 4; i++) wire.Add(v);
        for (int i = 0; i < 4; i++) wire.Add(v | 1u);
    }
    // Build slot clocks independently: on a no-padding Philips slot, the WS
    // transition clock carries the previous word's LSB. With longer slots all
    // data fit before the next transition.
    private static uint[] Wire(uint[] values, int width, int slotWidth)
    {
        var wire = new List<uint>(); Clock(wire, 1, 0); Clock(wire, 1, 0);
        for (int k = 0; k < values.Length; k++)
        {
            int ws = k % 2; int previousLsb = k > 0 && slotWidth == width ? (int)(values[k - 1] & 1) : 0;
            Clock(wire, ws, previousLsb);
            int dataHere = Math.Min(width, slotWidth - 1);
            for (int b = width - 1; b >= width - dataHere; b--) Clock(wire, ws, (int)((values[k] >> b) & 1));
            for (int p = 1 + dataHere; p < slotWidth; p++) Clock(wire, ws, 0);
        }
        Clock(wire, values.Length % 2, slotWidth == width ? (int)(values[values.Length - 1] & 1) : 0);
        Clock(wire, values.Length % 2, 0);
        return wire.ToArray();
    }
    private static bool Words(DecoderResult r, uint[] values)
    {
        if (r.Error != null || r.Rows.Count != values.Length) return false;
        for (int i = 0; i < values.Length; i++)
            if (r.Rows[i].Kind != "i2s-word" || !r.Rows[i].Text.StartsWith((i % 2 == 0 ? "L 0x" : "R 0x") + values[i].ToString("X") + " · ", StringComparison.Ordinal)
                || r.Rows[i].Text.Contains("[uncertain:")) return false;
        return true;
    }
    private static bool Crosses(DecoderResult r, int seam, double fs)
    {
        foreach (DecoderRow x in r.Rows) if (x.StartSeconds * fs < seam - 1e-6 && x.EndSeconds * fs > seam + 1e-6) return true;
        foreach (DecoderAnnotation x in r.Annotations) if (x.StartSeconds * fs < seam - 1e-6 && x.EndSeconds * fs > seam + 1e-6) return true;
        foreach (DecoderAnnotation x in r.BitAnnotations) if (x.StartSeconds * fs < seam - 1e-6 && x.EndSeconds * fs > seam + 1e-6) return true;
        return false;
    }
    private static bool Marked(DecoderResult r)
    { foreach (DecoderRow x in r.Rows) if (x.Text.Contains("[uncertain:")) return true; return false; }
    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("report vector path required");
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(args[0])))
        {
            JsonElement v = doc.RootElement; double fs = v.GetProperty("sample_rate_hz").GetDouble();
            int n = v.GetProperty("total_samples").GetInt32(), at = 0; var words = new uint[n];
            foreach (JsonElement run in v.GetProperty("rle").EnumerateArray())
            {
                uint value = run[0].GetUInt32(); int count = run[1].GetInt32();
                if (count <= 0 || at > n - count || value >= 8) throw new InvalidDataException("bad RLE");
                for (int i = 0; i < count; i++) words[at++] = value;
            }
            if (at != n) throw new InvalidDataException("bad length");
            var expected = new List<uint>();
            foreach (JsonElement pair in v.GetProperty("expected").GetProperty("words").EnumerateArray()) expected.Add(pair[1].GetUInt32());
            DecoderResult r = Decode(words, 16, fs);
            Check("archived 16-bit I2S slot vector: all four stereo words", Words(r, expected.ToArray()), "rows=" + r.Rows.Count);
        }
        uint[] values = { 0x1234, 0xABCD, 0x0F0F, 0xF0F1 };
        uint[] compact = Wire(values, 16, 16); DecoderResult result = Decode(compact, 16, Fs);
        Check("zero-padding slots include previous LSB at the WS change", Words(result, values), "rows=" + result.Rows.Count);
        Check("longer slots still decode and ignore padding", Words(Decode(Wire(values, 16, 32), 16, Fs), values));
        var lead = new List<uint>(); for (int i = 0; i < 30; i++) Clock(lead, 1, i % 2);
        Check("a capture beginning mid-slot does not fabricate an aligned word", Decode(lead.ToArray(), 8, Fs).Rows.Count == 0);
        bool randomized = true; var rnd = new Random(449); int trials = 0;
        for (int width = 4; width <= 32; width++)
            foreach (int pad in new[] { 0, 1, 5, 16 })
            {
                var data = new uint[5]; uint mask = width == 32 ? uint.MaxValue : (1u << width) - 1;
                for (int i = 0; i < data.Length; i++) data[i] = (((uint)rnd.Next() << 1) ^ (uint)rnd.Next()) & mask;
                randomized &= Words(Decode(Wire(data, width, width + pad), width, Fs), data); trials++;
            }
        Check("widths 4..32 and four slot widths preserve independently generated payloads", randomized, "trials=" + trials);
        var clone = (uint[])compact.Clone(); bool seams = true, afterGap = true; int seamCount = 0;
        for (int seam = 1; seam < compact.Length; seam++)
        {
            DecoderResult split = Decode(compact, 16, Fs, seam); seamCount++;
            seams &= split.Error == null && !Crosses(split, seam, Fs) && Warning(split, "discontinu");
            int nextWs = compact.Length;
            for (int i = seam + 1; i < compact.Length; i++) if (((compact[i] ^ compact[i - 1]) & 2) != 0) { nextWs = i; break; }
            foreach (DecoderRow row in split.Rows) if (row.StartSeconds * Fs >= seam - 1e-6 && row.StartSeconds * Fs < nextWs - 1e-6) afterGap = false;
        }
        bool unchanged = true; for (int i = 0; i < compact.Length; i++) unchanged &= clone[i] == compact[i];
        Check("all seam placements drop crossing rows and annotations with a warning", seams && unchanged, "seams=" + seamCount);
        Check("post-gap words wait for a newly observed WS transition", afterGap);
        DecoderResult resumed = Decode(compact, 16, Fs, 30);
        bool reacquired = resumed.Error == null && resumed.Rows.Count >= 2
            && resumed.Rows[0].Text.StartsWith("R 0xABCD · ", StringComparison.Ordinal)
            && resumed.Rows[1].Text.StartsWith("L 0xF0F · ", StringComparison.Ordinal)
            && !resumed.Rows[0].Text.Contains("[uncertain:") && !resumed.Rows[1].Text.Contains("[uncertain:")
            && resumed.Rows[0].StartSeconds * Fs > 30;
        Check("post-gap reacquisition emits correctly aligned later stereo words", reacquired,
            "rows=" + resumed.Rows.Count + (resumed.Rows.Count > 0 ? " first=" + resumed.Rows[0].Text : ""));
        int sample = result.Rows.Count > 0 ? (int)Math.Round(result.Rows[0].StartSeconds * Fs) : 28;
        var dataTie = (uint[])compact.Clone(); dataTie[sample - 1] ^= 4u;
        DecoderResult uncertain = Decode(dataTie, 16, Fs);
        Check("data transition coincident with SCK marks the word unverified", Marked(uncertain) && Warning(uncertain, "edge order"));
        int wsRise = -1, previousWs = (int)((compact[4] >> 1) & 1);
        for (int i = 5; i < compact.Length; i++)
            if ((compact[i - 1] & 1) == 0 && (compact[i] & 1) != 0)
            {
                int ws = (int)((compact[i] >> 1) & 1);
                if (ws != previousWs) { wsRise = i; break; } previousWs = ws;
            }
        if (wsRise < 0) throw new InvalidDataException("fixture lacks WS transition");
        var wsTie = (uint[])compact.Clone(); wsTie[wsRise - 1] ^= 2u;
        DecoderResult uncertainWs = Decode(wsTie, 16, Fs);
        Check("WS transition coincident with SCK marks the affected word unverified", Marked(uncertainWs) && Warning(uncertainWs, "edge order"));
        Console.WriteLine("I2S INTEGRITY: " + pass + " passed / " + fail + " failed; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
