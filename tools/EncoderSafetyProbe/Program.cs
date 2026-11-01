// Synthetic command/echo fixture. The EnfDevice and ENF protocol classes are
// the actual product assemblies; no serial port, UDP socket or hardware is used.
// The legacy fake supplies the Open handshake; pattern replies are scripted
// here, and are NOT evidence about what a particular board really does.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Transport;

internal enum PatternMode { LegacyIgnore, Unsupported, BadRepeat, MissingHold, Good, RunningHeld, DropRepeatInChunk, BadTimerInChunk }
internal enum SyncMode { Complete, Partial, MissingBody, Unsupported }

internal sealed class PatternBoard : ITransport, IEnfDatagramSource
{
    private readonly ITransport fake;
    private readonly IEnfDatagramSource source;
    private PatternMode mode;
    public SyncMode Sync = SyncMode.Complete;
    public volatile int Plans, Chunks, Stops;
    public bool FailStop = false;
    public System.Threading.ManualResetEvent ChunkEntered = null, ReleaseChunk = null;
    private int output, psc, points, received, repeat;
    private uint arr, sum;
    private bool held, running;
    public event Action<byte[], int> DatagramReceived;

    public PatternBoard(PatternMode mode)
    {
        this.mode = mode;
        Type t = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        fake = (ITransport)Activator.CreateInstance(t, true);
        source = (IEnfDatagramSource)t.GetField("Source", BindingFlags.Public | BindingFlags.Instance).GetValue(fake);
        source.DatagramReceived += Forward;
    }
    private void Forward(byte[] bytes, int length) { var h = DatagramReceived; if (h != null) h(bytes, length); }
    public string Description { get { return "synthetic pattern fixture"; } }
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

    private static byte[] Concat(params byte[][] arrays)
    {
        int n = 0; foreach (var a in arrays) n += a.Length;
        byte[] all = new byte[n]; int at = 0;
        foreach (var a in arrays) { Buffer.BlockCopy(a, 0, all, at, a.Length); at += a.Length; }
        return all;
    }
    private void Respond(byte cmd, byte seq, byte status, byte[] body)
    {
        byte[] data = Concat(EnfProtocol.StreamHeader(0, 0, 0),
            EnfProtocol.CtlResponseChunk((byte)(cmd | 0x80), seq, status, body));
        Forward(data, data.Length);
    }
    private void Echo(byte cmd, byte seq, bool onChunk)
    {
        var tags = new List<byte[]>
        {
            EnfProtocol.TlvU8(EnfProtocol.TagPwmEchoOutput, (byte)output),
            EnfProtocol.TlvU16(EnfProtocol.TagPwmEchoPsc, (ushort)psc),
            EnfProtocol.TlvU32(EnfProtocol.TagPwmEchoArr, mode == PatternMode.BadTimerInChunk && onChunk ? arr + 1u : arr),
            EnfProtocol.TlvU16(EnfProtocol.TagPatEchoPoints, (ushort)points),
            EnfProtocol.TlvU16(EnfProtocol.TagPatEchoReceived, (ushort)received),
            EnfProtocol.TlvU32(EnfProtocol.TagPatEchoSum, sum),
            EnfProtocol.TlvU8(EnfProtocol.TagPatEchoRunning, (byte)(running ? 1 : 0))
        };
        if (mode != PatternMode.LegacyIgnore)
        {
            if (repeat > 0 && !(mode == PatternMode.DropRepeatInChunk && onChunk))
                tags.Add(EnfProtocol.TlvU16(EnfProtocol.TagPatEchoRepeat,
                    (ushort)(mode == PatternMode.BadRepeat ? repeat + 1 : repeat)));
            if (held && mode != PatternMode.MissingHold)
                tags.Add(EnfProtocol.TlvU8(EnfProtocol.TagPatEchoHold, 1));
        }
        byte[] bytes = Concat(tags.ToArray());
        ushort crc = EnfProtocol.Crc16(bytes, 0, bytes.Length);
        Respond(cmd, seq, EnfProtocol.StOk, Concat(new byte[] { (byte)crc, (byte)(crc >> 8) }, bytes));
    }
    public void Write(byte[] buffer, int offset, int count)
    {
        byte[] frame = new byte[count]; Buffer.BlockCopy(buffer, offset, frame, 0, count);
        byte cmd, seq; byte[] payload;
        if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload))
            throw new InvalidOperationException("fixture expected a complete command frame");
        if (cmd == EnfProtocol.CmdSetPwmPattern)
        {
            Plans++;
            List<KeyValuePair<byte, byte[]>> tlvs;
            if (!EnfProtocol.TryParseTlvs(payload, 0, payload.Length, out tlvs)) throw new Exception("fixture TLVs");
            bool enabled = true; repeat = 0; held = false;
            foreach (var t in tlvs)
            {
                byte[] v = t.Value;
                if (t.Key == EnfProtocol.TagPwmOutput) output = v[0];
                else if (t.Key == EnfProtocol.TagPwmEnable) enabled = v[0] != 0;
                else if (t.Key == EnfProtocol.TagPwmPsc) psc = v[0] | (v[1] << 8);
                else if (t.Key == EnfProtocol.TagPwmArr) arr = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                else if (t.Key == EnfProtocol.TagPatPoints) points = v[0] | (v[1] << 8);
                else if (t.Key == EnfProtocol.TagPatRepeat) repeat = v[0] | (v[1] << 8);
                else if (t.Key == EnfProtocol.TagPatHold) held = v[0] != 0;
            }
            if (!enabled)
            {
                Stops++;
                if (FailStop) Respond(cmd, seq, EnfProtocol.StUnsupported, new byte[0]);
                else { running = false; held = false; Echo(cmd, seq, false); }
                return;
            }
            if (mode == PatternMode.Unsupported && (repeat > 0 || held))
            { Respond(cmd, seq, EnfProtocol.StUnsupported, new byte[0]); return; }
            received = 0; sum = 2166136261u; running = false;
            Echo(cmd, seq, false); return;
        }
        if (cmd == EnfProtocol.CmdSetPwmPatternData)
        {
            Chunks++;
            if (ChunkEntered != null)
            {
                ChunkEntered.Set();
                if (ReleaseChunk == null || !ReleaseChunk.WaitOne(5000)) throw new Exception("fixture chunk release timed out");
            }
            int n = payload[2] | (payload[3] << 8);
            received += n;
            unchecked { for (int i = 4; i < payload.Length; i++) sum = (sum ^ payload[i]) * 16777619u; }
            if (received == points) running = !held || mode == PatternMode.LegacyIgnore || mode == PatternMode.RunningHeld;
            Echo(cmd, seq, true); return;
        }
        if (cmd == EnfProtocol.CmdPwmSyncStart)
        {
            if (Sync == SyncMode.Unsupported) Respond(cmd, seq, EnfProtocol.StUnsupported, new byte[0]);
            else if (Sync == SyncMode.MissingBody) Respond(cmd, seq, EnfProtocol.StOk, new byte[0]);
            else Respond(cmd, seq, EnfProtocol.StOk,
                new byte[] { Sync == SyncMode.Partial ? (byte)(payload[0] & 0xfe) : payload[0] });
            return;
        }
        fake.Write(buffer, offset, count);
    }
}

