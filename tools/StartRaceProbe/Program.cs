// Deterministic START-window interleavings against the real EnfDevice and
// parser. The synthetic board does not establish what a physical board emits.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal sealed class RaceBoard : ITransport, IEnfDatagramSource
{
    private readonly ITransport fake;
    private readonly IEnfDatagramSource fakeSource;
    public int Early;
    public bool MixedStartReply;
    public event Action<byte[], int> DatagramReceived;
    public RaceBoard(int early, bool mixed)
    {
        Early = early; MixedStartReply = mixed;
        Type t = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        fake = (ITransport)Activator.CreateInstance(t, true);
        fakeSource = (IEnfDatagramSource)t.GetField("Source", BindingFlags.Public | BindingFlags.Instance).GetValue(fake);
        fakeSource.DatagramReceived += Forward;
    }
    private void Forward(byte[] b, int n) { var h = DatagramReceived; if (h != null) h(b, n); }
    private static byte[] Concat(params byte[][] arrays)
    {
        int n = 0; foreach (var a in arrays) n += a.Length;
        var result = new byte[n]; int at = 0;
        foreach (var a in arrays) { Buffer.BlockCopy(a, 0, result, at, a.Length); at += a.Length; }
        return result;
    }
    private static byte[] Data(uint seq, byte[] trailingChunk = null)
    {
        // 16 real, distinct signed samples at 1 MHz with a first-sample
        // timestamp matching 16 us per datagram. No bit boundary is inferred.
        byte[] payload = new byte[32];
        for (int i = 0; i < 16; i++)
        { short v = (short)(1000 + 16 * seq + i); payload[2*i] = (byte)v; payload[2*i+1] = (byte)(v >> 8); }
        ulong time = 1000000UL + 16UL * seq; var ts = new byte[8];
        for (int i = 0; i < 8; i++) ts[i] = (byte)(time >> (8*i));
        return Concat(EnfProtocol.StreamHeader(1, 1, seq), ts, EnfProtocol.Chunk(0, payload), trailingChunk ?? new byte[0]);
    }
    public void Emit(uint seq) { byte[] datagram = Data(seq); Forward(datagram, datagram.Length); }
    public void Write(byte[] b, int o, int n)
    {
        byte[] frame = new byte[n]; Buffer.BlockCopy(b, o, frame, 0, n);
        byte cmd, seq; byte[] payload;
        if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload)) throw new Exception("fixture expects one full frame");
        if (cmd == EnfProtocol.CmdStart)
        {
            if (MixedStartReply)
            {
                byte[] response = EnfProtocol.CtlResponseChunk((byte)(cmd | 0x80), seq, EnfProtocol.StOk, new byte[] { 1 });
                byte[] both = Data(0, response); Forward(both, both.Length);
                for (uint i = 1; i < Early; i++) Emit(i);
                return;
            }
            for (uint i = 0; i < Early; i++) Emit(i);
        }
        fake.Write(b, o, n);
    }
    public string Description { get { return "synthetic START fixture"; } }
    public bool IsOpen { get { return fake.IsOpen; } }
    public int BytesAvailable { get { return fake.BytesAvailable; } }
    public bool Dtr { get { return fake.Dtr; } set { fake.Dtr = value; } }
    public bool Rts { get { return fake.Rts; } set { fake.Rts = value; } }
    public void Open() { fake.Open(); }
    public void Close() { fake.Close(); }
    public int Read(byte[] b, int o, int n) { return fake.Read(b, o, n); }
    public void PurgeBuffers() { fake.PurgeBuffers(); }
    public void Start() { fakeSource.Start(); }
    public void Stop() { fakeSource.Stop(); }
    public int ReceiveErrors { get { return 0; } }
    public long ForeignDatagrams { get { return 0; } }
    public void Dispose() { fakeSource.Dispose(); fake.Dispose(); }
}

internal static class StartRaceProbe
{
    private static int failures;
    private static void Check(string label, bool ok, string detail)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (!ok) failures++; }
    private static void Scenario(int early, int later, bool mixed, bool expectKnownRace)
    {
        var b = new RaceBoard(early, mixed); var frames = new List<DeviceFrame>();
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open();
            var request = new AcquisitionRequest { SampleRateHz = 1000000 };
            request.Channels.Add(new ChannelRequest { ChannelId = "CH1" }); d.Configure(request);
            d.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            d.Start();
            for (uint i = (uint)early; i < early + later; i++) b.Emit(i);
            int n = frames.Count, samples = 0;
            for (int i = 0; i < n; i++) samples += frames[i].Channels[0].Analog.Length;
            string detail = "early=" + early + " later=" + later + " mixed=" + mixed
                + " frames=" + n + " samples=" + samples + " dseq-gaps=" + d.DseqGaps + " wire-gap-samples=" + d.WireGapSamples;
            if (early == 0)
                Check("normal post-START delivery", n == later && samples == 16 * later && d.DseqGaps == 0, detail);
            else if (expectKnownRace)
                Check("known leading-window loss reproduced (not fixed)", n == later && samples == 16 * later
                    && d.DseqGaps == 0 && d.WireGapSamples == 0, detail);
            else
                Check("all early and later datagrams conserved", n == early + later && samples == 16 * (early + later), detail);
            d.Stop();
        }
    }
    public static int Main(string[] args)
    {
        bool known = args.Length == 1 && args[0] == "--expect-known-race";
        if (args.Length > 0 && !known) throw new ArgumentException("Only --expect-known-race is accepted.");
        Scenario(0, 3, false, known);
        Scenario(5, 3, false, known);
        Scenario(1, 3, true, known);
        Console.WriteLine("START probe: " + (failures == 0 ? "checks met" : failures + " failed")
            + (known ? "; known race still present" : "; conservation gate"));
        return failures == 0 ? 0 : 1;
    }
}
