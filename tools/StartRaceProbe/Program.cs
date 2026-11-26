// Deterministic START-window interleavings against the real EnfDevice,
// parser and DeviceStreamSource. A synthetic board is not real hardware.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal sealed class RaceBoard : ITransport, IEnfDatagramSource
{
    private readonly ITransport fake;
    private readonly IEnfDatagramSource fakeSource;
    private readonly byte[] reuse = new byte[64];
    public int Early, AfterReply;
    public bool MixedStartReply, ReuseBuffer, NoResponse, InvalidTail, Jumbo, ThirdChannel;
    public byte Status = EnfProtocol.StOk, Sid = 1;
    public byte[] StartBody;  // optional board evidence; null preserves legacy fixture behavior
    public bool EmptySid;
    public ManualResetEvent StartEntered, AllowResponse, ConfigureEntered, AllowConfigureResponse, StopEntered, AllowStopResponse;
    // Hold a particular STOP independently of the first one to expose an
    // old queued command surviving the preceding STOP's transition to Idle.
    public ManualResetEvent HeldStopEntered, AllowHeldStopResponse;
    public int HeldStopOrdinal;
    public bool NoConfigureResponse, NoStopResponse;
    public int Stops, Configures, Starts;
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
    public static byte[] Data(uint seq, byte sid, byte[] trailingChunk = null)
    {
        // Distinct samples at 1 MHz; datagram start timestamps are 16 us apart.
        byte[] payload = new byte[32];
        for (int i = 0; i < 16; i++)
        { short v = (short)(1000 + 16 * seq + i); payload[2*i] = (byte)v; payload[2*i+1] = (byte)(v >> 8); }
        ulong time = 1000000UL + 16UL * seq; var ts = new byte[8];
        for (int i = 0; i < 8; i++) ts[i] = (byte)(time >> (8*i));
        return Concat(EnfProtocol.StreamHeader(sid, 1, seq), ts, EnfProtocol.Chunk(0, payload), trailingChunk ?? new byte[0]);
    }
    public void Emit(uint seq, byte sid = 1)
    {
        byte[] third = null;
        if (ThirdChannel)
        {
            byte[] payload = new byte[32];
            for (int i = 0; i < 16; i++)
            { short v = (short)(2000 + 16 * seq + i); payload[2*i] = (byte)v; payload[2*i+1] = (byte)(v >> 8); }
            third = EnfProtocol.Chunk(2, payload);
        }
        byte[] datagram = Data(seq, sid, third);
        if (!ReuseBuffer) { Forward(datagram, datagram.Length); return; }
        Buffer.BlockCopy(datagram, 0, reuse, 0, datagram.Length);
        Forward(reuse, datagram.Length);
        Array.Clear(reuse, 0, reuse.Length); // source buffer is not valid after the callback
    }
    public void EmitSum(uint seq, byte sid, int value)
    {
        var payload = new byte[] { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) };
        Forward(Concat(EnfProtocol.StreamHeader(sid, (ushort)(EnfProtocol.FmtSum32 << 1), seq),
            EnfProtocol.Chunk(0, payload)), 19);
    }
    public void EmitJumbo(uint seq)
    {
        // Unknown event: valid shape, no sample allocation in replay.
        var dg = Concat(EnfProtocol.StreamHeader(0, 0, seq),
            EnfProtocol.Chunk(EnfProtocol.ChEvent, new byte[1400]));
        Forward(dg, dg.Length);
    }
    public void Write(byte[] b, int o, int n)
    {
        byte[] frame = new byte[n]; Buffer.BlockCopy(b, o, frame, 0, n);
        byte cmd, seq; byte[] payload;
        if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload)) throw new Exception("fixture expects one full frame");
        if (cmd == EnfProtocol.CmdStop)
        {
            int stopOrdinal = Interlocked.Increment(ref Stops);
            if (stopOrdinal == HeldStopOrdinal)
            {
                if (HeldStopEntered != null) HeldStopEntered.Set();
                if (AllowHeldStopResponse != null && !AllowHeldStopResponse.WaitOne(5000))
                    throw new Exception("fixture timed out waiting to answer the held STOP");
            }
            if (StopEntered != null) StopEntered.Set();
            if (AllowStopResponse != null && !AllowStopResponse.WaitOne(5000))
                throw new Exception("fixture timed out waiting to answer STOP");
            if (NoStopResponse) return;
        }
        if (cmd == EnfProtocol.CmdSetAcqConfig)
        {
            Interlocked.Increment(ref Configures);
            if (ConfigureEntered != null) ConfigureEntered.Set();
            if (AllowConfigureResponse != null && !AllowConfigureResponse.WaitOne(5000))
                throw new Exception("fixture timed out waiting to answer SET_ACQ_CONFIG");
            if (NoConfigureResponse) return;
        }
        if (cmd != EnfProtocol.CmdStart) { fake.Write(b, o, n); return; }
        Interlocked.Increment(ref Starts);
        for (uint i = 0; i < Early; i++)
        {
            if (i == 0 && MixedStartReply) continue;
            if (Jumbo) EmitJumbo(i); else Emit(i);
        }
        if (StartEntered != null) StartEntered.Set();
        if (AllowResponse != null && !AllowResponse.WaitOne(5000)) throw new Exception("fixture timed out waiting to answer START");
        if (NoResponse) return;
        byte[] response = EnfProtocol.CtlResponseChunk((byte)(cmd | 0x80), seq, Status,
            StartBody ?? (EmptySid ? new byte[0] : new byte[] { Sid }));
        byte[] answer = MixedStartReply
            ? Data(0, 1, response)
            : Concat(EnfProtocol.StreamHeader(0, 0, 0), response);
        if (InvalidTail) answer = Concat(answer, new byte[] { 0, 1 });
        Forward(answer, answer.Length);
        for (uint i = (uint)Early; i < Early + AfterReply; i++) Emit(i);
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
    private static int passed, failed;
    internal static void Check(string label, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + label + " " + detail); if (ok) passed++; else failed++; }
    private static AcquisitionRequest Request()
    {
        var r = new AcquisitionRequest { SampleRateHz = 1000000 };
        r.Channels.Add(new ChannelRequest { ChannelId = "CH1" }); return r;
    }
    internal static EnfDevice Open(RaceBoard b)
    {
        var d = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 40 });
        d.Open(); d.Configure(Request()); return d;
    }
    private static double Expected(int i) { return ((short)(1000 + i) + 32768.0) / 65535.0 * 3.3; }
    private static bool Exact(IList<DeviceFrame> frames, params int[] sequences)
    {
        if (frames.Count != sequences.Length) return false;
        for (int j = 0; j < frames.Count; j++)
        {
            var f = frames[j]; int seq = sequences[j];
            if (f.FirstSampleIndex != 16L * seq || f.Channels.Count != 1 || f.Channels[0].Analog.Length != 16) return false;
            for (int i = 0; i < 16; i++)
                if (Math.Abs(f.Channels[0].Analog[i] - Expected(16 * seq + i)) > 1e-12) return false;
        }
        return true;
    }
    private static long Counter(EnfDevice d, string name)
    {
        var p = typeof(EnfDevice).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        return p == null ? -1 : Convert.ToInt64(p.GetValue(d, null));
    }
    private static void OrderedScenario(int early, int afterReply, bool mixed, bool reuse)
    {
        var b = new RaceBoard(early, mixed) { AfterReply = afterReply, ReuseBuffer = reuse };
        var frames = new List<DeviceFrame>();
        using (var d = Open(b))
        using (var tap = new DeviceStreamSource(d, "CH1", 1000000, 1024))
        {
            d.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            int before = d.DatagramsReceived; long bytesBefore = d.BytesReceived; int rxLines = 0;
            d.WireLine += delegate(string text) { if (text.StartsWith("RX ", StringComparison.Ordinal)) rxLines++; };
            d.Start();
            int total = early + afterReply + 3;
            for (uint i = (uint)(early + afterReply); i < total; i++) b.Emit(i);
            int[] seqs = new int[total]; for (int i = 0; i < total; i++) seqs[i] = i;
            string detail = "early=" + early + " after-ack=" + afterReply + " mixed=" + mixed + " reused=" + reuse;
            Check("exact frame order, indices and all sample values", Exact(frames, seqs) && d.SamplesEmitted == 16 * total
                && d.DseqGaps == 0 && d.WireGapSamples == 0, detail);
            double[] samples = tap.Generate(total * 16); bool tapOk = samples.Length == total * 16;
            for (int i = 0; tapOk && i < samples.Length; i++) tapOk = Math.Abs(samples[i] - Expected(i)) < 1e-12;
            Check("pre-subscribed scope ring receives the identical prefix", tapOk && tap.OverflowDroppedSamples == 0, detail);
            int expectedArrivals = total + (mixed ? 0 : 1);
            Check("arrival census and RX log do not count replay twice", d.DatagramsReceived - before == expectedArrivals
                && rxLines == expectedArrivals && d.BytesReceived > bytesBefore, detail);
            d.Stop();
        }
    }
    private static void DuringReplay()
    {
        var b = new RaceBoard(3, false);
        var frames = new List<DeviceFrame>(); Exception injection = null; int added = 0;
        using (var d = Open(b))
        {
            d.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
            {
                frames.Add(e.Frame);
                if (Interlocked.CompareExchange(ref added, 1, 0) != 0) return;
                var t = new Thread(delegate()
                {
                    try
                    {
                        b.Emit(3); b.Emit(4);
                        var send = typeof(EnfDevice).GetMethod("SendCommand", BindingFlags.Instance | BindingFlags.NonPublic);
                        send.Invoke(d, new object[] { EnfProtocol.CmdPing, null, 200, 1 });
                    }
                    catch (Exception ex) { injection = ex; }
                });
                t.IsBackground = true; t.Start();
                if (!t.Join(2000)) injection = new TimeoutException("response blocked behind replay");
            };
            d.Start();
            Check("new arrivals cannot overtake replay", Exact(frames, 0, 1, 2, 3, 4), "frames=" + frames.Count);
            Check("control response during replay remains live without duplicate stale response", injection == null
                && d.StaleResponsesDropped == 0, injection == null ? "" : injection.ToString());
            d.Stop();
        }
    }
    private static void GapAndStaleSid()
    {
        var b = new RaceBoard(0, false); var frames = new List<DeviceFrame>();
        using (var d = Open(b))
        {
            d.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            int malformedLines = 0;
            d.WireLine += delegate(string line) { if (line.Contains("malformed datagram")) malformedLines++; };
            d.Start();
            b.Emit(0); b.Emit(2); b.Emit(2); b.Emit(1); b.Emit(3); b.Emit(4, 7);
            Check("gap/duplicate/out-of-order and foreign SID preserve the indexed samples",
                Exact(frames, 0, 2, 3) && d.DseqGaps == 1 && d.WireGapSamples == 16 && malformedLines == 0,
                "frames=" + frames.Count + " dseq gaps=" + d.DseqGaps + " gap samples=" + d.WireGapSamples);

            d.Stop();
        }
    }
    private static void ForeignSum()
    {
        var b = new RaceBoard(0, false); var frames = new List<DeviceFrame>();
        using (var d = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            d.Open(); d.Configure(Request(), EnfProtocol.TmSum, 4);
            d.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            d.Start(); b.EmitSum(0, 7, 1600); b.EmitSum(0, 1, 4000);
            Check("SUM from another SID is not emitted under the active SID",
                frames.Count == 1 && frames[0].Channels[0].Analog.Length == 1
                && Math.Abs(frames[0].Channels[0].Analog[0] - Expected(0)) < 1e-12);
            d.Stop();
        }
    }
    private static void ReentrantStop()
    {
        var b = new RaceBoard(3, false); int frames = 0; Exception stopError = null;
        using (var d = Open(b))
        {
            d.DataAvailable += delegate
            {
                frames++;
                if (frames == 1) { try { d.Stop(); } catch (Exception ex) { stopError = ex; } }
            };
            bool failedStart = false;
            try { d.Start(); } catch (InvalidOperationException) { failedStart = true; }
            Check("reentrant Stop during first replay callback terminates without later frames",
                failedStart && stopError == null && frames == 1 && d.State != DeviceState.Streaming,
                "frames=" + frames + " state=" + d.State);
        }
    }
    private static void ConcurrentStartIsRefused()
    {
        var b = new RaceBoard(2, false) { StartEntered = new ManualResetEvent(false), AllowResponse = new ManualResetEvent(false) };
        using (var d = Open(b))
        {
            Exception first = null; bool second = false, reconfigure = false;
            var worker = new Thread(delegate() { try { d.Start(); } catch (Exception ex) { first = ex; } });
            worker.IsBackground = true; worker.Start(); bool entered = b.StartEntered.WaitOne(2000);
            try { d.Start(); } catch (InvalidOperationException) { second = true; }
            try { d.Configure(Request()); } catch (InvalidOperationException) { reconfigure = true; }
            b.AllowResponse.Set(); bool joined = worker.Join(3000);
            Check("concurrent START and Configure are refused without corrupting the first run",
                entered && joined && second && reconfigure && first == null && d.State == DeviceState.Streaming,
                first == null ? "" : first.ToString());
            d.Stop();
        }
    }
    private static void Failure(string name, byte status, byte sid, bool empty, bool noReply, bool invalidTail)
    {
        var b = new RaceBoard(2, false) { Status = status, Sid = sid, EmptySid = empty, NoResponse = noReply, InvalidTail = invalidTail };
        using (var d = Open(b))
        {
            int frames = 0, stopsBefore = b.Stops;
            d.DataAvailable += delegate { frames++; };
            bool threw = false;
            try { d.Start(); } catch (Exception) { threw = true; }
            b.Emit(10);
            Check(name + ": failure never publishes staged samples and explicitly stops", threw && frames == 0
                && d.State != DeviceState.Streaming && b.Stops > stopsBefore,
                "state=" + d.State + " frames=" + frames + " stop attempts=" + (b.Stops - stopsBefore));
            // A failed START must not retain the old queue or poison a subsequent run.
            b.Status = EnfProtocol.StOk; b.Sid = 1; b.EmptySid = b.NoResponse = b.InvalidTail = false; b.Early = 0;
            try { d.Configure(Request()); d.Start(); b.Emit(0); }
            catch (Exception ex) { Check(name + ": subsequent run works", false, ex.Message); return; }
            Check(name + ": subsequent run has no old replay", frames == 1 && d.State == DeviceState.Streaming);
            d.Stop();
        }
    }
    private static void Overflow()
    {
        var b = new RaceBoard(4100, false);
        using (var d = Open(b))
        {
            int stops = b.Stops; bool threw = false; string msg = "";
            try { d.Start(); } catch (Exception ex) { threw = true; msg = ex.Message; }
            long dropped = Counter(d, "StartupUnbufferedDatagrams");
            Check("bounded startup overflow fails explicitly and attempts STOP", threw && dropped > 0
                && d.State != DeviceState.Streaming && b.Stops > stops && msg.IndexOf("overflow", StringComparison.OrdinalIgnoreCase) >= 0
                && Counter(d, "StartupBufferedDatagrams") == 4096 && Counter(d, "StartupReplayedDatagrams") == 4096,
                "unbuffered=" + dropped + " state=" + d.State + " " + msg);
        }
        var jumbo = new RaceBoard(3000, false) { Jumbo = true };
        using (var d = Open(jumbo))
        {
            bool threw = false;
            try { d.Start(); } catch (InvalidOperationException) { threw = true; }
            Check("4 MiB payload cap is independently enforced below the packet cap", threw
                && Counter(d, "StartupUnbufferedDatagrams") > 0 && Counter(d, "StartupBufferedDatagrams") < 4096
                && Counter(d, "StartupPeakBytes") <= 4 * 1024 * 1024 && d.State != DeviceState.Streaming,
                "buffered=" + Counter(d, "StartupBufferedDatagrams") + " peak=" + Counter(d, "StartupPeakBytes"));
        }
    }
    private static void Cancellation(bool close)
    {
        var b = new RaceBoard(2, false) { StartEntered = new ManualResetEvent(false), AllowResponse = new ManualResetEvent(false) };
        using (var d = Open(b))
        {
            Exception startError = null, stopError = null; int frames = 0;
            d.DataAvailable += delegate { Interlocked.Increment(ref frames); };
            var start = new Thread(delegate() { try { d.Start(); } catch (Exception ex) { startError = ex; } });
            start.IsBackground = true; start.Start();
            bool entered = b.StartEntered.WaitOne(2000);
            var stop = new Thread(delegate() { try { if (close) d.Close(); else d.Stop(); } catch (Exception ex) { stopError = ex; } });
            stop.IsBackground = true; stop.Start();
            // The cancel request must be registered before the fake board answers.
            bool stopReturnedPrematurely = stop.Join(50);
            b.AllowResponse.Set();
            bool joined = start.Join(3000) && stop.Join(3000);
            Check((close ? "Close" : "Stop") + " during pending START cancels without publishing or resurrecting the run",
                entered && joined && !stopReturnedPrematurely && startError != null && stopError == null
                && frames == 0 && d.State != DeviceState.Streaming && (!close || d.State == DeviceState.Disconnected),
                "entered=" + entered + " joined=" + joined + " frames=" + frames + " state=" + d.State);
        }
    }
    private static void StartFailureContext()
    {
        var b = new RaceBoard(0, false) { Status = EnfProtocol.StParam };
        using (var d = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            d.Open();
            var req = Request(); req.ResolutionBits = 8; req.SampleTimeCyclesX10 = 85;
            d.Configure(req); int configs = b.Configures, stops = b.Stops;
            string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("8-bit START refusal names the verified configuration and unknown internal stage",
                text.Contains("START refused: status 0x03 (bad parameter)")
                && text.Contains("SET_ACQ_CONFIG echo") && text.Contains("8-bit")
                && text.Contains("1000 kS/s") && text.Contains("8.5 c")
                && text.Contains("CH1") && text.Contains("XFER RAW")
                && text.Contains("enf-hw 0.1.0-p1f")
                && text.Contains("internal failure stage is unknown"), text);
            Check("8-bit refusal does not silently change resolution or omit STOP cleanup",
                b.Configures == configs && b.Stops == stops + 1 && d.State == DeviceState.Idle);
        }
        b = new RaceBoard(0, false) { Status = EnfProtocol.StParam };
        using (var d = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            d.Open(); var req = Request(); req.ResolutionBits = 12;
            d.Configure(req, EnfProtocol.TmMinmax, 4); string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("aggregate START refusal retains real mode, K and resolution",
                text.Contains("12-bit") && text.Contains("XFER MINMAX") && text.Contains("\u00f74")
                && text.Contains("internal failure stage is unknown"), text);
        }
        byte[] evidence = {
            (byte)'A', (byte)'S', 1, 7, 2, 8, 0, 0,
            0x03, 0x20, 0, 0, 0x10, 0, 0, 0, 0x1c, 0, 0, 0
        };
        b = new RaceBoard(0, false) { Status = EnfProtocol.StParam, StartBody = evidence };
        using (var d = new EnfDevice(b, b, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            d.Open(); var req = Request(); req.ResolutionBits = 8; d.Configure(req);
            string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("board v1 START diagnostic identifies the reported stage and raw revision/readback",
                text.Contains("board START diagnostic v1") && text.Contains("ADC CFGR.RES readback mismatch")
                && text.Contains("ADC2") && text.Contains("8-bit") && text.Contains("0x2003")
                && text.Contains("actual=0x00000010") && text.Contains("expected=0x0000001C")
                && !text.Contains("internal failure stage is unknown"), text);
        }
        byte[] halEvidence = {
            (byte)'A', (byte)'S', 1, 5, 2, 12, 2, 0,
            0x03, 0x20, 0, 0, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff
        };
        b = new RaceBoard(0, false) { Status = EnfProtocol.StParam, StartBody = halEvidence };
        using (var d = Open(b))
        {
            string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("board HAL failure omits unknown readback and retains the returned status",
                text.Contains("stage=HAL DMA init") && text.Contains("HAL status=2")
                && !text.Contains("CFGR.RES actual="), text);
        }
        byte[] futureStage = (byte[])halEvidence.Clone(); futureStage[3] = 255;
        b = new RaceBoard(0, false) { Status = EnfProtocol.StParam, StartBody = futureStage };
        using (var d = Open(b))
        {
            string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("unknown board stage is shown as an id, not guessed",
                text.Contains("stage=unrecognized stage 255") && !text.Contains("stage=HAL DMA init"), text);
        }
        foreach (byte[] bad in new[] {
            new byte[] { (byte)'A', (byte)'S', 1, 7 },
            new byte[] { (byte)'A', (byte)'S', 3, 7, 2, 8, 0, 0, 3, 32, 0, 0, 16, 0, 0, 0, 28, 0, 0, 0 },
            new byte[] { (byte)'A', (byte)'S', 1, 7, 9, 8, 0, 0, 3, 32, 0, 0, 16, 0, 0, 0, 28, 0, 0, 0 }
        })
        {
            b = new RaceBoard(0, false) { Status = EnfProtocol.StParam, StartBody = bad };
            using (var d = Open(b))
            {
                string text = "";
                try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
                Check("truncated, future-version or invalid board evidence remains unknown",
                    text.Contains("internal failure stage is unknown") && !text.Contains("board START diagnostic v1"), text);
            }
        }
        b = new RaceBoard(0, false) { Status = EnfProtocol.StParam,
            StartBody = new byte[] { (byte)'A', (byte)'S', 2, 7, 2, 8, 0, 0, 3, 32, 0, 0, 16, 0, 0, 0, 28, 0, 0, 0 } };
        using (var d = Open(b))
        {
            string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("v2 unknown substage is identified without guessing a cause",
                text.Contains("board START diagnostic v2: unrecognized substage 0x07")
                && !text.Contains("board START diagnostic v1"), text);
        }
        b = new RaceBoard(0, false) { Status = EnfProtocol.StBusy, StartBody = evidence };
        using (var d = Open(b))
        {
            string text = "";
            try { d.Start(); } catch (InvalidOperationException ex) { text = ex.Message; }
            Check("other START statuses keep their distinct meaning",
                text.Contains("status 0x05") && text.Contains("busy")
                && !text.Contains("bad parameter"), text);
        }
    }
    private static void PendingFailureCleanup()
    {
        var b = new RaceBoard(1, false) { Status = EnfProtocol.StParam };
        using (var d = Open(b))
        {
            b.StopEntered = new ManualResetEvent(false); b.AllowStopResponse = new ManualResetEvent(false);
            Exception originalError = null, startError = null, configError = null;
            var first = new Thread(delegate() { try { d.Start(); } catch (Exception ex) { originalError = ex; } });
            first.IsBackground = true; first.Start(); bool entered = b.StopEntered.WaitOne(2000);
            var again = new Thread(delegate() { try { d.Start(); } catch (Exception ex) { startError = ex; } });
            var configure = new Thread(delegate() { try { d.Configure(Request()); } catch (Exception ex) { configError = ex; } });
            again.IsBackground = configure.IsBackground = true; again.Start(); configure.Start();
            bool startPrompt = again.Join(100), configPrompt = configure.Join(100);
            b.AllowStopResponse.Set(); bool firstJoined = first.Join(3000), secondJoined = again.Join(3000), configJoined = configure.Join(3000);
            Check("failed START retains exclusive ownership until best-effort STOP cleanup finishes",
                entered && firstJoined && secondJoined && configJoined && startPrompt && configPrompt
                && originalError != null && startError is InvalidOperationException && configError is InvalidOperationException
                && b.Starts == 1 && d.State == DeviceState.Idle,
                "entered=" + entered + " prompt=" + startPrompt + "/" + configPrompt + " starts=" + b.Starts + " state=" + d.State);
        }
    }
    private static void FailedStartCannotRearmUnknownBoard()
    {
        var b = new RaceBoard(0, false) { NoResponse = true };
        using (var d = Open(b))
        {
            b.NoStopResponse = true; bool failed = false, refused = false;
            try { d.Start(); } catch (Exception) { failed = true; }
            bool idle = d.State == DeviceState.Idle; int startsAfterFailure = b.Starts;
            try { d.Start(); } catch (InvalidOperationException) { refused = true; }
            catch (Exception) { }
            b.NoResponse = b.NoStopResponse = false;
            bool recovered = true;
            try { d.Configure(Request()); } catch (Exception) { recovered = false; }
            Check("unconfirmed START and STOP cannot leave a reusable armed host",
                failed && idle && refused && startsAfterFailure > 0 && b.Starts == startsAfterFailure && recovered && d.State == DeviceState.Armed,
                "failed=" + failed + " idle=" + idle + " refused=" + refused + " starts=" + b.Starts + " recovered=" + recovered);
        }
    }
    private static void DuplicateStopMustNotOutliveItsEpoch()
    {
        var b = new RaceBoard(0, false);
        using (var d = Open(b))
        {
            d.Start(); int before = b.Stops;
            b.StopEntered = new ManualResetEvent(false);
            b.AllowStopResponse = new ManualResetEvent(false);
            b.HeldStopOrdinal = before + 2;
            b.HeldStopEntered = new ManualResetEvent(false);
            b.AllowHeldStopResponse = new ManualResetEvent(false);
            Exception firstError = null, duplicateError = null, configError = null;
            var first = new Thread(delegate() { try { d.Stop(); } catch (Exception ex) { firstError = ex; } });
            var duplicate = new Thread(delegate() { try { d.Stop(); } catch (Exception ex) { duplicateError = ex; } });
            first.IsBackground = duplicate.IsBackground = true;
            first.Start(); bool entered = b.StopEntered.WaitOne(2000);
            duplicate.Start();
            bool duplicatePrompt = duplicate.Join(500);
            bool queued = SpinWait.SpinUntil(delegate { return d.CommandQueueDepth >= 2; }, 500);
            b.AllowStopResponse.Set();
            bool firstJoined = first.Join(3000);
            bool oldStopInFlight = b.HeldStopEntered.WaitOne(500);
            bool configureQueuedBehindOldStop = false;
            Thread configure = null;
            if (oldStopInFlight)
            {
                configure = new Thread(delegate() { try { d.Configure(Request()); } catch (Exception ex) { configError = ex; } });
                configure.IsBackground = true; configure.Start();
                configureQueuedBehindOldStop = SpinWait.SpinUntil(delegate { return d.CommandQueueDepth >= 2; }, 1000);
            }
            b.AllowHeldStopResponse.Set();
            bool duplicateJoined = duplicate.Join(3000);
            bool configureJoined = configure == null || configure.Join(3000);
            // On the old implementation the held second STOP is demonstrably
            // still in flight after the first STOP has already returned Idle,
            // and a new Configure can enter its command queue behind it. This
            // assertion requires the duplicate to be refused, not merely to
            // rely on timing between response delivery and state cleanup.
            Check("overlapping STOP cannot issue an old command into a later epoch",
                entered && firstJoined && duplicateJoined && configureJoined && duplicatePrompt
                && !queued && !oldStopInFlight && !configureQueuedBehindOldStop
                && firstError == null && duplicateError is InvalidOperationException
                && configError == null && b.Stops == before + 1 && d.State == DeviceState.Idle,
                "entered=" + entered + " prompt=" + duplicatePrompt + " queued=" + queued
                + " oldInFlightAfterFirst=" + oldStopInFlight + " configureQueued=" + configureQueuedBehindOldStop
                + " stopWrites=" + (b.Stops - before));
        }
    }
    private static void StopLeaseAndCloseInterleavings()
    {
        var b = new RaceBoard(0, false);
        using (var d = Open(b))
        {
            // Model the narrow post-response cleanup window deterministically:
            // no wall-clock scheduling assumptions. The field is only touched
            // by this fixture and is restored before any real operation.
            var lease = typeof(EnfDevice).GetField("_stopping", BindingFlags.Instance | BindingFlags.NonPublic);
            bool startRefused = false, configureRefused = false, openRefused = false;
            lease.SetValue(d, true);
            try { d.Start(); } catch (InvalidOperationException) { startRefused = true; }
            lease.SetValue(d, false);
            if (!startRefused && d.State == DeviceState.Streaming) { d.Stop(); d.Configure(Request()); }
            d.Start(); d.Stop();
            lease.SetValue(d, true);
            try { d.Configure(Request()); } catch (InvalidOperationException) { configureRefused = true; }
            lease.SetValue(d, false);
            d.Close();
            lease.SetValue(d, true);
            try { d.Open(); } catch (InvalidOperationException) { openRefused = true; }
            lease.SetValue(d, false);
            if (!openRefused && d.State != DeviceState.Disconnected) d.Close();
            d.Open(); d.Configure(Request());
            Check("STOP cleanup lease blocks new Open, Configure and START until released",
                startRefused && configureRefused && openRefused && d.State == DeviceState.Armed);
        }
        var closing = new RaceBoard(0, false);
        using (var d = Open(closing))
        {
            d.Start(); int before = closing.Stops;
            closing.StopEntered = new ManualResetEvent(false);
            closing.AllowStopResponse = new ManualResetEvent(false);
            Exception closeError = null;
            var close = new Thread(delegate() { try { d.Close(); } catch (Exception ex) { closeError = ex; } });
            close.IsBackground = true; close.Start(); bool entered = closing.StopEntered.WaitOne(2000);
            bool refused = false;
            var extra = new Thread(delegate() { try { d.Stop(); } catch (InvalidOperationException) { refused = true; } catch (Exception) { } });
            extra.IsBackground = true; extra.Start(); bool prompt = extra.Join(500);
            closing.AllowStopResponse.Set(); bool joined = close.Join(3000), extraJoined = extra.Join(3000);
            Check("Close in flight rejects an extra STOP rather than queueing it after close",
                entered && refused && prompt && joined && extraJoined && closeError == null && closing.Stops == before + 1
                && d.State == DeviceState.Disconnected,
                "entered=" + entered + " prompt=" + prompt + " refused=" + refused + " stopWrites=" + (closing.Stops - before));
        }
        var pendingStop = new RaceBoard(0, false);
        using (var d = Open(pendingStop))
        {
            d.Start(); int before = pendingStop.Stops;
            pendingStop.StopEntered = new ManualResetEvent(false);
            pendingStop.AllowStopResponse = new ManualResetEvent(false);
            Exception stopError = null, closeError = null;
            var stop = new Thread(delegate() { try { d.Stop(); } catch (Exception ex) { stopError = ex; } });
            var close = new Thread(delegate() { try { d.Close(); } catch (Exception ex) { closeError = ex; } });
            stop.IsBackground = close.IsBackground = true; stop.Start(); bool entered = pendingStop.StopEntered.WaitOne(2000);
            close.Start(); bool closeWaited = !close.Join(100);
            pendingStop.AllowStopResponse.Set();
            bool stopped = stop.Join(3000), closed = close.Join(3000);
            bool reopened = true;
            try { d.Open(); d.Configure(Request()); } catch (Exception) { reopened = false; }
            Check("Close still completes its blind STOP after a pending STOP and permits later reopen",
                entered && closeWaited && stopped && closed && stopError == null && closeError == null
                && pendingStop.Stops >= before + 3 /* STOP, close blind STOP, reopen blind STOP */
                && reopened && d.State == DeviceState.Armed,
                "entered=" + entered + " waited=" + closeWaited + " stopped=" + stopped + " closed=" + closed + " reopened=" + reopened);
        }
    }
    private static void PendingConfiguration()
    {
        var b = new RaceBoard(0, false);
        using (var d = Open(b))
        {
            b.ConfigureEntered = new ManualResetEvent(false); b.AllowConfigureResponse = new ManualResetEvent(false);
            Exception configureError = null, startError = null, secondError = null;
            var first = new Thread(delegate() { try { d.Configure(Request()); } catch (Exception ex) { configureError = ex; } });
            first.IsBackground = true; first.Start(); bool entered = b.ConfigureEntered.WaitOne(2000);
            var second = new Thread(delegate() { try { d.Configure(Request()); } catch (Exception ex) { secondError = ex; } });
            var start = new Thread(delegate() { try { d.Start(); } catch (Exception ex) { startError = ex; } });
            second.IsBackground = start.IsBackground = true; second.Start(); start.Start();
            bool secondPrompt = second.Join(100), startPrompt = start.Join(100);
            b.AllowConfigureResponse.Set();
            bool j1 = first.Join(3000), j2 = second.Join(3000), j3 = start.Join(3000); bool joined = j1 && j2 && j3;
            Check("START and another Configure are promptly refused while Configure is in flight",
                entered && joined && secondPrompt && startPrompt && configureError == null
                && secondError is InvalidOperationException && startError is InvalidOperationException
                && b.Starts == 0 && d.State == DeviceState.Armed,
                "entered=" + entered + " joined=" + joined + " prompt=" + secondPrompt + "/" + startPrompt + " state=" + d.State);
            if (d.State == DeviceState.Streaming) d.Stop();
        }
        var failed = new RaceBoard(0, false);
        using (var d = Open(failed))
        {
            failed.NoConfigureResponse = true; bool threw = false, startRefused = false;
            try { d.Configure(Request()); } catch (Exception) { threw = true; }
            try { d.Start(); } catch (InvalidOperationException) { startRefused = true; }
            bool idle = d.State == DeviceState.Idle;
            failed.NoConfigureResponse = false; bool recovered = true;
            try { d.Configure(Request()); } catch (Exception) { recovered = false; }
            Check("unconfirmed SET invalidates the prior armed config until a successful reconfigure",
                threw && startRefused && idle && failed.Starts == 0 && recovered && d.State == DeviceState.Armed,
                "threw=" + threw + " startRefused=" + startRefused + " idle=" + idle + " starts=" + failed.Starts);
        }
        var closing = new RaceBoard(0, false);
        using (var d = Open(closing))
        {
            closing.ConfigureEntered = new ManualResetEvent(false); closing.AllowConfigureResponse = new ManualResetEvent(false);
            Exception configError = null, closeError = null;
            var configure = new Thread(delegate() { try { d.Configure(Request()); } catch (Exception ex) { configError = ex; } });
            configure.IsBackground = true; configure.Start(); bool entered = closing.ConfigureEntered.WaitOne(2000);
            var close = new Thread(delegate() { try { d.Close(); } catch (Exception ex) { closeError = ex; } });
            close.IsBackground = true; close.Start(); bool closedBeforeRelease = close.Join(100);
            closing.AllowConfigureResponse.Set();
            bool jc = configure.Join(3000), js = close.Join(3000); bool joined = jc && js;
            Check("Close cancels in-flight Configure without resurrecting an armed host",
                entered && joined && !closedBeforeRelease && configError is InvalidOperationException
                && closeError == null && d.State == DeviceState.Disconnected,
                "entered=" + entered + " joined=" + joined + " configError=" + (configError == null ? "none" : configError.GetType().Name) + " state=" + d.State);
        }
    }
    private static void HostAggregateLimit()
    {
        var b = new RaceBoard(0, false);
        using (var d = Open(b))
        {
            int before = b.Configures; bool rejected = false;
            try { d.Configure(Request(), EnfProtocol.TmAvg, 2049); }
            catch (ArgumentException ex) { rejected = ex.Message.Contains("2048"); }
            Check("host rejects K=2049 before sending SET_ACQ_CONFIG without invalidating the existing config", rejected && b.Configures == before && d.State == DeviceState.Armed);
            bool accepted = true;
            try { d.Configure(Request(), EnfProtocol.TmAvg, 2048); }
            catch (Exception) { accepted = false; }
            Check("host permits the aggregate K=2048 boundary", accepted && b.Configures == before + 1);
        }
    }
    public static int Main(string[] args)
    {
        if (args.Length != 0) throw new ArgumentException("No arguments accepted.");
        OrderedScenario(0, 0, false, false);
        OrderedScenario(5, 3, false, false);
        OrderedScenario(1, 0, true, false);
        OrderedScenario(12, 4, false, true);
        DuringReplay(); GapAndStaleSid(); ForeignSum(); ReentrantStop(); ConcurrentStartIsRefused();
        Failure("rejected START", EnfProtocol.StParam, 1, false, false, false);
        Failure("zero SID", EnfProtocol.StOk, 0, false, false, false);
        Failure("missing SID", EnfProtocol.StOk, 1, true, false, false);
        Failure("timeout", EnfProtocol.StOk, 1, false, true, false);
        Failure("malformed mixed response", EnfProtocol.StOk, 1, false, false, true);
        Overflow(); Cancellation(false); Cancellation(true); HostAggregateLimit(); ScopeStagingTests.Run(); PendingConfiguration(); StartFailureContext(); PendingFailureCleanup(); FailedStartCannotRearmUnknownBoard(); DuplicateStopMustNotOutliveItsEpoch(); StopLeaseAndCloseInterleavings();
        Console.WriteLine("START transport + tap probe: " + passed + " passed / " + failed + " failed (synthetic, not a board)");
        return failed == 0 ? 0 : 1;
    }
}