internal static class EncoderSafetyProbe
{
    private static int pass, fail;
    private static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) pass++; else fail++; }
    private static EnfPwmPatternRequest Request(int repeat, bool held)
    { return new EnfPwmPatternRequest { Output = 7, Psc = 9, Arr = 239, Points = 4, RepeatCount = repeat, HoldStart = held }; }
    private static void Pattern(PatternMode mode, int repeat, bool held, bool mustFail, bool beforeData, string name)
    {
        var b = new PatternBoard(mode); bool threw = false; string error = ""; EnfPwmPatternEcho echo = null;
        using (var device = new EnfDevice(b, b, null))
        {
            device.Open();
            try { echo = device.SetPwmPatternEx(Request(repeat, held), new uint[] { 0, 60, 120, 240 }); }
            catch (InvalidOperationException e) { threw = true; error = e.Message; }
            bool good = (mustFail == threw) && (!beforeData || b.Chunks == 0)
                && (mustFail || (echo != null && echo.Sum == EnfPwmPatternRequest.TableSum(new uint[] { 0, 60, 120, 240 })));
            Check(name, good, "plans=" + b.Plans + " chunks=" + b.Chunks + " threw=" + threw + (threw ? " reason=" + error : ""));
            if (mode == PatternMode.Unsupported) Check("unsupported never sends a downgraded plan", b.Plans == 1 && b.Chunks == 0);
        }
    }
    private static void Sync(SyncMode mode, bool expectFalse, bool expectThrow, string name)
    {
        var b = new PatternBoard(PatternMode.Good); b.Sync = mode; bool threw = false, returned = false; byte started = 0;
        using (var device = new EnfDevice(b, b, null))
        {
            device.Open(); try { returned = device.TrySyncStartPwmPatterns(0x81, out started); }
            catch (InvalidOperationException) { threw = true; }
            Check(name, threw == expectThrow && (expectThrow || (returned != expectFalse && (!returned || started == 0x81))),
                "returned=" + returned + " started=" + started + " threw=" + threw);
        }
    }
    public static int Main()
    {
        Pattern(PatternMode.LegacyIgnore, 1, false, true, true, "legacy silent finite downgrade refused before upload");
        Pattern(PatternMode.LegacyIgnore, 0, true, true, true, "legacy silent held-start downgrade refused before upload");
        Pattern(PatternMode.Unsupported, 1, false, true, true, "explicit unsupported refused before upload");
        Pattern(PatternMode.BadRepeat, 3, false, true, true, "wrong finite count refused before upload");
        Pattern(PatternMode.MissingHold, 0, true, true, true, "missing held-start echo refused before upload");
        Pattern(PatternMode.DropRepeatInChunk, 2, false, true, false, "lost repeat echo during upload refused");
        Pattern(PatternMode.BadTimerInChunk, 2, false, true, false, "changed timer echo during upload refused");
        Pattern(PatternMode.Good, 3, false, false, false, "matching finite response accepted");
        Pattern(PatternMode.Good, 1, true, false, false, "matching held response accepted");
        Pattern(PatternMode.RunningHeld, 1, true, true, false, "held pattern reported running is refused");
        Pattern(PatternMode.LegacyIgnore, 0, false, false, false, "explicit continuous legacy mode remains supported");
        Sync(SyncMode.Complete, false, false, "sync exact started mask accepted");
        Sync(SyncMode.Partial, false, true, "sync partial started mask refused");
        Sync(SyncMode.MissingBody, false, true, "sync missing started mask refused");
        Sync(SyncMode.Unsupported, true, false, "sync unsupported reported without sequential fallback");
        {
            var b = new PatternBoard(PatternMode.Good); bool refused = false; byte ignored;
            using (var device = new EnfDevice(b, b, null))
            {
                device.Open(); try { device.TrySyncStartPwmPatterns(0, out ignored); }
                catch (ArgumentOutOfRangeException) { refused = true; }
                Check("zero-output sync mask refused", refused);
            }
        }
        Console.WriteLine("Encoder safety probe: " + pass + " passed, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }
}
