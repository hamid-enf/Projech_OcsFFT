// Synthetic ENF packed-RAW wire/session checks against a fresh Transport DLL.
// Independent bit writer; NOT an STM32, Windows or throughput test.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Enf.OcsFFT.Transport;

internal static class Program
{
    static int passed, failed;
    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { passed++; return; }
        failed++; Console.WriteLine("FAIL " + name + " " + detail);
    }
    static readonly MethodInfo Configure = typeof(EnfStreamParser).GetMethod(
        "ConfigurePackedRaw", BindingFlags.Instance | BindingFlags.NonPublic);
    static bool Enable(EnfStreamParser p, byte sid, byte mask, byte bits)
    {
        if (Configure == null) return false;
        Configure.Invoke(p, new object[] { sid, mask, bits });
        return true;
    }
    static byte[] Bits(int bits, int[] codes)
    {
        var bytes = new byte[(codes.Length * bits + 7) / 8];
        for (int n = 0; n < codes.Length; n++)
            for (int b = 0; b < bits; b++)
                if (((codes[n] >> b) & 1) != 0)
                { int bit = n * bits + b; bytes[bit / 8] |= (byte)(1 << (bit % 8)); }
        return bytes;
    }
    static int[] Codes(int bits, int count, int channel, int seed)
    {
        var v = new int[count];
        for (int i = 0; i < count; i++) v[i] = (i * 731 + channel * 193 + seed * 17) & ((1 << bits) - 1);
        return v;
    }
    static byte[] Chunk(int channel, int bits, int[] codes)
    {
        byte[] packed = Bits(bits, codes);
        int len = 4 + packed.Length;
        var chunk = new byte[3 + len];
        chunk[0] = (byte)channel; chunk[1] = (byte)len; chunk[2] = (byte)(len >> 8);
        chunk[3] = 1; chunk[4] = (byte)bits;
        chunk[5] = (byte)codes.Length; chunk[6] = (byte)(codes.Length >> 8);
        Buffer.BlockCopy(packed, 0, chunk, 7, packed.Length);
        return chunk;
    }
    static byte[] Packet(byte sid, uint seq, int fmt, params byte[][] chunks)
    {
        var p = new List<byte> { 0x45, 0x4e, 0x46, 0x53, 1, sid, (byte)(fmt << 1), 0,
            (byte)seq, (byte)(seq >> 8), (byte)(seq >> 16), (byte)(seq >> 24) };
        foreach (var ch in chunks) p.AddRange(ch);
        return p.ToArray();
    }
    static byte[][] Chunks(int bits, int mask, int count, int seed)
    {
        var list = new List<byte[]>();
        for (int ch = 0; ch < 3; ch++) if ((mask & (1 << ch)) != 0)
            list.Add(Chunk(ch, bits, Codes(bits, count, ch, seed)));
        return list.ToArray();
    }
    static int SampleCount(EnfDatagramInfo info)
    {
        var field = typeof(EnfDatagramInfo).GetField("PackedSampleCount");
        return field == null || info == null ? -1 : (int)field.GetValue(info);
    }
    static bool SamplesEqual(EnfStreamParser p, byte sid, int bits, int mask, int count, int seed)
    {
        Dictionary<byte, List<short>> channels;
        if (!p.Samples.TryGetValue(sid, out channels)) return false;
        for (byte ch = 0; ch < 3; ch++) if ((mask & (1 << ch)) != 0)
        {
            List<short> v;
            if (!channels.TryGetValue(ch, out v) || v.Count != count) return false;
            var codes = Codes(bits, count, ch, seed);
            for (int i = 0; i < count; i++)
                if (v[i] != (short)((codes[i] << (16 - bits)) - 32768)) return false;
        }
        return channels.Count == Popcount(mask);
    }
    static int Popcount(int x) { int n = 0; for (; x != 0; x >>= 1) n += x & 1; return n; }
    static byte[] Mutate(byte[] src, int offset, byte value)
    { var b = (byte[])src.Clone(); b[offset] = value; return b; }
    static void Malformed(EnfStreamParser p, byte[] bad, string name)
    {
        int d = p.DataDatagrams, g = p.Garbage, m = p.MalformedDatagrams;
        long samples = p.TotalSamples(9); int controls = p.CtlResponses.Count;
        var last = p.LastAccepted;
        bool accepted = p.Feed(bad);
        Check(name, !accepted && p.DataDatagrams == d && p.TotalSamples(9) == samples
            && p.CtlResponses.Count == controls && object.ReferenceEquals(last, p.LastAccepted)
            && p.Garbage == g + 1 && p.MalformedDatagrams == m + 1);
    }
    static void Main(string[] args)
    {
        byte[] small = Packet(9, 0, 7, Chunk(0, 10, Codes(10, 3, 0, 0)));
        var unarmed = new EnfStreamParser();
        Check("packed denied without session", !unarmed.Feed(small) && unarmed.TotalSamples(9) == 0);
        var bounds = new EnfStreamParser();
        byte[] truncated = { 0x45, 0x4e, 0x46, 0x53, 1, 1, 1, 0, 0, 0, 0, 0 };
        bool boundsRejected = false;
        try { boundsRejected = !bounds.Feed(truncated, 20); } catch (Exception) { }
        Check("received length beyond buffer rejected without exception", boundsRejected);
        Check("null and negative length rejected", !bounds.Feed(null, 12) && !bounds.Feed(truncated, -1));
        Check("packed session entry exists", Configure != null);
        if (Configure == null) { Finish(); return; }
        foreach (int bits in new[] { 10, 12, 14 })
        foreach (int mask in new[] { 1, 2, 3, 4, 5, 6, 7 })
        foreach (int count in new[] { 1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 31, 99, 201 })
        {
            var p = new EnfStreamParser();
            Enable(p, 9, (byte)mask, (byte)bits);
            var b = Packet(9, 0, 7, Chunks(bits, mask, count, 12));
            bool accepted = p.Feed(b);
            Check("independent wire vector", accepted && SampleCount(p.LastAccepted) == count
                && SamplesEqual(p, 9, bits, mask, count, 12), bits + "/" + mask + "/" + count);
        }
        {
            var p = new EnfStreamParser(); Enable(p, 9, 3, 10);
            byte[][] chunks = Chunks(10, 3, 3, 1);
            byte[] valid = Packet(9, 0, 7, chunks);
            Check("first valid", p.Feed(valid));
            Check("duplicate rejected", !p.Feed(valid) && p.DuplicateDatagrams == 1);
            byte[] a = chunks[0], b = chunks[1];
            byte[] control = { 0xfd, 3, 0, 0x81, 0x77, 0 };
            Malformed(p, Packet(9, 1, 7, control, Mutate(a, 3, 2), b), "bad version atomic with control");
            Malformed(p, Packet(9, 1, 7, Chunks(12, 3, 3, 1)), "width mismatch");
            Malformed(p, Packet(9, 1, 7, a, Mutate(b, 5, 0)), "invalid count");
            byte[] emptyA = { 0, 4, 0, 1, 10, 0, 0 };
            byte[] emptyB = { 1, 4, 0, 1, 10, 0, 0 };
            Malformed(p, Packet(9, 1, 7, emptyA, emptyB), "zero samples");
            Malformed(p, Packet(9, 1, 7, a, Chunk(1, 16, Codes(16, 3, 1, 1))), "inconsistent escape width");
            byte[] pad = (byte[])b.Clone(); pad[pad.Length - 1] |= 0x80;
            Malformed(p, Packet(9, 1, 7, a, pad), "nonzero padding");
            Malformed(p, Packet(9, 1, 7, a), "missing channel");
            Malformed(p, Packet(9, 1, 7, a, a, b), "duplicate channel");
            Malformed(p, Packet(9, 1, 7, a, b, Chunk(2, 10, Codes(10, 3, 2, 1))), "unexpected channel");
            Malformed(p, Packet(9, 1, 7, a, Chunk(1, 10, Codes(10, 2, 1, 1))), "unequal channel counts");
            byte[] shortChunk = new byte[a.Length - 1]; Buffer.BlockCopy(a, 0, shortChunk, 0, shortChunk.Length);
            Malformed(p, Packet(9, 1, 7, shortChunk), "truncated payload");
            Malformed(p, Packet(9, 1, 0, new byte[] { 0, 2, 0, 1, 0 }), "legacy data during packed session");
            var wrongSid = Packet(8, 1, 7, chunks);
            Check("packed SID must match negotiated session", !p.Feed(wrongSid));
            byte[] next = Packet(9, 2, 7, Chunks(10, 3, 1, 2));
            Check("rejection does not advance sequence; one gap", p.Feed(next) && p.DseqGaps == 1
                && p.LastAccepted.HoleBeforeData == 1 && SampleCount(p.LastAccepted) == 1);
            p.Reset();
            Check("reset removes permission", !p.Feed(valid));
        }
        {
            // An unaligned source must retain every original I16 bit via
            // the explicit 16-bit offset-binary escape, never be rounded.
            var p = new EnfStreamParser(); Enable(p, 9, 3, 10);
            Check("lossless 16-bit escape", p.Feed(Packet(9, 0, 7, Chunks(16, 3, 17, 4)))
                && SampleCount(p.LastAccepted) == 17 && SamplesEqual(p, 9, 16, 3, 17, 4));
        }
        {
            // Legacy framing remains untouched for unnegotiated sessions.
            var p = new EnfStreamParser();
            byte[] legacy = Packet(3, 0, 0, new byte[] { 0, 4, 0, 0, 0x80, 0xff, 0x7f });
            Check("legacy I16 control", p.Feed(legacy) && p.Samples[3][0][0] == short.MinValue
                && p.Samples[3][0][1] == short.MaxValue);
        }
        if (args.Length == 1) CheckFirmwareFixture(args[0]);
        else Check("fixture arguments", args.Length == 0);
        Finish();
    }
    static void CheckFirmwareFixture(string path)
    {
        using (var reader = new BinaryReader(File.OpenRead(path)))
        {
            Check("C fixture magic", new string(reader.ReadChars(4)) == "EWF1");
            uint sessions = reader.ReadUInt32();
            Check("C fixture sessions", sessions == 36);
            for (int session = 0; session < sessions; session++)
            {
                byte bits = reader.ReadByte(), mask = reader.ReadByte(), unalignedCh = reader.ReadByte();
                uint unalignedAt = reader.ReadUInt32(), total = reader.ReadUInt32();
                int packets = reader.ReadUInt16();
                var parser = new EnfStreamParser(); Enable(parser, 9, mask, bits);
                int cursor = 0; bool valid = true, sawEscape = false;
                for (int packet = 0; packet < packets; packet++)
                {
                    int length = reader.ReadUInt16();
                    byte[] data = reader.ReadBytes(length);
                    if (data.Length != length || length < 27 || length > 1472 || !parser.Feed(data))
                    { valid = false; continue; }
                    int count = SampleCount(parser.LastAccepted);
                    if (count <= 0 || parser.LastAccepted.Dseq != (uint)packet
                        || !parser.LastAccepted.TimestampPresent
                        || parser.LastAccepted.TimestampUs != (ulong)(2000000 + cursor)) valid = false;
                    int wireBits = data[24];
                    bool shouldEscape = unalignedCh != 255 && unalignedAt >= cursor && unalignedAt < cursor + count;
                    if (wireBits == 16) sawEscape = true;
                    if (wireBits != (shouldEscape ? 16 : bits)) valid = false;
                    cursor += count;
                }
                if (cursor != (int)total || parser.DataDatagrams != packets || parser.DseqGaps != 0
                    || sawEscape != (unalignedCh != 255)) valid = false;
                Dictionary<byte, List<short>> byChannel;
                if (!parser.Samples.TryGetValue(9, out byChannel) || byChannel.Count != Popcount(mask)) valid = false;
                else for (byte ch = 0; ch < 3; ch++) if ((mask & (1 << ch)) != 0)
                {
                    List<short> values;
                    if (!byChannel.TryGetValue(ch, out values) || values.Count != total) { valid = false; continue; }
                    int[] codes = Codes(bits, (int)total, ch, 12);
                    for (int i = 0; i < values.Count; i++)
                    {
                        short expected = (short)((codes[i] << (16 - bits)) - 32768);
                        if (ch == unalignedCh && i == unalignedAt) expected = (short)((ushort)expected | 1);
                        if (values[i] != expected) { valid = false; break; }
                    }
                }
                Check("real C sender to Transport parser", valid,
                    bits + "/" + mask + "/" + total + " packets=" + packets + " cursor=" + cursor);
            }
            Check("C fixture consumed exactly", reader.BaseStream.Position == reader.BaseStream.Length);
        }
    }
    static void Finish()
    {
        Console.WriteLine("Packed ENF wire parser synthetic: " + passed + " passed, " + failed + " failed");
        if (failed != 0) Environment.ExitCode = 1;
    }
}
