// Report-provided external-known vectors, plus independent seam/truncation checks.
// These are synthetic signals; no board, Windows or full standards conformance.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static class DigitalExternalProbe
{
    private static int passed, failed;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) passed++; else failed++; }
    private static uint[] Expand(JsonElement v)
    {
        int total = v.GetProperty("total_samples").GetInt32(), at = 0; var words = new uint[total];
        foreach (JsonElement run in v.GetProperty("rle").EnumerateArray())
        {
            uint value = run[0].GetUInt32(); int n = run[1].GetInt32();
            if (n <= 0 || at > total - n) throw new InvalidDataException("invalid RLE");
            for (int i = 0; i < n; i++) words[at++] = value;
        }
        if (at != total) throw new InvalidDataException("RLE length mismatch");
        return words;
    }
    private static int[] Ints(JsonElement a)
    { var n = new List<int>(); foreach (JsonElement x in a.EnumerateArray()) n.Add(x.GetInt32()); return n.ToArray(); }
    private static bool Has(DecoderResult r, string kind, string text)
    { foreach (DecoderRow row in r.Rows) if (row.Kind == kind && row.Text.Contains(text)) return true; return false; }
    private static bool Crosses(DecoderResult r, double fs, int seam)
    {
        foreach (DecoderRow row in r.Rows) if (row.StartSeconds * fs < seam - 1e-7 && row.EndSeconds * fs > seam + 1e-7) return true;
        foreach (DecoderAnnotation a in r.Annotations) if (a.StartSeconds * fs < seam - 1e-7 && a.EndSeconds * fs > seam + 1e-7) return true;
        foreach (DecoderAnnotation a in r.BitAnnotations) if (a.StartSeconds * fs < seam - 1e-7 && a.EndSeconds * fs > seam + 1e-7) return true;
        return false;
    }
    private static void Rtu(JsonElement v)
    {
        JsonElement e = v.GetProperty("expected"); int baud = e.GetProperty("baud").GetInt32();
        int[] data = Ints(e.GetProperty("bytes")), starts = Ints(e.GetProperty("frame_start_samples"));
        uint[] words = Expand(v); double fs = v.GetProperty("sample_rate_hz").GetDouble();
        var cfg = new DecoderConfig(); cfg.MapPin("rx", 0); cfg.SetOption("baud", baud.ToString(CultureInfo.InvariantCulture));
        var d = new ModbusRtuDecoder(); var c = new LogicCapture(words, fs, 1); var r = d.Decode(c, cfg);
        Check("RTU external-known address/function and CRC", r.Error == null && r.Rows.Count == 1
            && Has(r, "rtu", "addr 1") && Has(r, "rtu", "0x03") && Has(r, "rtu", "CRC OK")
            && Modbus.Crc16(data, data.Length - 2) == (data[data.Length - 2] | data[data.Length - 1] << 8),
            "rows=" + r.Rows.Count + " error=" + r.Error);
        bool bits = r.BitAnnotations.Count == data.Length * 10;
        if (bits) for (int i = 0; i < data.Length; i++) for (int k = 0; k < 10; k++)
        {
            var a = r.BitAnnotations[i * 10 + k];
            string label = k == 0 ? "S=0" : (k == 9 ? "STOP1=1" : "b" + (k - 1) + "=" + ((data[i] >> (k - 1)) & 1));
            bits &= a.Label == label && Math.Abs(a.StartSeconds * fs - (starts[i] + k * 10)) < 1e-7
                && Math.Abs(a.EndSeconds * fs - (starts[i] + (k + 1) * 10)) < 1e-7;
        }
        Check("RTU byte bits and UART timing", bits, "bits=" + r.BitAnnotations.Count);
        uint[] corrupt = (uint[])words.Clone(); for (int i = starts[7] + 10; i < starts[7] + 20; i++) corrupt[i] ^= 1;
        var bad = d.Decode(new LogicCapture(corrupt, fs, 1), cfg);
        Check("RTU corrupted CRC is explicit error", Has(bad, "error", "CRC error"));
        int seam = starts[2] + 35; c.SegmentStarts = new[] { seam }; var gap = d.Decode(c, cfg);
        Check("RTU gap neither crosses seam nor claims CRC OK", !Crosses(gap, fs, seam) && !Has(gap, "rtu", "CRC OK") && gap.Warnings.Count > 0);
    }
    private static void LinFrame(JsonElement v)
    {
        JsonElement e = v.GetProperty("expected"); double fs = v.GetProperty("sample_rate_hz").GetDouble();
        var cfg = new DecoderConfig(); cfg.MapPin("rx", 0); cfg.SetOption("baud", e.GetProperty("baud").GetInt32().ToString(CultureInfo.InvariantCulture));
        cfg.SetOption("length", "2"); cfg.SetOption("checksum", "enhanced"); uint[] words = Expand(v);
        var d = new LinDecoder(); var c = new LogicCapture(words, fs, 1); var r = d.Decode(c, cfg);
        Check("LIN external-known PID, enhanced checksum and frame", r.Error == null && r.Rows.Count == 1
            && Has(r, "lin", "id 0x30") && Has(r, "lin", "PID 0xF0") && Has(r, "lin", "enhanced checksum OK")
            && Lin.ProtectedId(0x30) == 0xF0 && Lin.Checksum(true, 0xF0, new[] { 0x11, 0x22 }) == 0xDB,
            "rows=" + r.Rows.Count + " error=" + r.Error);
        Check("LIN bit guides correspond to five UART bytes", r.BitAnnotations.Count == 50, "bits=" + r.BitAnnotations.Count);
        // Flip one checksum data bit using a verified on-wire byte start.
        var u = UartBytes.ExtractForBreakDelimitedProtocol(c, 0, 19200, 8, 1, "none");
        int last = (int)u[u.Count - 1].StartSample; var bad = (uint[])words.Clone();
        for (int i = last + 10; i < last + 20; i++) bad[i] ^= 1;
        var corrupt = d.Decode(new LogicCapture(bad, fs, 1), cfg);
        Check("LIN corrupted checksum is explicit error", Has(corrupt, "error", "checksum error"));
        int seam = 435; c.SegmentStarts = new[] { seam }; var gap = d.Decode(c, cfg);
        Check("LIN gap does not sew a valid frame or bit", !Crosses(gap, fs, seam) && !Has(gap, "lin", "checksum OK") && gap.Warnings.Count > 0);
    }
    private static uint[] TruncatedLastSlot()
    {
        var a = new List<uint>(); for (int i = 0; i < 30; i++) a.Add(1);
        for (int b = 0; b < 7; b++) { for (int i = 0; i < 6; i++) a.Add(0); for (int i = 0; i < 64; i++) a.Add(1); }
        for (int i = 0; i < 6; i++) a.Add(0); a.Add(1); a.Add(1); return a.ToArray();
    }
    private static void OneWireFrame(JsonElement v)
    {
        JsonElement e = v.GetProperty("expected"); var rom = Ints(e.GetProperty("rom"));
        double fs = v.GetProperty("sample_rate_hz").GetDouble(); uint[] words = Expand(v);
        var cfg = new DecoderConfig(); cfg.MapPin("dio", 0); var d = new OneWireDecoder();
        var c = new LogicCapture(words, fs, 1); var r = d.Decode(c, cfg);
        bool good = r.Error == null && r.Rows.Count == 10 && Has(r, "reset", "presence") && r.Rows[1].Text.StartsWith("0x33");
        if (good) for (int i = 0; i < rom.Length; i++) good &= r.Rows[i + 2].Text.StartsWith("0x" + rom[i].ToString("X2"));
        int[] first7 = new int[7]; Array.Copy(rom, first7, 7);
        Check("1-Wire external-known command, ROM and CRC", good && OneWire.RomCrc8(first7) == rom[7], "rows=" + r.Rows.Count + " error=" + r.Error);
        int seam = 1300; c.SegmentStarts = new[] { seam }; var gap = d.Decode(c, cfg);
        Check("1-Wire byte/reset/annotation never crosses a known gap", !Crosses(gap, fs, seam));
        bool byteAfter = false; foreach (var row in gap.Rows) if (row.Kind == "byte" && row.StartSeconds * fs >= seam) byteAfter = true;
        Check("1-Wire alignment is unknown after gap until a reset", !byteAfter && !Has(gap, "byte", "0x33") && gap.Warnings.Count > 0);
        var betweenResetPresence = new LogicCapture(words, fs, 1) { SegmentStarts = new[] { 600 } };
        var unknownPresence = d.Decode(betweenResetPresence, cfg);
        Check("1-Wire presence across a seam is unknown, not joined", !Crosses(unknownPresence, fs, 600)
            && !Has(unknownPresence, "reset", "presence") && Has(unknownPresence, "error", "presence unknown"));
        var duringReset = new LogicCapture(words, fs, 1) { SegmentStarts = new[] { 300 } };
        var resetFragment = d.Decode(duringReset, cfg);
        Check("1-Wire partial reset at seam does not anchor bytes", !Crosses(resetFragment, fs, 300)
            && !Has(resetFragment, "reset", "presence") && !Has(resetFragment, "byte", "0x33"));
        var uniform = new LogicCapture(words, fs, 1) { SegmentLength = 1300 };
        var uniformGap = d.Decode(uniform, cfg);
        Check("1-Wire uniform seam also prevents joined byte", !Crosses(uniformGap, fs, 1300) && !Has(uniformGap, "byte", "0x33") && uniformGap.Warnings.Count > 0);
        var joined = new uint[words.Length * 2]; Array.Copy(words, 0, joined, 0, words.Length); Array.Copy(words, 0, joined, words.Length, words.Length);
        var reanchored = new LogicCapture(joined, fs, 1) { SegmentStarts = new[] { words.Length } };
        var two = d.Decode(reanchored, cfg); int byteCount = 0;
        foreach (var row in two.Rows) if (row.Kind == "byte") byteCount++;
        Check("1-Wire observed reset after gap restores byte alignment", !Crosses(two, fs, words.Length) && byteCount == 18 && two.Rows.Count == 20,
            "rows=" + two.Rows.Count + " bytes=" + byteCount);
        var trunc = d.Decode(new LogicCapture(TruncatedLastSlot(), fs, 1), cfg);
        Check("1-Wire truncated slot cannot invent an eighth bit/byte", !Has(trunc, "byte", "0xFF") && Has(trunc, "error", "incomplete"));
        uint[] resetEnd = new uint[630]; for (int i = 0; i < 100; i++) resetEnd[i] = 1; for (int i = 580; i < resetEnd.Length; i++) resetEnd[i] = 1;
        var noWindow = d.Decode(new LogicCapture(resetEnd, fs, 1), cfg);
        Check("1-Wire incomplete presence window is not a negative presence verdict", !Has(noWindow, "error", "no presence") && Has(noWindow, "error", "presence"));
        var badCfg = new DecoderConfig(); badCfg.MapPin("dio", 0); badCfg.SetOption("slot-us", "NaN");
        Check("1-Wire non-finite slot timing is rejected", d.Decode(new LogicCapture(words, fs, 1), badCfg).Error != null);
        badCfg.SetOption("slot-us", "70"); badCfg.SetOption("reset-us", "Infinity");
        Check("1-Wire non-finite reset timing is rejected", d.Decode(new LogicCapture(words, fs, 1), badCfg).Error != null);
    }
    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("expected vector file"); byte[] bytes = File.ReadAllBytes(args[0]);
        using (var sha = SHA256.Create())
            if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != "f7b9a4fb2d6165ef7db0c9b8f203e154be81480571d7e270f3e526cddcffacb4") throw new InvalidDataException("vector hash mismatch");
        using (var doc = JsonDocument.Parse(bytes)) foreach (var v in doc.RootElement.EnumerateArray())
        {
            string p = v.GetProperty("expected").GetProperty("protocol").GetString();
            if (p == "ModbusRTU") Rtu(v); else if (p == "LIN") LinFrame(v); else if (p == "1-Wire") OneWireFrame(v);
            else throw new InvalidDataException("unexpected protocol " + p);
        }
        Console.WriteLine("DIGITAL EXTERNAL PROBE: " + passed + " passed / " + failed + " failed (synthetic; no board)"); return failed == 0 ? 0 : 1;
    }
}
