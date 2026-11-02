// Reproductions of KNOWN OPEN host arithmetic/timeline failures. The fixture
// uses synthetic data and deliberately impossible sequence/timestamp jumps;
// injected counters do not simulate elapsed real board capture.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal sealed class CaseData
{
    public byte Mode, Bits, Mask;
    public ushort K;
    public readonly List<byte[]> Packets = new List<byte[]>();
}
internal static class Diagnostic
{
    private static int open, changed;
    private static void Known(string title, bool reproduced, string detail)
    {
        Console.WriteLine((reproduced ? "OPEN " : "CHANGED ") + title + " " + detail);
        if (reproduced) open++; else changed++;
    }
    private static CaseData Find(string path, byte mode, byte bits, byte mask, ushort k)
    {
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            if (new string(r.ReadChars(4)) != "ETA1") throw new Exception("bad fixture");
            int n = r.ReadByte();
            for (int i = 0; i < n; i++)
            {
                var s = new CaseData { Mode = r.ReadByte(), Bits = r.ReadByte(), Mask = r.ReadByte(), K = r.ReadUInt16() };
                int count = r.ReadByte();
                for (int j = 0; j < count; j++) { int len = r.ReadUInt16(); s.Packets.Add(r.ReadBytes(len)); }
                if (s.Mode == mode && s.Bits == bits && s.Mask == mask && s.K == k) return s;
            }
        }
        throw new Exception("fixture scenario absent");
    }
    private static byte[] Time(byte[] packet, ulong us)
    {
        byte[] copy = (byte[])packet.Clone();
        if ((copy[6] & 1) == 0) throw new Exception("timestamp fixture absent");
        for (int i = 0; i < 8; i++) copy[12 + i] = (byte)(us >> (8 * i));
        return copy;
    }
    private static AcquisitionRequest Request(CaseData s)
    {
        var r = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = s.Bits };
        for (int ch = 0; ch < 3; ch++) if ((s.Mask & (1 << ch)) != 0)
            r.Channels.Add(new ChannelRequest { ChannelId = "CH" + (ch + 1) });
        return r;
    }
    private static void DeviceFailures(CaseData raw, CaseData skip)
    {
        var b = new HandshakeBoard(); var frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(skip), skip.Mode, skip.K);
            dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); b.EmitRaw(skip.Packets[0]); b.EmitRaw(Time(skip.Packets[1], 1000015u));
            Known("fractional aggregate-grid shift has no boundary representation", frames.Count == 2
                && frames[1].FirstSampleIndex == 3 && dev.WireGapSamples == 0
                && frames[1].SampleIndexEstimated && dev.WireAxisEstimated,
                "K=4, synthetic +3 real-sample shift; estimate flagged, phase still unknown");
            dev.Stop();
        }
        b = new HandshakeBoard(); frames = new List<DeviceFrame>();
        using (var dev = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); dev.Configure(Request(raw)); dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            dev.Start(); b.EmitRaw(raw.Packets[0]);
            typeof(EnfDevice).GetField("_sessionWireIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(dev, long.MaxValue - 1);
            b.EmitRaw(raw.Packets[1]); b.EmitRaw(raw.Packets[2]);
            Known("unrepresentable producer index can wrap", frames.Count == 3
                && frames[1].FirstSampleIndex > long.MaxValue - frames[1].Channels[0].Analog.Length
                && frames[2].FirstSampleIndex < 0,
                "artificially injected index near Int64 max; no real-duration claim");
            dev.Stop();
        }
    }
    public static int Main(string[] args)
    {
        var raw = Find(args[0], EnfProtocol.TmRaw, 16, 3, 1);
        var skip = Find(args[0], EnfProtocol.TmSkip, 16, 3, 4);
        DeviceFailures(raw, skip);
        Console.WriteLine("Known-open diagnostic: " + open + " reproduced / " + changed + " changed; NOT fixes.");
        return changed == 0 && open == 2 ? 0 : 1;
    }
}
