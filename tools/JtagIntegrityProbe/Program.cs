// Actual JTAG decoder against report data and separately constructed TAP clocks.
// Synthetic only: no board, physical timing, or certification.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class JtagIntegrity
{
    private const double Fs = 1000000;
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static bool Warning(DecoderResult r, string text)
    { foreach (string w in r.Warnings) if (w.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }
    private static DecoderConfig Config()
    { var c = new DecoderConfig(); c.MapPin("tck", 0); c.MapPin("tms", 1); c.MapPin("tdi", 2); c.MapPin("tdo", 3); return c; }
    private static DecoderResult Decode(uint[] w, double fs, int seam = -1)
    {
        var c = new LogicCapture(w, fs, 4); if (seam > 0 && seam < w.Length) c.SegmentStarts = new[] { seam };
        return new JtagDecoder().Decode(c, Config());
    }
    private static bool Crosses(DecoderResult r, int seam, double fs)
    {
        foreach (DecoderRow x in r.Rows) if (x.StartSeconds * fs < seam - 1e-6 && x.EndSeconds * fs > seam + 1e-6) return true;
        foreach (DecoderAnnotation x in r.Annotations) if (x.StartSeconds * fs < seam - 1e-6 && x.EndSeconds * fs > seam + 1e-6) return true;
        return false;
    }
    private static void Clock(List<uint> wire, int tms, int tdi, int tdo)
    {
        uint v = (uint)((tms << 1) | (tdi << 2) | (tdo << 3));
        for (int i = 0; i < 4; i++) wire.Add(v);
        for (int i = 0; i < 4; i++) wire.Add(v | 1u);
    }
    private static bool Bit(int i, int length) { return i == 0 || i == 64 || i == 127 || i == length - 1; }
    private static uint[] Shift(int n, bool close)
    {
        var wire = new List<uint>(); for (int i = 0; i < 5; i++) Clock(wire, 1, 0, 0);
        Clock(wire, 0, 0, 0); Clock(wire, 1, 0, 0); Clock(wire, 0, 0, 0); Clock(wire, 0, 0, 0);
        for (int i = 0; i < n; i++) Clock(wire, close && i == n - 1 ? 1 : 0, Bit(i, n) ? 1 : 0, 0);
        return wire.ToArray();
    }
    private static string Expected(int n)
    {
        BigInteger x = BigInteger.Zero;
        for (int i = 0; i < n; i++) if (Bit(i, n)) x |= BigInteger.One << i;
        string hex = x.ToString("X", CultureInfo.InvariantCulture).TrimStart('0');
        return "0x" + hex.PadLeft((n + 3) / 4, '0');
    }
    private static DecoderRow ShiftRow(DecoderResult r)
    { foreach (DecoderRow row in r.Rows) if (row.Kind == "jtag-dr") return row; return null; }
    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("report vector path required");
        uint[] words; double fs;
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(args[0])))
        {
            JsonElement v = doc.RootElement; fs = v.GetProperty("sample_rate_hz").GetDouble();
            int n = v.GetProperty("total_samples").GetInt32(), at = 0; words = new uint[n];
            foreach (JsonElement run in v.GetProperty("rle").EnumerateArray())
            {
                uint value = run[0].GetUInt32(); int len = run[1].GetInt32();
                if (len <= 0 || at > n - len || value >= 16) throw new InvalidDataException("bad RLE");
                for (int i = 0; i < len; i++) words[at++] = value;
            }
            if (at != n) throw new InvalidDataException("bad length");
        }
        DecoderResult clean = Decode(words, fs);
        Check("report reset and IR/DR data", clean.Error == null && clean.Rows.Count == 3
            && clean.Rows[1].Text.Contains("TDI 0xA") && clean.Rows[2].Text.Contains("TDI 0xA5") && clean.Rows[2].Text.Contains("TDO 0x3C"));
        bool noBridges = true; int seams = 0;
        for (int seam = 1; seam < words.Length; seam++)
        {
            DecoderResult r = Decode(words, fs, seam); seams++;
            noBridges &= r.Error == null && !Crosses(r, seam, fs) && Warning(r, "discontinu");
        }
        Check("all report seam placements discard crossing state and warn", noBridges, "seams=" + seams);
        var twin = new uint[words.Length * 2]; Array.Copy(words, twin, words.Length); Array.Copy(words, 0, twin, words.Length, words.Length);
        DecoderResult rearmed = Decode(twin, fs, words.Length); bool two = rearmed.Error == null && rearmed.Rows.Count == 6;
        if (two) two = rearmed.Rows[3].Kind == "jtag-resync" && rearmed.Rows[3].StartSeconds * fs >= words.Length && rearmed.Rows[5].Text.Contains("TDI 0xA5");
        Check("a new observed five-clock reset reacquires after the seam", two, "rows=" + rearmed.Rows.Count);
        DecoderResult rate = Decode(new uint[] { 2, 3, 2, 3, 2 }, Fs, 2);
        Check("TCK-rate guard never measures a period across the gap", rate.Error == null && Warning(rate, "discontinu"));
        foreach (int bits in new[] { 64, 65, 128, 4097 })
        {
            DecoderResult r = Decode(Shift(bits, true), Fs); DecoderRow row = ShiftRow(r);
            Check(bits + "-bit shift is exact, not wrapped modulo 64", r.Error == null && row != null
                && row.Text.Contains(bits + " bits") && row.Text.Contains("TDI " + Expected(bits)) && !row.Text.Contains("[uncertain:"));
        }
        DecoderResult over = Decode(Shift(65537, true), Fs); DecoderRow overRow = ShiftRow(over);
        Check("shift above explicit capacity is named and never shown as a complete value", over.Error == null
            && overRow == null && Warning(over, "65536"));
        uint[] partial = Shift(20, false); DecoderResult cut = Decode(partial, Fs); DecoderRow part = ShiftRow(cut);
        Check("shift cut by capture end is labeled incomplete", part != null && part.Text.Contains("[uncertain:") && Warning(cut, "capture"));
        uint[] dataTie = Shift(20, true); DecoderResult normal = Decode(dataTie, Fs); DecoderRow normalRow = ShiftRow(normal);
        if (normalRow == null) throw new InvalidDataException("shift fixture did not decode");
        int sample = (int)Math.Round(normalRow.StartSeconds * Fs); dataTie[sample - 1] ^= 4u;
        DecoderResult dataUncertain = Decode(dataTie, Fs); DecoderRow marked = ShiftRow(dataUncertain);
        Check("coincident TDI/TCK marks the shift unverified", marked != null && marked.Text.Contains("[uncertain:") && Warning(dataUncertain, "edge order"));
        uint[] tmsTie = Shift(20, true); tmsTie[4 + 8 * 2 - 1] ^= 2u; DecoderResult lostTms = Decode(tmsTie, Fs);
        Check("coincident TMS/TCK cannot establish TAP state", ShiftRow(lostTms) == null && Warning(lostTms, "edge order"));
        Console.WriteLine("JTAG INTEGRITY: " + pass + " passed / " + fail + " failed; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
