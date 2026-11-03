// Product EnfDevice + real portable-C-produced datagrams + synthetic command
// board. Assertions cover host grid arithmetic and SUM display values only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

internal sealed class Scenario
{
    public byte Mode, Bits, Mask;
    public ushort K;
    public readonly List<byte[]> Packets = new List<byte[]>();
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " " + detail);
        if (ok) pass++; else fail++;
    }
    private static List<Scenario> Read(string path)
    {
        var result = new List<Scenario>();
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            if (new string(r.ReadChars(4)) != "ETA1") throw new Exception("bad fixture magic");
            int count = r.ReadByte();
            for (int i = 0; i < count; i++)
            {
                var s = new Scenario { Mode = r.ReadByte(), Bits = r.ReadByte(), Mask = r.ReadByte(), K = r.ReadUInt16() };
                int packets = r.ReadByte();
                for (int p = 0; p < packets; p++)
                {
                    int n = r.ReadUInt16(); byte[] b = r.ReadBytes(n);
                    if (b.Length != n) throw new Exception("truncated fixture");
                    s.Packets.Add(b);
                }
                result.Add(s);
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new Exception("extra fixture bytes");
        }
        return result;
    }
    private static AcquisitionRequest Request(Scenario s)
    {
        var r = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = s.Bits };
        for (int ch = 0; ch < 3; ch++) if ((s.Mask & (1 << ch)) != 0)
            r.Channels.Add(new ChannelRequest { ChannelId = "CH" + (ch + 1) });
        return r;
    }
    private static byte[] WithoutTime(byte[] original, uint sequence)
    {
        if ((original[6] & 1) == 0 || original.Length < 20) throw new Exception("expected firmware timestamp");
        var b = new byte[original.Length - 8];
        Buffer.BlockCopy(original, 0, b, 0, 12);
        b[6] &= 0xfe;
        b[8] = (byte)sequence; b[9] = (byte)(sequence >> 8);
        b[10] = (byte)(sequence >> 16); b[11] = (byte)(sequence >> 24);
        Buffer.BlockCopy(original, 20, b, 12, b.Length - 12);
        return b;
    }
    private static void Run(Scenario s, bool withTime)
    {
        var board = new HandshakeBoard();
        var frames = new List<DeviceFrame>();
        string id = "mode=" + s.Mode + " bits=" + s.Bits + " mask=" + s.Mask + " K=" + s.K
            + (withTime ? " timestamp" : " dseq fallback");
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(s), s.Mode, s.K);
            Check("ADC8 aggregate scale is explicitly unverified",
                dev.Aggregate8ScalingUnverified == (s.Bits == 8 && s.Mode != EnfProtocol.TmRaw), id);
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start();
            for (int p = 0; p < s.Packets.Count; p++)
                board.EmitRaw(withTime ? s.Packets[p] : WithoutTime(s.Packets[p], (uint)(p == 2 ? 3 : p)));
            int mult = s.Mode == EnfProtocol.TmMinmax ? 2 : 1;
            bool axis = frames.Count == 3 && frames[0].FirstSampleIndex == 0
                && frames[1].FirstSampleIndex == 3 * mult && frames[2].FirstSampleIndex == 9 * mult
                && dev.WireGapSamples == 3 * mult;
            int channelCount = 0;
            for (int ch = 0; ch < 3; ch++) if ((s.Mask & (1 << ch)) != 0) channelCount++;
            double expectedRate = 1000000.0 * mult / s.K;
            foreach (var frame in frames)
            {
                axis &= frame.Channels.Count == channelCount && Math.Abs(frame.SampleRateHz - expectedRate) < 1e-8;
                foreach (var channel in frame.Channels) axis &= channel.Analog.Length == 3 * mult;
            }
            string actual = " frames=" + frames.Count + " gap=" + dev.WireGapSamples;
            foreach (var f in frames) actual += " " + f.FirstSampleIndex;
            Check("axis keeps contiguous packets and represents one missing packet", axis, id + actual);
            bool estimation = frames.Count == 3 && frames[0].SampleIndexEstimated == !withTime
                && frames[1].SampleIndexEstimated == !withTime && frames[2].SampleIndexEstimated == !withTime
                && dev.WireAxisEstimated == !withTime;
            Check("dseq-only gap marks the axis estimate without deleting samples", estimation, id);
            if ((s.Mode == EnfProtocol.TmRaw || s.Mode == EnfProtocol.TmSkip) && withTime && frames.Count == 3)
            {
                bool values = true;
                for (int p = 0; p < 3; p++)
                {
                    int first = (p == 0 ? 0 : p == 1 ? 3 : 9) * s.K;
                    int channelIndex = 0;
                    for (int ch = 0; ch < 3; ch++) if ((s.Mask & (1 << ch)) != 0)
                    {
                        var actualChannel = frames[p].Channels[channelIndex++];
                        for (int i = 0; i < 3; i++)
                        {
                            int source = ((first + i * s.K) * 3 + ch * 7) % 100 - 50;
                            int code = s.Mode == EnfProtocol.TmRaw && s.Bits == 8 ? source * 256 : source;
                            double expected = (code + 32768.0) / 65535.0 * 3.3;
                            values &= Math.Abs(actualChannel.Analog[i] - expected) < 1e-12;
                        }
                    }
                }
                Check("RAW or SKIP values follow the current legacy code interpretation", values, id);
            }
            if (s.Mode == EnfProtocol.TmSum && withTime && frames.Count == 3)
            {
                bool precise = true;
                int lastSum = 0;
                for (int p = 0; p < 3; p++)
                {
                    int first = (p == 0 ? 0 : p == 1 ? 3 : 9) * s.K;
                    int channelIndex = 0;
                    for (int ch = 0; ch < 3; ch++) if ((s.Mask & (1 << ch)) != 0)
                    {
                        var actualChannel = frames[p].Channels[channelIndex++];
                        for (int i = 0; i < 3; i++)
                        {
                            int sum = 0;
                            for (int j = 0; j < s.K; j++)
                                sum += ((first + i * s.K + j) * 3 + ch * 7) % 100 - 50;
                            double expected = (sum / (double)s.K + 32768.0) / 65535.0 * 3.3;
                            precise &= Math.Abs(actualChannel.Analog[i] - expected) < 1e-12;
                            if (ch == 0 && p == 2 && i == 2) lastSum = sum;
                        }
                    }
                }
                Check("SUM retains fractional code mean and original integer sum", precise && dev.LastSumWindow == lastSum,
                    id + " last=" + dev.LastSumWindow + " expected=" + lastSum);
            }
            dev.Stop();
        }
    }
    private static byte[] WithSequence(byte[] packet, uint seq)
    {
        var b = (byte[])packet.Clone();
        for (int i = 0; i < 4; i++) b[8 + i] = (byte)(seq >> (8 * i));
        return b;
    }
    private static byte[] WithTime(byte[] packet, ulong time, uint seq)
    {
        var b = WithSequence(packet, seq);
        if ((b[6] & 1) == 0 || b.Length < 20) throw new Exception("timestamp fixture missing");
        for (int i = 0; i < 8; i++) b[12 + i] = (byte)(time >> (8 * i));
        return b;
    }
    private static void HalfRange(Scenario raw)
    {
        var parser = new EnfStreamParser();
        bool first = parser.Feed(raw.Packets[0]);
        bool ambiguous = parser.Feed(WithSequence(raw.Packets[1], 0x80000000u));
        bool reason = parser.LastRejectedAmbiguous;
        bool next = parser.Feed(raw.Packets[1]);
        Check("half-range dseq rejects whole without moving the ledger", first && !ambiguous && next
            && reason && !parser.LastRejectedAmbiguous && parser.AmbiguousSequenceDatagrams == 1 && parser.DseqGaps == 0
            && parser.OutOfOrderDatagrams == 0 && parser.DuplicateDatagrams == 0
            && parser.LastAccepted.Dseq == 1, "actual parser with C-produced packets");
        parser.AmbiguousSequenceDatagrams = int.MaxValue;
        bool saturated = !parser.Feed(WithSequence(raw.Packets[2], 0x80000001u))
            && parser.AmbiguousSequenceCountSaturated && parser.AmbiguousSequenceDatagrams == int.MaxValue
            && parser.LastRejectedAmbiguous;
        bool again = !parser.Feed(WithSequence(raw.Packets[2], 0x80000001u)) && parser.LastRejectedAmbiguous;
        parser.Reset();
        Check("half-range counter saturates and resets explicitly", saturated && again && parser.AmbiguousSequenceDatagrams == 0
            && !parser.AmbiguousSequenceCountSaturated && !parser.LastRejectedAmbiguous, "never wraps negative");
        var board = new HandshakeBoard(); var frames = new List<DeviceFrame>(); var lines = new List<string>();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.WireLine += delegate(string line) { lines.Add(line); };
            dev.Open(); dev.Configure(Request(raw));
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); board.EmitRaw(raw.Packets[0]);
            board.EmitRaw(WithSequence(raw.Packets[1], 0x80000000u));
            int afterAmbiguous = frames.Count;
            board.EmitRaw(raw.Packets[1]);
            bool named = lines.Exists(x => x.Contains("dseq is exactly half-range") && x.Contains("ordering unknown"));
            Check("device names ambiguous sequence and does not emit the rejected packet", afterAmbiguous == 1
                && frames.Count == 2 && frames[1].FirstSampleIndex == 3 && frames[1].SampleIndexEstimated
                && dev.WireAxisEstimated && dev.AmbiguousSequenceDatagrams == 1
                && !dev.AmbiguousSequenceCountSaturated && named, "synthetic command plane");
            dev.Stop();
        }
    }
    private static byte[] Stats(uint seq)
    {
        byte[] h = EnfProtocol.StreamHeader(1, 0, seq);
        byte[] c = EnfProtocol.Chunk(EnfProtocol.ChStats, new byte[16]);
        byte[] result = new byte[h.Length + c.Length];
        Buffer.BlockCopy(h, 0, result, 0, h.Length);
        Buffer.BlockCopy(c, 0, result, h.Length, c.Length);
        return result;
    }
    private static void MissingCounts(Scenario raw)
    {
        var p = new EnfStreamParser();
        bool ok = p.Feed(raw.Packets[0]) && p.Feed(Stats(0x7fffffffu)) && p.Feed(Stats(0xfffffffeu))
            && p.Feed(WithoutTime(raw.Packets[1], 0xffffffffu));
        bool first = ok && p.DseqGaps == int.MaxValue && p.DseqGapsSaturated
            && p.LastAccepted.HoleBeforeData == int.MaxValue && p.LastAccepted.HoleBeforeDataSaturated;
        bool next = p.Feed(WithoutTime(raw.Packets[2], 0u)) && p.LastAccepted.HoleBeforeData == 0
            && !p.LastAccepted.HoleBeforeDataSaturated && p.DseqGapsSaturated;
        p.Reset();
        Check("large dseq holes saturate and label both counters", first && next && p.DseqGaps == 0
            && !p.DseqGapsSaturated, "actual parser; no negative wrap, pending resets on data");

        p = new EnfStreamParser();
        bool exact = p.Feed(raw.Packets[0]) && p.Feed(Stats(0x7fffffffu)) && p.Feed(Stats(0x80000001u))
            && p.Feed(WithoutTime(raw.Packets[1], 0x80000002u));
        exact &= p.DseqGaps == int.MaxValue && !p.DseqGapsSaturated
            && p.LastAccepted.HoleBeforeData == int.MaxValue && !p.LastAccepted.HoleBeforeDataSaturated;
        bool after = p.Feed(Stats(0x80000004u)) && p.Feed(WithoutTime(raw.Packets[2], 0x80000005u));
        after &= p.DseqGapsSaturated && p.LastAccepted.HoleBeforeData == 1 && !p.LastAccepted.HoleBeforeDataSaturated;
        Check("exact max remains exact and later saturation does not taint a fresh pending hole", exact && after,
            "per-SID pending and global total have distinct saturation state");

        var initialBoard = new HandshakeBoard(); var initialFrames = new List<DeviceFrame>();
        using (var initial = new EnfDevice(initialBoard, initialBoard, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            initial.Open(); initial.Configure(Request(raw));
            initial.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { initialFrames.Add(e.Frame); };
            initial.Start(); initialBoard.EmitRaw(Stats(0)); initialBoard.EmitRaw(Stats(2));
            initialBoard.EmitRaw(WithSequence(raw.Packets[0], 3));
            Check("initial dseq fallback marks the first data index as an estimate",
                initialFrames.Count == 1 && initialFrames[0].FirstSampleIndex == 3
                && initialFrames[0].SampleIndexEstimated && initial.WireAxisEstimated,
                "synthetic stats gap before first timestamped data");
            initial.Stop();
        }

        var b = new HandshakeBoard(); var frames = new List<DeviceFrame>(); var lines = new List<string>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.WireLine += delegate(string line) { lines.Add(line); };
            dev.Open(); dev.Configure(Request(raw));
            using (var tap = new DeviceStreamSource(dev, "CH1", 1000000, 64))
            {
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); b.EmitRaw(WithoutTime(raw.Packets[0], 0));
                b.EmitRaw(Stats(0x7fffffffu)); b.EmitRaw(Stats(0xfffffffeu));
                b.EmitRaw(WithoutTime(raw.Packets[1], 0xffffffffu));
                b.EmitRaw(WithoutTime(raw.Packets[2], 0u));
                bool named = lines.Exists(x => x.Contains("missing-datagram count saturated") && x.Contains("exact gap unknown"));
                bool displayed = frames.Count == 3 && frames[0].SampleIndexEstimated && frames[1].SampleIndexEstimated
                    && frames[2].SampleIndexEstimated && frames[1].FirstSampleIndex == 3L + 3L * int.MaxValue
                    && dev.DseqGaps == int.MaxValue && dev.DseqGapsSaturated && dev.WireAxisEstimated && named;
                bool preserved = tap.EstimatedIndexFrames == 3 && tap.IndexIntegrityAnomaly
                    && tap.Generate(64).Length == 9 && tap.InvalidIndexFrames == 0;
                tap.Reset();
                Check("saturated fallback marks later indices and preserves delivered samples", displayed && preserved
                    && tap.EstimatedIndexFrames == 3 && tap.IndexIntegrityAnomaly,
                    "synthetic board and CH1 tap; sample loss not inferred");
                dev.Stop();
            }
        }
    }
    private static void TimestampCases(Scenario raw, Scenario skip)
    {
        var b = new HandshakeBoard(); var frames = new List<DeviceFrame>(); var lines = new List<string>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.WireLine += delegate(string line) { lines.Add(line); };
            dev.Open(); dev.Configure(Request(raw));
            using (var tap = new DeviceStreamSource(dev, "CH1", 1000000, 64))
            {
                dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); b.EmitRaw(raw.Packets[0]); b.EmitRaw(WithTime(raw.Packets[1], ulong.MaxValue, 1));
                b.EmitRaw(WithTime(raw.Packets[2], 1000006u, 2));
                bool named = lines.Exists(x => x.Contains("timestamp missing, inconsistent or unrepresentable")
                    && x.Contains("exact gap unknown"));
                Check("unrepresentable timestamp is untrusted without discarding samples", frames.Count == 3
                    && !frames[0].SampleIndexEstimated && frames[1].SampleIndexEstimated && frames[2].SampleIndexEstimated
                    && frames[1].FirstSampleIndex == 3 && frames[2].FirstSampleIndex == 6
                    && dev.WireGapSamples == 0 && dev.WireAxisEstimated && named
                    && tap.EstimatedIndexFrames == 2 && tap.IndexIntegrityAnomaly && tap.Generate(64).Length == 9,
                    "synthetic uint64 max; the displayed gap remains unknown, not verified zero");
                dev.Stop();
            }
        }
        b = new HandshakeBoard(); frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); b.EmitRaw(raw.Packets[0]); b.EmitRaw(WithoutTime(raw.Packets[1], 1));
            b.EmitRaw(WithTime(raw.Packets[2], 1000006u, 2));
            Check("missing middle timestamp disarms stale adjacent-time comparison", frames.Count == 3
                && frames[1].SampleIndexEstimated && frames[2].SampleIndexEstimated
                && frames[2].FirstSampleIndex == 6 && dev.WireGapSamples == 0 && dev.WireAxisEstimated,
                "no false measured gap from comparing non-adjacent timestamps");
            dev.Stop();
        }
        b = new HandshakeBoard(); frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); b.EmitRaw(raw.Packets[0]); b.EmitRaw(WithTime(raw.Packets[1], 999999u, 1));
            b.EmitRaw(WithTime(raw.Packets[2], 1000006u, 2));
            Check("backward timestamp disarms and flags later indices", frames.Count == 3
                && frames[1].SampleIndexEstimated && frames[2].SampleIndexEstimated
                && frames[2].FirstSampleIndex == 6 && dev.WireGapSamples == 0 && dev.WireAxisEstimated,
                "synthetic clock regression; no claim about its physical cause");
            dev.Stop();
        }
        b = new HandshakeBoard(); frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            ulong epoch = (1UL << 63) + 1000;
            dev.Start(); b.EmitRaw(WithTime(raw.Packets[0], epoch, 0));
            b.EmitRaw(WithTime(raw.Packets[1], epoch + 3, 1)); b.EmitRaw(WithTime(raw.Packets[2], epoch + 9, 2));
            Check("large absolute timestamps retain small integer microsecond differences", frames.Count == 3
                && frames[0].FirstSampleIndex == 0 && frames[1].FirstSampleIndex == 3
                && frames[2].FirstSampleIndex == 9 && dev.WireGapSamples == 3
                && !dev.WireAxisEstimated && !frames[2].SampleIndexEstimated,
                "synthetic epoch above 2^63; not real elapsed capture");
            dev.Stop();
        }
        b = new HandshakeBoard(); frames = new List<DeviceFrame>(); lines = new List<string>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.WireLine += delegate(string line) { lines.Add(line); };
            dev.Open(); dev.Configure(Request(skip), skip.Mode, skip.K);
            using (var tap = new DeviceStreamSource(dev, "CH1", 250000, 64))
            {
                dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); b.EmitRaw(skip.Packets[0]); b.EmitRaw(WithTime(skip.Packets[1], 1000015u, 1));
                b.EmitRaw(WithTime(skip.Packets[2], 1000027u, 2));
                bool named = lines.Exists(x => x.Contains("aggregate gap is not aligned to K") && x.Contains("exact position unknown"));
                Check("fractional aggregate phase is flagged without inventing a boundary", frames.Count == 3
                    && frames[1].FirstSampleIndex == 3 && frames[1].SampleIndexEstimated && frames[2].SampleIndexEstimated
                    && dev.WireGapSamples == 0 && dev.WireAxisEstimated && named
                    && tap.EstimatedIndexFrames == 2 && tap.IndexIntegrityAnomaly && tap.Generate(64).Length == 9,
                    "K=4, synthetic 3-real-sample shift; phase remains unrepresentable");
                dev.Stop();
            }
        }
    }
    private static void QuantizedTimestampCases(Scenario raw)
    {
        // C-generated two-channel packets, timestamp values set explicitly.
        // At 1 MS/s each microsecond denotes one grid step. At 2 MS/s a
        // microsecond can denote multiple steps; 4 us after a 3-sample
        // packet admits 7, 8 or 9 elapsed steps, so at least 4 are missing.
        uint[] rates = { 1000000, 1000000, 1000000, 2000000, 2000000, 500000 };
        ulong[] dt =  { 3, 4, 5, 2, 4, 7 };
        long[] gap =  { 0, 1, 2, 0, 4, 0 };
        bool[] estimate = { false, false, false, true, true, true };
        string[] names = { "exact contiguous", "one-sample gap", "two-sample gap",
            "ambiguous contiguous", "ambiguous minimum gap", "impossible half-step" };
        for (int n = 0; n < rates.Length; n++)
        {
            var board = new HandshakeBoard(); var frames = new List<DeviceFrame>();
            var lines = new List<string>();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
            {
                var request = Request(raw); request.SampleRateHz = rates[n];
                dev.WireLine += delegate(string line) { lines.Add(line); };
                dev.Open(); dev.Configure(request);
                using (var tap = new DeviceStreamSource(dev, "CH1", rates[n], 64))
                {
                    dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                    dev.Start(); board.EmitRaw(raw.Packets[0]);
                    board.EmitRaw(WithTime(raw.Packets[1], 1000000u + dt[n], 1));
                    bool valid = frames.Count == 2 && frames[0].FirstSampleIndex == 0
                        && frames[1].FirstSampleIndex == 3 + gap[n] && dev.WireGapSamples == gap[n]
                        && frames[1].SampleIndexEstimated == estimate[n] && dev.WireAxisEstimated == estimate[n]
                        && tap.Generate(64).Length == 6 && tap.EstimatedIndexFrames == (estimate[n] ? 1 : 0);
                    Check("quantized timestamp " + names[n], valid,
                        "rate=" + rates[n] + " dt=" + dt[n] + " actual-gap=" + dev.WireGapSamples
                        + " estimated=" + dev.WireAxisEstimated + " frames=" + frames.Count);
                    if (n == 3 || n == 4)
                        Check("quantized timestamp ambiguity is named", lines.Exists(x => x.Contains("timestamp resolution")
                            && x.Contains("exact gap unknown")), "not an assertion of a physical loss");
                    if (n == 4)
                        Check("quantized timestamp gap uses a labelled lower bound", lines.Exists(x => x.Contains("lower bound")
                            && x.Contains("timestamp")), "not an exact missing-sample count");
                }
                dev.Stop();
            }
        }
    }
    private static void QuantizedAllModes(List<Scenario> scenarios)
    {
        foreach (var s in scenarios)
        {
            var board = new HandshakeBoard(); var frames = new List<DeviceFrame>();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
            {
                var request = Request(s); request.SampleRateHz = 2000000;
                dev.Open(); dev.Configure(request, s.Mode, s.K);
                using (var tap = new DeviceStreamSource(dev, "CH1", 2000000, 128))
                {
                    dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                    dev.Start(); board.EmitRaw(s.Packets[0]);
                    // The C packet's payload starts at n=9*K; only its rate-
                    // specific timestamp and dseq are changed for this model.
                    ulong dt = (ulong)(9 * s.K / 2);
                    board.EmitRaw(WithTime(s.Packets[2], 1000000u + dt, 1));
                    long minimumReal = Math.Max(0, 2 * ((long)dt - 1) + 1 - 3 * s.K);
                    int multiplier = s.Mode == EnfProtocol.TmMinmax ? 2 : 1;
                    long expectedGap = s.Mode == EnfProtocol.TmRaw ? minimumReal : minimumReal * multiplier / s.K;
                    Check("2MHz lower bound propagates for every transfer mode", frames.Count == 2
                        && frames[1].FirstSampleIndex == 3 * multiplier + expectedGap
                        && frames[1].SampleIndexEstimated && dev.WireAxisEstimated
                        && dev.WireGapSamples == expectedGap && tap.Generate(128).Length == 6 * multiplier
                        && tap.EstimatedIndexFrames == 1,
                        "mode=" + s.Mode + " bits=" + s.Bits + " mask=" + s.Mask + " K=" + s.K
                        + " expected-axis=" + expectedGap + " observed=" + dev.WireGapSamples);
                }
                dev.Stop();
            }
        }
    }
    private static void TimestampBoundsOracle()
    {
        // Independent integer brute force: generate actual floor() timestamps
        // from grid indices, then enumerate all advances satisfying the
        // strict quantization inequalities. No decimal or product helper is
        // used in this oracle. Reflection invokes the real continuity method;
        // the integration cases above independently exercise parser/tap wiring.
        int[] rates = { 100000, 333333, 499999, 500000, 600000, 999999,
            1000000, 1333333, 1500000, 1999999, 2000000 };
        var random = new Random(508); var board = new HandshakeBoard();
        var type = typeof(EnfDevice); var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var fieldRate = type.GetField("_boardRateHz", flags); var fieldPrev = type.GetField("_prevDataT", flags);
        var fieldValid = type.GetField("_prevDataTValid", flags); var fieldGrid = type.GetField("_prevGridReal", flags);
        var method = type.GetMethod("ContinuityGapAxis", flags);
        int cases = 20000, bad = 0, exact = 0, ambiguous = 0, equalTimestamp = 0;
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions()))
        {
            for (int i = 0; i < cases; i++)
            {
                int rate = rates[random.Next(rates.Length)], width = random.Next(1, 650), trueGap = random.Next(0, 13);
                long n0 = random.Next(0, 10000000);
                if (i % 100 == 0) { rate = 2000000; width = 1; trueGap = 0; n0 &= ~1L; }
                long n1 = n0 + width + trueGap;
                ulong t0 = (ulong)(1000000 + n0 * 1000000L / rate);
                ulong t1 = (ulong)(1000000 + n1 * 1000000L / rate);
                long dt = (long)(t1 - t0);
                fieldRate.SetValue(dev, (double)rate); fieldPrev.SetValue(dev, t0);
                fieldValid.SetValue(dev, true); fieldGrid.SetValue(dev, (long)width);
                var info = new EnfDatagramInfo { Format = EnfProtocol.FmtI16, FirstChunkLen = width * 2,
                    TimestampPresent = true, TimestampUs = t1 };
                object[] call = { info, false, false, false, false };
                long actual = (long)method.Invoke(dev, call);
                bool measured = (bool)call[1], unusable = (bool)call[2], quantized = (bool)call[4];
                int count = 0, minimum = -1;
                for (int advance = width; advance <= width + trueGap + 8; advance++)
                    if ((dt - 1L) * rate < advance * 1000000L
                        && advance * 1000000L < (dt + 1L) * rate)
                    { if (minimum < 0) minimum = advance - width; count++; }
                bool ok = count > 0 && !unusable && actual == minimum && actual <= trueGap
                    && measured == (count == 1) && quantized == (count > 1)
                    && (!measured || actual == trueGap);
                if (!ok) bad++;
                if (measured) exact++; if (quantized) ambiguous++; if (dt == 0) equalTimestamp++;
            }
        }
        Check("20k integer timestamp oracle and conservative bounds", bad == 0 && exact > 0 && ambiguous > 0
            && equalTimestamp > 0, "cases=" + cases + " mismatches=" + bad + " unique=" + exact
            + " ambiguous=" + ambiguous + " equal-timestamps=" + equalTimestamp);
    }
    private static void TimestampSaturationCases(Scenario raw)
    {
        ulong[] times = { ulong.MaxValue, ulong.MaxValue - 1 };
        ulong[] previous = { ulong.MaxValue - 10, 1000000 };
        for (int i = 0; i < times.Length; i++)
        {
            var board = new HandshakeBoard(); var frames = new List<DeviceFrame>();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
            {
                dev.Open(); dev.Configure(Request(raw));
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); board.EmitRaw(WithTime(raw.Packets[0], previous[i], 0));
                board.EmitRaw(WithTime(raw.Packets[1], times[i], 1));
                Check(i == 0 ? "saturated timestamp sentinel is never measured" : "out-of-range non-sentinel timestamp is untrusted",
                    frames.Count == 2 && frames[1].FirstSampleIndex == 3 && frames[1].SampleIndexEstimated
                    && dev.WireAxisEstimated && dev.WireGapSamples == 0, "no assumed loss; samples preserved");
                dev.Stop();
            }
        }
    }
    private static long LongProperty(object obj, string name)
    {
        var property = obj.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
        return property == null ? -1 : (long)property.GetValue(obj, null);
    }
    private static void IndexOverflowCases(Scenario raw, Scenario sum)
    {
        var board = new HandshakeBoard(); var frames = new List<DeviceFrame>(); var lines = new List<string>();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            using (var tap1 = new DeviceStreamSource(dev, "CH1", 1000000, 64))
            using (var tap2 = new DeviceStreamSource(dev, "CH2", 1000000, 64))
            {
                dev.WireLine += delegate(string line) { lines.Add(line); };
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); board.EmitRaw(raw.Packets[0]);
                ulong huge = 1000000UL + (ulong)long.MaxValue + 2UL;
                board.EmitRaw(WithTime(raw.Packets[1], huge, 1));
                board.EmitRaw(WithTime(raw.Packets[2], huge + 3, 2));
                bool named = lines.Exists(x => x.Contains("axis gap cannot be represented") && x.Contains("samples retained"));
                Check("unrepresentable gap preserves two-channel samples and marks later indices", frames.Count == 3
                    && frames[0].FirstSampleIndex == 0 && frames[1].FirstSampleIndex == 3
                    && frames[2].FirstSampleIndex == 6 && frames[1].SampleIndexEstimated
                    && frames[2].SampleIndexEstimated && dev.WireAxisEstimated && dev.WireGapSamples == 0
                    && tap1.Generate(64).Length == 9 && tap2.Generate(64).Length == 9
                    && tap1.InvalidIndexFrames == 0 && tap2.InvalidIndexFrames == 0 && named,
                    "synthetic huge timestamp; exact omitted gap is not zero loss");
            }
            dev.Stop();
        }
        board = new HandshakeBoard(); frames = new List<DeviceFrame>(); var errors = new List<string>();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            using (var tap = new DeviceStreamSource(dev, "CH1", 1000000, 64))
            {
                dev.Error += delegate(object sender, DeviceErrorEventArgs e) { errors.Add(e.Message); };
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); board.EmitRaw(raw.Packets[0]);
                typeof(EnfDevice).GetField("_sessionWireIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(dev, long.MaxValue - 1);
                board.EmitRaw(raw.Packets[1]); board.EmitRaw(raw.Packets[2]);
                Check("exhausted index faults once instead of emitting wrapped frames", frames.Count == 1
                    && dev.State == DeviceState.Faulted && errors.Count == 1
                    && errors[0].Contains("sample index exhausted")
                    && LongProperty(dev, "UnpositionableAxisFrames") == 1
                    && LongProperty(dev, "UnpositionableAxisSamples") == 3
                    && tap.Generate(64).Length == 3 && tap.InvalidIndexFrames == 0,
                    "one withheld 3-point frame is counted; later board tail remains unknown");
                int stopsBefore = board.Stops;
                dev.Stop();
                Check("index fault still attempts board STOP without claiming recovery", board.Stops == stopsBefore + 1
                    && dev.State == DeviceState.Faulted, "synthetic command ACK only");
            }
        }
        board = new HandshakeBoard(); frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); board.EmitRaw(raw.Packets[0]);
            typeof(EnfDevice).GetField("_wireGapSamples", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(dev, long.MaxValue - 1);
            board.EmitRaw(WithTime(raw.Packets[1], 1000006, 1));
            Check("gap accounting saturates and taints index instead of wrapping", frames.Count == 2
                && frames[1].FirstSampleIndex == 6 && frames[1].SampleIndexEstimated
                && dev.WireAxisEstimated && dev.WireGapSamples == long.MaxValue,
                "artificial counter injection, not physical-duration proof");
            dev.Stop();
        }
        board = new HandshakeBoard(); frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); board.EmitRaw(raw.Packets[0]);
            typeof(EnfDevice).GetField("_sessionEmitted", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(dev, long.MaxValue - 1);
            board.EmitRaw(raw.Packets[1]);
            Check("emitted accounting saturates and taints index instead of wrapping", frames.Count == 2
                && frames[1].FirstSampleIndex == 3 && frames[1].SampleIndexEstimated
                && dev.WireAxisEstimated && dev.SamplesEmitted == long.MaxValue,
                "artificial counter injection; no physical sample count claimed");
            dev.Stop();
        }
        board = new HandshakeBoard();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(sum), sum.Mode, sum.K); dev.Start();
            board.EmitRaw(sum.Packets[0]);
            bool first = dev.SumWindowsEmitted == 3 && dev.LastSumWindow != 0;
            dev.Stop(); dev.Configure(Request(sum), sum.Mode, sum.K); dev.Start();
            Check("SUM counters and last value reset before a new session", first
                && dev.SumWindowsEmitted == 0 && dev.LastSumWindow == 0,
                "same fake board and configured mode; no stale prior-session value");
            board.EmitRaw(sum.Packets[0]);
            Check("SUM counters restart from the new session", dev.SumWindowsEmitted == 3
                && dev.LastSumWindow != 0, "new accepted frame only");
            dev.Stop();
        }
    }
    private static void IndexBoundaryAndModes(Scenario raw, Scenario minmax, Scenario sum)
    {
        var board = new HandshakeBoard(); var frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            using (var tap = new DeviceStreamSource(dev, "CH1", 1000000, 64))
            {
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); board.EmitRaw(raw.Packets[0]);
                var index = typeof(EnfDevice).GetField("_sessionWireIndex", BindingFlags.Instance | BindingFlags.NonPublic);
                index.SetValue(dev, long.MaxValue - 3);
                board.EmitRaw(raw.Packets[1]);
                bool lastValid = frames.Count == 2 && frames[1].FirstSampleIndex == long.MaxValue - 3
                    && dev.State == DeviceState.Streaming && (long)index.GetValue(dev) == long.MaxValue;
                board.EmitRaw(raw.Packets[2]);
                Check("exclusive endpoint at Int64 max is accepted once then faults", lastValid
                    && dev.State == DeviceState.Faulted && frames.Count == 2
                    && LongProperty(dev, "UnpositionableAxisSamples") == 3
                    && tap.InvalidIndexFrames == 0 && tap.Generate(64).Length == 6,
                    "synthetic exact boundary and following frame");
                dev.Stop();
            }
        }
        foreach (var s in new[] { minmax, sum })
        {
            board = new HandshakeBoard(); frames = new List<DeviceFrame>();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
            {
                dev.Open(); dev.Configure(Request(s), s.Mode, s.K);
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); board.EmitRaw(s.Packets[0]);
                int width = s.Mode == EnfProtocol.TmMinmax ? 6 : 3;
                typeof(EnfDevice).GetField("_sessionWireIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(dev, long.MaxValue - width + 1);
                long sumsBefore = dev.SumWindowsEmitted; int lastBefore = dev.LastSumWindow;
                board.EmitRaw(s.Packets[1]);
                Check("unpositionable aggregate counts output points once per grid", frames.Count == 1
                    && dev.State == DeviceState.Faulted && LongProperty(dev, "UnpositionableAxisFrames") == 1
                    && LongProperty(dev, "UnpositionableAxisSamples") == width
                    && dev.SumWindowsEmitted == sumsBefore && dev.LastSumWindow == lastBefore,
                    "mode=" + s.Mode + " channels=" + s.Mask + " axis-points=" + width + " not raw conversions");
                dev.Stop();
            }
        }
        board = new HandshakeBoard(); int errors = 0; bool outsideGate = false, stopReturned = false;
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw));
            object gate = typeof(EnfDevice).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dev);
            dev.Error += delegate(object sender, DeviceErrorEventArgs e) { throw new InvalidOperationException("synthetic observer"); };
            dev.Error += delegate(object sender, DeviceErrorEventArgs e) {
                errors++; outsideGate = !System.Threading.Monitor.IsEntered(gate); dev.Stop(); stopReturned = true;
            };
            dev.Start(); board.EmitRaw(raw.Packets[0]);
            int stopsBefore = board.Stops;
            typeof(EnfDevice).GetField("_sessionWireIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(dev, long.MaxValue - 1);
            board.EmitRaw(raw.Packets[1]);
            Check("index error notifies outside gate and permits synchronous STOP", errors == 1 && outsideGate
                && stopReturned && board.Stops == stopsBefore + 1 && dev.ErrorHandlerFaults == 1
                && dev.State == DeviceState.Faulted, "two observers; first throws, second performs STOP");
        }
    }
    private static void RepresentationLabels()
    {
        var rms = SpectrumEligibility.Evaluate(new AcquisitionProvenance(1, 1000, 250,
            WireFamily.Rms, 4, AcquireMode.Sample, 16, 1, 0));
        var sum = SpectrumEligibility.Evaluate(new AcquisitionProvenance(1, 1000, 250,
            WireFamily.Sum, 4, AcquireMode.Sample, 16, 1, 0));
        Check("RMS provenance does not assert physical voltage RMS", rms.Disclaimer.Contains("not necessarily the physical voltage RMS")
            && !rms.MetrologyAllowed, "product eligibility policy");
        Check("SUM provenance does not call signed code sum energy", sum.Disclaimer.Contains("not energy")
            && !sum.SpectrumAllowed && !sum.MetrologyAllowed, "product eligibility policy");
    }
    public static int Main(string[] args)
    {
        RepresentationLabels();
        var scenarios = Read(args[0]);
        foreach (var s in scenarios) { Run(s, true); Run(s, false); }
        var raw = scenarios.Find(s => s.Mode == EnfProtocol.TmRaw && s.Bits == 16 && s.Mask == 3);
        HalfRange(raw);
        MissingCounts(raw);
        var skip = scenarios.Find(s => s.Mode == EnfProtocol.TmSkip && s.Bits == 16 && s.Mask == 3 && s.K == 4);
        TimestampCases(raw, skip);
        QuantizedTimestampCases(raw);
        QuantizedAllModes(scenarios);
        TimestampBoundsOracle();
        TimestampSaturationCases(raw);
        var sum = scenarios.Find(s => s.Mode == EnfProtocol.TmSum && s.Bits == 16 && s.Mask == 3 && s.K == 16);
        IndexOverflowCases(raw, sum);
        var minmax = scenarios.Find(s => s.Mode == EnfProtocol.TmMinmax && s.Bits == 16 && s.Mask == 3 && s.K == 4);
        IndexBoundaryAndModes(raw, minmax, sum);
        Console.WriteLine("timeline: " + pass + " passed, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }
}
