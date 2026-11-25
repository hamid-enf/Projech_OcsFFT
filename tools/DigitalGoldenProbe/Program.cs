// Four report-provided synthetic digital vectors through the ACTUAL C# decoders.
// The vectors are internal-roundtrip, not an external standards or board oracle.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static class DigitalGoldenProbe
{
    private static int passed, failed;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) passed++; else failed++; }
    private static bool At(double seconds, double rate, double index)
    { return Math.Abs(seconds * rate - index) < 1e-7; }
    private static int[] Ints(JsonElement array)
    { var a = new List<int>(); foreach (JsonElement x in array.EnumerateArray()) a.Add(x.GetInt32()); return a.ToArray(); }
    private static uint[] Expand(JsonElement vector)
    {
        int n = vector.GetProperty("total_samples").GetInt32(), at = 0;
        var samples = new uint[n];
        foreach (JsonElement run in vector.GetProperty("rle").EnumerateArray())
        {
            uint value = run[0].GetUInt32(); int count = run[1].GetInt32();
            if (count <= 0 || at > n - count) throw new InvalidDataException("invalid vector run");
            for (int i = 0; i < count; i++) samples[at++] = value;
        }
        if (at != n) throw new InvalidDataException("RLE length mismatch");
        return samples;
    }
    private static bool NoCrossing(DecoderResult r, double fs, int seam)
    {
        foreach (DecoderRow row in r.Rows)
            if (row.StartSeconds * fs < seam - 1e-7 && row.EndSeconds * fs > seam + 1e-7) return false;
        foreach (DecoderAnnotation cell in r.BitAnnotations)
            if (cell.StartSeconds * fs < seam - 1e-7 && cell.EndSeconds * fs > seam + 1e-7) return false;
        return true;
    }
    private static void Uart(JsonElement vector)
    {
        string name = vector.GetProperty("name").GetString(); JsonElement e = vector.GetProperty("expected");
        int baud = e.GetProperty("baud").GetInt32(); string parity = e.GetProperty("parity").GetString();
        double fs = vector.GetProperty("sample_rate_hz").GetDouble(); int spb = (int)(fs / baud);
        int[] bytes = Ints(e.GetProperty("bytes")), starts = Ints(e.GetProperty("frame_start_samples"));
        var words = Expand(vector); var config = new DecoderConfig(); config.MapPin("rx", 0);
        config.SetOption("baud", baud.ToString(CultureInfo.InvariantCulture));
        config.SetOption("data-bits", "8"); config.SetOption("parity", parity); config.SetOption("stop-bits", "1");
        var capture = new LogicCapture(words, fs, 1); var decoder = new UartDecoder();
        DecoderResult result = decoder.Decode(capture, config);
        bool rows = result.Error == null && result.Rows.Count == bytes.Length && starts.Length == bytes.Length;
        int bitsPerFrame = parity == "none" ? 10 : 11;
        if (rows) for (int i = 0; i < bytes.Length; i++)
            rows &= result.Rows[i].Kind == "uart-rx" && result.Rows[i].Text.StartsWith("0x" + bytes[i].ToString("X2"), StringComparison.Ordinal)
                && !result.Rows[i].Text.Contains("error") && At(result.Rows[i].StartSeconds, fs, starts[i])
                && At(result.Rows[i].EndSeconds, fs, starts[i] + bitsPerFrame * spb);
        Check(name + ": every byte and frame boundary matches supplied vector", rows,
            "rows=" + result.Rows.Count + " error=" + result.Error);
        bool cells = result.BitAnnotations.Count == bytes.Length * bitsPerFrame;
        if (cells) for (int i = 0; i < bytes.Length; i++)
        {
            int ones = 0; for (int k = 0; k < 8; k++) ones += (bytes[i] >> k) & 1;
            for (int bit = 0; bit < bitsPerFrame; bit++)
            {
                string label = bit == 0 ? "S=0" : (bit <= 8 ? "b" + (bit - 1) + "=" + ((bytes[i] >> (bit - 1)) & 1)
                    : (parity != "none" && bit == 9 ? "P=" + (ones & 1) : "STOP1=1"));
                DecoderAnnotation a = result.BitAnnotations[i * bitsPerFrame + bit];
                cells &= a.Label == label && a.Lane == 0 && a.Track == 1
                    && At(a.StartSeconds, fs, starts[i] + bit * spb)
                    && At(a.EndSeconds, fs, starts[i] + (bit + 1) * spb);
            }
        }
        Check(name + ": protocol-derived bit labels and boundaries match", cells, "cells=" + result.BitAnnotations.Count);
        var gap = new LogicCapture((uint[])words.Clone(), fs, 1) { SegmentStarts = new[] { starts[0] + 3 * spb } };
        DecoderResult segmented = decoder.Decode(gap, config);
        bool fabricatedFirst = false;
        foreach (DecoderRow row in segmented.Rows) if (At(row.StartSeconds, fs, starts[0])) fabricatedFirst = true;
        Check(name + ": known gap does not create a cross-gap byte or bit", !fabricatedFirst && NoCrossing(segmented, fs, gap.SegmentStarts[0])
            && segmented.Warnings.Count > 0);
        if (parity == "even")
        {
            uint[] bad = (uint[])words.Clone();
            for (int i = starts[0] + 9 * spb; i < starts[0] + 10 * spb; i++) bad[i] ^= 1u;
            DecoderResult corrupt = decoder.Decode(new LogicCapture(bad, fs, 1), config);
            Check(name + ": corrupted parity is explicitly marked", corrupt.Rows.Count > 0 && corrupt.Rows[0].Text.Contains("parity error"));
        }
    }
    private static uint[] StretchI2c(uint[] input)
    {
        // Preserve every observed transition and level but alter run lengths
        // independently; the true clock edges are no longer evenly spaced.
        var output = new List<uint>(); int at = 0, run = 0;
        while (at < input.Length)
        {
            uint word = input[at]; int end = at + 1;
            while (end < input.Length && input[end] == word) end++;
            int extra = (run * 7 + 3) % 11;
            for (int i = 0; i < end - at + extra; i++) output.Add(word);
            at = end; run++;
        }
        return output.ToArray();
    }
    private static void I2c(JsonElement vector, bool stretch)
    {
        string name = vector.GetProperty("name").GetString() + (stretch ? "_nonuniform_clock" : ""); JsonElement e = vector.GetProperty("expected");
        double fs = vector.GetProperty("sample_rate_hz").GetDouble();
        int addr = e.GetProperty("address7").GetInt32(), read = e.GetProperty("rw").GetString() == "R" ? 1 : 0;
        int[] payload = Ints(e.GetProperty("data")); int[] bytes = new int[payload.Length + 1]; bytes[0] = (addr << 1) | read;
        Array.Copy(payload, 0, bytes, 1, payload.Length);
        bool nackLast = e.GetProperty("nack_last").GetBoolean();
        uint[] words = Expand(vector); if (stretch) words = StretchI2c(words);
        var cap = new LogicCapture(words, fs, 2);
        var cfg = new DecoderConfig(); cfg.MapPin("scl", 0); cfg.MapPin("sda", 1);
        var decoder = new I2cDecoder(); DecoderResult r = decoder.Decode(cap, cfg);
        var rises = new List<int>();
        for (int i = 1; i < words.Length; i++) if ((words[i - 1] & 1u) == 0 && (words[i] & 1u) != 0) rises.Add(i);
        var byteRows = new List<DecoderRow>(); int starts = 0, stops = 0;
        foreach (DecoderRow row in r.Rows)
        {
            if (row.Kind == "i2c-start") starts++;
            if (row.Kind == "i2c-stop") stops++;
            if (row.Kind == "i2c-addr" || row.Kind == "i2c-data") byteRows.Add(row);
        }
        bool rows = r.Error == null && starts == 1 && stops == 1 && byteRows.Count == bytes.Length && rises.Count >= bytes.Length * 9;
        if (rows) for (int i = 0; i < bytes.Length; i++)
        {
            bool ack = !(nackLast && i == bytes.Length - 1);
            string prefix = i == 0 ? "0x" + addr.ToString("X2") + (read == 1 ? " R" : " W") : "0x" + bytes[i].ToString("X2");
            rows &= byteRows[i].Text.StartsWith(prefix, StringComparison.Ordinal) && byteRows[i].Text.Contains(ack ? "· ACK" : "· NACK")
                && At(byteRows[i].StartSeconds, fs, rises[9 * i]) && At(byteRows[i].EndSeconds, fs, rises[9 * i + 8] + 1);
        }
        Check(name + ": address, direction, bytes, ACK and observed byte spans match", rows,
            "byte rows=" + byteRows.Count + " starts=" + starts + " stops=" + stops + " error=" + r.Error);
        bool cells = r.BitAnnotations.Count == bytes.Length * 9 && rises.Count >= bytes.Length * 9;
        if (cells) for (int i = 0; i < bytes.Length; i++)
        {
            for (int bit = 0; bit < 9; bit++)
            {
                bool ack = !(nackLast && i == bytes.Length - 1);
                string label = bit < 8 ? "b" + (7 - bit) + "=" + ((bytes[i] >> (7 - bit)) & 1) : (ack ? "ACK=0" : "NACK=1");
                int start = rises[9 * i + bit], end;
                if (bit < 8) end = rises[9 * i + bit + 1];
                else { end = start + 1; while (end < words.Length && (words[end] & 1u) != 0) end++; }
                DecoderAnnotation a = r.BitAnnotations[9 * i + bit];
                cells &= a.Label == label && a.Lane == 1 && a.Track == 1
                    && At(a.StartSeconds, fs, start) && At(a.EndSeconds, fs, end);
            }
        }
        Check(name + ": data/ACK guides use observed clock edges rather than guessed span divisions", cells,
            "cells=" + r.BitAnnotations.Count + " rises=" + rises.Count);
        int seam = rises[3] + 1;
        cap.SegmentStarts = new[] { seam }; DecoderResult gap = decoder.Decode(cap, cfg);
        bool addressInvented = false;
        foreach (DecoderRow row in gap.Rows) if (row.Kind == "i2c-addr" && At(row.StartSeconds, fs, rises[0])) addressInvented = true;
        Check(name + ": known gap does not sew the partial address or guides", !addressInvented
            && NoCrossing(gap, fs, seam) && gap.Warnings.Count > 0);
    }
    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Pass the checked-in vector JSON path.");
        byte[] bytes = File.ReadAllBytes(args[0]);
        using (var sha = SHA256.Create())
        {
            string digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (digest != "f07754bfaf2cbec7f15c431517e60fdbfe0cf7af3145a94fea7aacc2075b8cca")
                throw new InvalidDataException("The four-vector report subset checksum changed: " + digest);
        }
        using (JsonDocument doc = JsonDocument.Parse(bytes))
        {
            int count = 0;
            foreach (JsonElement v in doc.RootElement.EnumerateArray())
            {
                string protocol = v.GetProperty("expected").GetProperty("protocol").GetString();
                if (protocol == "UART") Uart(v); else if (protocol == "I2C") { I2c(v, false); I2c(v, true); }
                else throw new InvalidDataException("unexpected vector protocol " + protocol);
                count++;
            }
            Check("exactly four selected report vectors executed", count == 4);
        }
        Console.WriteLine("DIGITAL GOLDEN PROBE: " + passed + " passed / " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
