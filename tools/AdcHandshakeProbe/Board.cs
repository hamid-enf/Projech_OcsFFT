// Actual EnfDevice + product parser; C-produced ADC packets and a synthetic
// command plane. Not a Windows/WPF, MCU, network or performance test.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal sealed class WireSession
{
    public byte Bits = 0, Mask = 0, UnalignedChannel = 0;
    public uint UnalignedIndex = 0, Total = 0;
    public readonly List<byte[]> Packets = new List<byte[]>();
}

internal sealed class HandshakeBoard : ITransport, IEnfDatagramSource
{
    private readonly ITransport fake;
    private readonly IEnfDatagramSource source;
    private bool infoPending;
    public byte[] ExtraInfo = new byte[] { 0x60, 2, 1, 7 };
    public WireSession Session = null;
    public int BeforeAck = 2, Stops;
    public byte ExtendedStatus = EnfProtocol.StOk, StopStatus = EnfProtocol.StOk;
    public ManualResetEvent StopEntered = null, AllowStopResponse = null;
    public byte[] OverrideAck = null;
    // Optional GET_PROFILE reply for diagnostic-wire probes; null retains
    // the original fake's unsupported/default behavior.
    public byte[] ProfileBody = null;
    public bool DisableReply = false, SuppressStopReply = false, EmptyStopAck = false;
    public bool EmitLegacyBeforeStopReply = false;
    public readonly List<byte[]> Requests = new List<byte[]>();
    public event Action<byte[], int> DatagramReceived;
    public HandshakeBoard()
    {
        Type type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        fake = (ITransport)Activator.CreateInstance(type, true);
        source = (IEnfDatagramSource)type.GetField("Source", BindingFlags.Public | BindingFlags.Instance).GetValue(fake);
        source.DatagramReceived += ForwardFake;
    }
    private void Emit(byte[] b)
    {
        var handler = DatagramReceived;
        if (handler != null) handler(b, b.Length);
    }
    private void ForwardFake(byte[] b, int n)
    {
        byte[] data = new byte[n]; Buffer.BlockCopy(b, 0, data, 0, n);
        if (infoPending && n >= 18 && data[12] == EnfProtocol.ChCtlResponse
            && data[15] == (EnfProtocol.CmdGetInfo | 0x80))
        {
            infoPending = false;
            if (ExtraInfo != null)
            {
                int len = data[13] | (data[14] << 8);
                var extended = new byte[data.Length + ExtraInfo.Length];
                Buffer.BlockCopy(data, 0, extended, 0, data.Length);
                Buffer.BlockCopy(ExtraInfo, 0, extended, data.Length, ExtraInfo.Length);
                len += ExtraInfo.Length; extended[13] = (byte)len; extended[14] = (byte)(len >> 8);
                data = extended;
            }
        }
        Emit(data);
    }
    private static byte[] Concat(params byte[][] parts)
    {
        int size = 0; foreach (var part in parts) size += part.Length;
        var result = new byte[size]; int at = 0;
        foreach (var part in parts) { Buffer.BlockCopy(part, 0, result, at, part.Length); at += part.Length; }
        return result;
    }
    public void Write(byte[] b, int o, int n)
    {
        byte[] frame = new byte[n]; Buffer.BlockCopy(b, o, frame, 0, n);
        byte cmd, seq; byte[] payload;
        if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload)) throw new Exception("bad command fixture");
        if (cmd == EnfProtocol.CmdGetInfo) infoPending = true;
        if (cmd == EnfProtocol.CmdGetProfile && ProfileBody != null)
        {
            Emit(Concat(EnfProtocol.StreamHeader(0, 0, 0), EnfProtocol.CtlResponseChunk(
                (byte)(cmd | 0x80), seq, EnfProtocol.StOk, ProfileBody)));
            return;
        }
        if (cmd == EnfProtocol.CmdStop)
        {
            Stops++;
            if (EmitLegacyBeforeStopReply)
            {
                EmitLegacyBeforeStopReply = false;
                EmitLegacySequence(1); // a real host path, synthetic data before the STOP reply
            }
            if (StopEntered != null)
            {
                StopEntered.Set();
                if (AllowStopResponse != null && !AllowStopResponse.WaitOne(5000))
                    throw new TimeoutException("synthetic STOP release timed out");
            }
            if (SuppressStopReply) return; // deterministic lost STOP response
            if (EmptyStopAck && StopStatus == EnfProtocol.StOk)
            {
                Emit(Concat(EnfProtocol.StreamHeader(0, 0, 0), EnfProtocol.CtlResponseChunk(
                    (byte)(cmd | 0x80), seq, EnfProtocol.StOk, new byte[0])));
                return;
            }
            if (StopStatus != EnfProtocol.StOk)
            {
                Emit(Concat(EnfProtocol.StreamHeader(0, 0, 0), EnfProtocol.CtlResponseChunk(
                    (byte)(cmd | 0x80), seq, StopStatus, new byte[0])));
                return;
            }
        }
        if (cmd != EnfProtocol.CmdStart) { fake.Write(b, o, n); return; }
        Requests.Add((byte[])payload.Clone());
        if (DisableReply) return;
        bool extended = payload.Length == 4;
        byte status = extended ? ExtendedStatus : EnfProtocol.StOk;
        if (extended && status == EnfProtocol.StOk && Session != null)
            for (int i = 0; i < Math.Min(BeforeAck, Session.Packets.Count); i++) Emit(Session.Packets[i]);
        byte[] body = status != EnfProtocol.StOk ? new byte[0]
            : OverrideAck ?? (extended
                ? new byte[] { 9, (byte)'P', (byte)'K', 1, payload[3] }
                : new byte[] { 1 });
        Emit(Concat(EnfProtocol.StreamHeader(0, 0, 0),
            EnfProtocol.CtlResponseChunk((byte)(cmd | 0x80), seq, status, body)));
        if (extended && status == EnfProtocol.StOk && Session != null)
            for (int i = Math.Min(BeforeAck, Session.Packets.Count); i < Session.Packets.Count; i++) Emit(Session.Packets[i]);
    }
    public void EmitCaptured(WireSession s) { Emit(s.Packets[0]); }
    public void EmitRaw(byte[] packet) { Emit(packet); }
    public void EmitLegacy() { EmitLegacySequence(0); }
    public void EmitLegacySequence(uint dseq)
    {
        var ts = new byte[] { 0x40, 0x42, 0x0f, 0, 0, 0, 0, 0 }; // 1,000,000 us
        var samples = new byte[] { 0, 0x80, 0, 0, 0xff, 0x7f };
        Emit(Concat(EnfProtocol.StreamHeader(1, 1, dseq), ts, EnfProtocol.Chunk(0, samples)));
    }
    public string Description { get { return "synthetic negotiated START fixture"; } }
    public bool IsOpen { get { return fake.IsOpen; } }
    public int BytesAvailable { get { return fake.BytesAvailable; } }
    public bool Dtr { get { return fake.Dtr; } set { fake.Dtr = value; } }
    public bool Rts { get { return fake.Rts; } set { fake.Rts = value; } }
    public void Open() { fake.Open(); }
    public void Close() { fake.Close(); }
    public int Read(byte[] b, int o, int n) { return fake.Read(b, o, n); }
    public void PurgeBuffers() { fake.PurgeBuffers(); }
    public void Start() { source.Start(); }
    public void Stop() { source.Stop(); }
    public int ReceiveErrors { get { return 0; } }
    public long ForeignDatagrams { get { return 0; } }
    public void Dispose() { source.Dispose(); fake.Dispose(); }
}
