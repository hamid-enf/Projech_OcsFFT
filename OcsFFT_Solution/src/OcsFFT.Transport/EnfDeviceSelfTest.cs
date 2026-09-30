// =====================================================================
// ENF OcsFFT — Transport / EnfDeviceSelfTest.cs
// ---------------------------------------------------------------------------
// R248 (P1 UI, phase 2): the ENF device backend, end-to-end against a
// scripted FAKE board — the C# sibling of the Python benchsim. The fake
// is an ITransport that decodes ENF-CTL frames (EnfProtocol.TryDecodeFrame)
// and answers on a direct datagram source, exactly the way the real board
// does: commands in on serial, EVERYTHING back on UDP — including the
// control responses. The scenario scripts mirror the proven board rounds:
//
//   * Open: blind STOP (a leftover session) -> SET_NET (aim the stream
//     at this PC — the bench default 192.168.137.1:50000) -> PING ->
//     GET_INFO -> caps
//   * Configure: the SET frame's PAYLOAD must be the golden bytes; the
//     echo is verified by checksum AND values; a corrupted echo refuses
//   * Start/Stop: sid capture, finals reconciliation, the idle no-op
//   * Data: golden ramp datagrams -> volts frames in index order; a dseq
//     gap is counted; STATS is surfaced
//   * Close: the blind STOP always goes out, even from Idle
//   * Unreachable: a silent board makes Open throw (never hang)
//
// Registered via SelfTest.RegisterExternal (Core never references
// Transport; the runners compose).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Transport
{
    public static class EnfDeviceSelfTest
    {
        public static void Run()
        {
            SelfTest.Section("Transport/ENF device (R248)");

            // ---- the builders reproduce the golden response datagram -------
            // StreamHeader(sid 0, flags 0, dseq 0) + CTL_RESPONSE chunk must
            // equal the twin's RESPDG golden byte-for-byte.
            byte[] respDg = EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 0),
                EnfProtocol.CtlResponseChunk((byte)(EnfProtocol.CmdPing | 0x80), 0x07,
                    EnfProtocol.StOk,
                    EnfTestBytes.Concat(EnfTestBytes.U32(123456), Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1e"))));
            SelfTest.Check(Hex(respDg) ==
                "454E46530100000000000000FD170081070040E20100656E662D687720302E312E302D703165",
                "builders: header+chunk reproduce the golden response datagram",
                Hex(respDg));

            // ---- the SET_NET payload builder -----------------------------------
            // enf_ctl.c law: 6 bytes = the IPv4 address in dot order + the
            // port LITTLE-endian (payload[4] | payload[5]<<8).
            SelfTest.Check(Hex(EnfProtocol.SetNetPayload("192.168.137.1", 50000))
                == "C0A8890150C3",
                "builders: SET_NET payload 192.168.137.1:50000 -> C0 A8 89 01 50 C3 (dot-order IP + port LE)",
                Hex(EnfProtocol.SetNetPayload("192.168.137.1", 50000)));

            // ---- the happy-path scenario --------------------------------------
            var fake = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                SelfTest.Check(device.State == DeviceState.Idle, "open -> Idle");
                SelfTest.Check(device.Capabilities != null
                    && device.Capabilities.Firmware == "enf-hw 0.1.0-p1e"
                    && device.Capabilities.Model.Contains("STM32H743")
                    && device.Capabilities.Channels.Count == 1
                    && device.Capabilities.Channels[0].Id == "CH1"
                    && device.Capabilities.Channels[0].Profile.Unit == "V"
                    && device.Capabilities.MaxSampleRateHz == 1600000.0,
                    "capabilities from GET_INFO (fw, model, CH1/V, 1.6 MHz cap)");
                SelfTest.Check(fake.CommandCount(EnfProtocol.CmdStop) >= 1,
                    "open sent the blind STOP first (the leftover-session law)");
                List<byte> openSequence = fake.CommandSequence();
                SelfTest.Check(openSequence.Count >= 4
                    && openSequence[0] == EnfProtocol.CmdStop
                    && openSequence[1] == EnfProtocol.CmdSetNet
                    && openSequence[2] == EnfProtocol.CmdPing
                    && openSequence[3] == EnfProtocol.CmdGetInfo,
                    "open = blind STOP -> SET_NET (aim the stream at us) -> PING -> GET_INFO");
                byte[] netPayload;
                byte netSeq;
                SelfTest.Check(fake.LastPayloadOf(EnfProtocol.CmdSetNet,
                        out netPayload, out netSeq)
                    && Hex(netPayload) == "C0A8890150C3",
                    "SET_NET carries the bench default destination 192.168.137.1:50000",
                    netPayload == null ? "no SET_NET seen" : Hex(netPayload));

                var request = new AcquisitionRequest();
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                request.SampleRateHz = 1000000;
                device.Configure(request);
                SelfTest.Check(device.State == DeviceState.Armed, "configure -> Armed");
                byte[] setPayload;
                byte seq;
                SelfTest.Check(fake.LastPayloadOf(EnfProtocol.CmdSetAcqConfig, out setPayload, out seq)
                    && Hex(setPayload) == "100101110110120440420F00130100140100",
                    "configure sent the golden SET_ACQ_CONFIG payload", 
                    setPayload == null ? "no SET seen" : Hex(setPayload));

                var frames = new List<DeviceFrame>();
                device.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                {
                    lock (frames) frames.Add(e.Frame);
                };

                device.Start();
                SelfTest.Check(device.State == DeviceState.Streaming, "start -> Streaming");

                // The session's datagram series: data 0, data 1, [2 LOST],
                // data 3 (the one gap), then STATS on 4. STATS rides the
                // session dseq too (the twin's captured STATS golden is
                // sid 3 / dseq 7) — an out-of-sequence stats push would
                // count a SECOND gap and the gap check would lie.
                fake.PushData(DatagramWithDseq(0));
                fake.PushData(DatagramWithDseq(1));
                fake.PushData(DatagramWithDseq(3));
                fake.PushStats(4);
                // Both artifacts land on the drainer thread, one datagram at
                // a time: wait for the 3 frames AND the surfaced STATS before
                // asserting anything (frames-first would race the stats push;
                // FIFO order means the gap was counted before the stats).
                WaitFor(delegate
                {
                    int frameCount;
                    lock (frames) frameCount = frames.Count;
                    return frameCount >= 3 && device.LastStats != null;
                }, 5000);

                SelfTest.Check(frames.Count == 3, "three frames arrived",
                    frames.Count.ToString(CultureInfo.InvariantCulture));
                if (frames.Count == 3)
                {
                    SelfTest.Check(frames[0].FirstSampleIndex == 0
                        && frames[1].FirstSampleIndex == 16
                        && frames[2].FirstSampleIndex == 32
                        && frames[0].SampleRateHz == 1000000.0,
                        "frames in FirstSampleIndex order (0/16/32) at the requested rate");
                    SelfTest.Check(frames[0].Channels[0].ChannelId == "CH1"
                        && frames[0].Channels[0].Unit == "V"
                        && frames[0].Channels[0].Analog.Length == 16
                        && frames[0].Channels[0].Analog[0] == 0.0
                        && Math.Abs(frames[0].Channels[0].Analog[1]
                            - EnfVolts.ToVolts(-28672, 3.3)) < 1e-12,
                        "analog values in VOLTS (rail 0.0, second sample exact)");
                }
                SelfTest.Check(device.DseqGaps == 1,
                    "the dseq gap (0,1,3) is counted — never silent",
                    device.DseqGaps.ToString(CultureInfo.InvariantCulture));
                SelfTest.Check(device.LastStats != null
                    && device.LastStats.Produced == 440000u
                    && device.LastStats.Dropped == 1000u,
                    "STATS surfaced (produced 440000, dropped 1000)");
                SelfTest.Check(device.DatagramsReceived >= 10,
                    "every arriving datagram is counted (the open-wire diagnostic)",
                    device.DatagramsReceived.ToString(CultureInfo.InvariantCulture));

                device.Stop();
                SelfTest.Check(device.State == DeviceState.Idle, "stop -> Idle");
                SelfTest.Check(device.LastFinals.Valid
                    && device.LastFinals.Produced == 440000u
                    && device.LastFinals.Sent == 439000u
                    && device.LastFinals.Dropped == 1000u,
                    "finals reconciled from the STOP response");
                int stopsSeen = fake.CommandCount(EnfProtocol.CmdStop);
                device.Stop();
                SelfTest.Check(fake.CommandCount(EnfProtocol.CmdStop) == stopsSeen,
                    "stop when idle is a no-op (no duplicate command)");

                device.Close();
                SelfTest.Check(device.State == DeviceState.Disconnected, "close -> Disconnected");
                SelfTest.Check(fake.CommandCount(EnfProtocol.CmdStop) == stopsSeen + 1,
                    "close ALWAYS blind-stops (the closing law), even from Idle");
            }

            // ---- the unreachable board: Open throws, never hangs -------------
            var silent = new FakeEnfBoard { Silent = true };
            using (EnfDevice device = new EnfDevice(silent, silent.Source,
                new EnfDeviceOptions { CommandTimeoutMs = 60 }))
            {
                bool threw = false;
                string thrownMessage = "";
                try { device.Open(); }
                catch (Exception ex) { threw = true; thrownMessage = ex.Message; }
                SelfTest.Check(threw, "a silent board makes Open throw (no hang)");
                SelfTest.Check(threw
                    && thrownMessage.Contains("0 UDP datagram(s) received since open")
                    && thrownMessage.Contains("receive-pump errors: 0"),
                    "the timeout carries its wire diagnostics (nothing arrived, the pump healthy)",
                    thrownMessage);
                SelfTest.Check(device.State == DeviceState.Disconnected,
                    "a failed Open leaves the device Disconnected");
            }

            // ---- the corrupted echo: Configure refuses ------------------------
            var liar = new FakeEnfBoard { CorruptEcho = true };
            using (EnfDevice device = new EnfDevice(liar, liar.Source, null))
            {
                device.Open();
                var request = new AcquisitionRequest();
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                request.SampleRateHz = 200000;
                bool refused = false;
                try { device.Configure(request); }
                catch (InvalidOperationException) { refused = true; }
                SelfTest.Check(refused,
                    "a corrupted SET echo is refused (checksum+values law)");
                SelfTest.Check(device.State == DeviceState.Idle,
                    "a refused configure leaves the device Idle");
            }
        }

        // ------------------------------------------------------------------
        // helpers
        // ------------------------------------------------------------------

        private static void WaitFor(Func<bool> condition, int timeoutMs)
        {
            long deadline = DateTime.UtcNow.Ticks + timeoutMs * TimeSpan.TicksPerMillisecond;
            while (DateTime.UtcNow.Ticks < deadline)
            {
                if (condition()) return;
                Thread.Sleep(5);
            }
        }

        /// <summary>The golden ramp datagram (sid 1 — the fake's session),
        /// with a caller-chosen DSEQ.</summary>
        private static byte[] DatagramWithDseq(uint dseq)
        {
            byte[] dgram = Unhex(
                "454E4653010301000000000040E2010000000000" +
                "0020000080009000A000B000C000D000E000F000000010002000300040005000600070");
            dgram[5] = 0x01;            // the golden carries sid 3; the fake runs sid 1
            dgram[8] = (byte)(dseq & 0xFF);
            dgram[9] = (byte)((dseq >> 8) & 0xFF);
            dgram[10] = (byte)((dseq >> 16) & 0xFF);
            dgram[11] = (byte)((dseq >> 24) & 0xFF);
            return dgram;
        }

        private static string Hex(byte[] data)
        {
            var sb = new StringBuilder(data.Length * 2);
            for (int i = 0; i < data.Length; i++)
            {
                sb.Append(data[i].ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static byte[] Unhex(string hex)
        {
            byte[] data = new byte[hex.Length / 2];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = byte.Parse(hex.Substring(i * 2, 2),
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            return data;
        }
    }

    // ====================================================================
    // Byte helpers shared by the test class AND the fake board — both sides
    // build the same datagrams, and the golden comparison only means
    // something when they share one builder. (Internal, not private: the
    // two classes are siblings in this file, and a private helper of one
    // is invisible to the other — the R248-2 build lesson.)
    // ====================================================================
    internal static class EnfTestBytes
    {
        internal static byte[] Concat(params byte[][] parts)
        {
            int total = 0;
            for (int i = 0; i < parts.Length; i++) total += parts[i].Length;
            byte[] result = new byte[total];
            int p = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                Buffer.BlockCopy(parts[i], 0, result, p, parts[i].Length);
                p += parts[i].Length;
            }
            return result;
        }

        internal static byte[] U32(uint v)
        {
            return new[]
            {
                (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF),
                (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF)
            };
        }
    }

    // ====================================================================
    // The fake board: an ITransport (the command plane) that decodes
    // ENF-CTL frames and answers on its direct datagram source (the stream
    // plane) — commands in on "serial", EVERYTHING back on "UDP", including
    // control responses. Responses are pushed from threadpool threads like
    // real UDP arrivals, so the device's wait/notify path is exercised.
    // ====================================================================
    internal sealed class FakeEnfBoard : ITransport
    {
        private readonly object _gate = new object();
        private readonly List<byte[]> _frames = new List<byte[]>();
        private byte[] _rxBuffer = new byte[0];
        private uint _dseq;
        public bool Silent;
        public bool CorruptEcho;
        public readonly DirectDatagramSource Source = new DirectDatagramSource();

        public string Description { get { return "fake ENF board"; } }
        public bool IsOpen { get; private set; }
        public int BytesAvailable { get { return 0; } }
        public bool Dtr { get; set; }
        public bool Rts { get; set; }

        public void Open() { IsOpen = true; }
        public void Close() { IsOpen = false; }
        public int Read(byte[] buffer, int offset, int count) { return 0; }
        public void PurgeBuffers() { }

        public void Write(byte[] buffer, int offset, int count)
        {
            if (count <= 0) return;
            byte[] chunk = new byte[count];
            Buffer.BlockCopy(buffer, offset, chunk, 0, count);
            lock (_gate)
            {
                byte[] merged = new byte[_rxBuffer.Length + chunk.Length];
                Buffer.BlockCopy(_rxBuffer, 0, merged, 0, _rxBuffer.Length);
                Buffer.BlockCopy(chunk, 0, merged, _rxBuffer.Length, chunk.Length);
                _rxBuffer = merged;
                DrainFrames();
            }
        }

        private void DrainFrames()
        {
            while (_rxBuffer.Length >= 10)
            {
                int len = _rxBuffer[6] | (_rxBuffer[7] << 8);
                if (_rxBuffer.Length < 10 + len) return;
                byte[] frame = new byte[10 + len];
                Buffer.BlockCopy(_rxBuffer, 0, frame, 0, frame.Length);
                byte[] rest = new byte[_rxBuffer.Length - frame.Length];
                Buffer.BlockCopy(_rxBuffer, frame.Length, rest, 0, rest.Length);
                _rxBuffer = rest;
                _frames.Add(frame);
                HandleFrame(frame);
            }
        }

        private void HandleFrame(byte[] frame)
        {
            byte cmd;
            byte seq;
            byte[] payload;
            if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload))
            {
                return;             // not a frame we recognise — ignored
            }
            if (Silent) return;    // a dead board answers nothing at all
            switch (cmd)
            {
                case EnfProtocol.CmdPing:
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(EnfTestBytes.U32(123456), Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1e")));
                    break;
                case EnfProtocol.CmdGetInfo:
                    Respond(cmd, seq, EnfProtocol.StOk, EnfTestBytes.Concat(
                        EnfProtocol.Tlv(EnfProtocol.TagBoardId,
                            Encoding.ASCII.GetBytes("ENF-H743")),
                        EnfProtocol.Tlv(EnfProtocol.TagFwVersion,
                            Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1e")),
                        EnfProtocol.Tlv(EnfProtocol.TagAdcCount, new byte[] { 3 }),
                        EnfProtocol.Tlv(EnfProtocol.TagHwCaps, new byte[] { 0x0F }),
                        EnfProtocol.Tlv(EnfProtocol.TagSdramBytes, EnfTestBytes.U32(32 * 1024 * 1024))));
                    break;
                case EnfProtocol.CmdSetAcqConfig:
                {
                    byte[] echo = payload;
                    if (CorruptEcho && echo.Length > 4)
                    {
                        echo = (byte[])echo.Clone();
                        echo[2] ^= 0x01;        // a value byte inside the TLV span
                    }
                    ushort ck = EnfProtocol.Crc16(echo, 0, echo.Length);
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, echo));
                    break;
                }
                case EnfProtocol.CmdStart:
                    Respond(cmd, seq, EnfProtocol.StOk, new byte[] { 1 });
                    lock (_gate) _dseq = 0;
                    break;
                case EnfProtocol.CmdSetNet:
                {
                    // enf_ctl.c law: the payload length MUST be 6 (else
                    // ST_BAD_LEN), the port non-zero (else ST_PARAM); the
                    // answer echoes the new destination as TLV 0x06.
                    if (payload.Length != 6)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    }
                    else if (payload[4] == 0 && payload[5] == 0)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                    }
                    else
                    {
                        Respond(cmd, seq, EnfProtocol.StOk,
                            EnfProtocol.Tlv(EnfProtocol.TagNetDest, payload));
                    }
                    break;
                }
                case EnfProtocol.CmdStop:
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(EnfTestBytes.U32(440000), EnfTestBytes.U32(439000), EnfTestBytes.U32(1000)));
                    break;
            }
        }

        private void Respond(byte cmd, byte seq, byte status, byte[] body)
        {
            byte respCmd = (byte)(cmd | 0x80);   // the response mirrors cmd | 0x80
            byte[] dgram = EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, _dseq++),
                EnfProtocol.CtlResponseChunk(respCmd, seq, status, body));
            Source.Raise(dgram);
        }

        /// <summary>Test-side: push a data datagram "from the board".</summary>
        public void PushData(byte[] dgram) { Source.Raise(dgram); }

        /// <summary>Test-side: push a STATS datagram "from the board" with
        /// an explicit dseq — STATS rides the SESSION's dseq series (the
        /// twin's captured STATS golden is sid 3 / dseq 7), so the test must
        /// place it in the sequence deliberately.</summary>
        public void PushStats(uint dseq)
        {
            byte[] dgram = EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, dseq),
                EnfProtocol.Chunk(EnfProtocol.ChStats,
                    EnfTestBytes.Concat(EnfTestBytes.U32(440000), EnfTestBytes.U32(439000), EnfTestBytes.U32(1000), EnfTestBytes.U32(5))));
            Source.Raise(dgram);
        }

        public int CommandCount(byte cmd)
        {
            lock (_gate)
            {
                int n = 0;
                foreach (byte[] frame in _frames)
                {
                    if (frame.Length >= 5 && frame[4] == cmd) n++;
                }
                return n;
            }
        }

        /// <summary>The command bytes in the order they arrived on the
        /// wire — for order-sensitive laws (STOP before SET_NET before
        /// PING).</summary>
        public List<byte> CommandSequence()
        {
            lock (_gate)
            {
                var cmds = new List<byte>();
                foreach (byte[] frame in _frames)
                {
                    if (frame.Length >= 5) cmds.Add(frame[4]);
                }
                return cmds;
            }
        }

        public bool LastPayloadOf(byte cmd, out byte[] payload, out byte seq)
        {
            payload = null;
            seq = 0;
            lock (_gate)
            {
                for (int i = _frames.Count - 1; i >= 0; i--)
                {
                    if (_frames[i].Length >= 5 && _frames[i][4] == cmd)
                    {
                        int len = _frames[i][6] | (_frames[i][7] << 8);
                        payload = new byte[len];
                        Buffer.BlockCopy(_frames[i], 8, payload, 0, len);
                        seq = _frames[i][5];
                        return true;
                    }
                }
            }
            return false;
        }

        public void Dispose() { }
    }

    /// <summary>The test-side stream plane: pushes arrive on a threadpool
    /// thread (the thread-hop is the point — the device must be safe off
    /// its caller's thread), but in STRICT arrival order: one drainer at
    /// a time, exactly like the production UDP receive loop's single
    /// thread. A naive per-datagram QueueUserWorkItem lets the scheduler
    /// reorder two concurrent handlers — a race the real wire cannot
    /// produce, and one that would flip this battery's dseq accounting.</summary>
    internal sealed class DirectDatagramSource : IEnfDatagramSource
    {
        private readonly object _gate = new object();
        private readonly Queue<byte[]> _queue = new Queue<byte[]>();
        private bool _draining;

        public event Action<byte[]> DatagramReceived;
        public int ReceiveErrors { get { return 0; } }   // the direct source never errors
        public void Start() { }
        public void Stop() { }
        public void Dispose() { }

        public void Raise(byte[] dgram)
        {
            lock (_gate)
            {
                _queue.Enqueue(dgram);
                if (_draining) return;   // the running drainer picks it up
                _draining = true;
            }
            ThreadPool.QueueUserWorkItem(delegate { Drain(); });
        }

        private void Drain()
        {
            while (true)
            {
                byte[] dgram;
                lock (_gate)
                {
                    if (_queue.Count == 0)
                    {
                        _draining = false;
                        return;
                    }
                    dgram = _queue.Dequeue();
                }
                Action<byte[]> handler = DatagramReceived;
                if (handler != null)
                {
                    try { handler(dgram); }
                    catch (Exception) { }   // a bad consumer never kills the pump
                }
            }
        }
    }
}
