// Product EnfDevice integration assertions; fake command plane + real C fixture.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " " + detail);
        if (ok) pass++; else fail++;
    }
    private static List<WireSession> ReadSessions(string path)
    {
        var sessions = new List<WireSession>();
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            if (new string(r.ReadChars(4)) != "EWF1") throw new Exception("invalid C fixture");
            uint count = r.ReadUInt32();
            for (int i = 0; i < count; i++)
            {
                var s = new WireSession { Bits = r.ReadByte(), Mask = r.ReadByte(), UnalignedChannel = r.ReadByte(),
                    UnalignedIndex = r.ReadUInt32(), Total = r.ReadUInt32() };
                int packets = r.ReadUInt16();
                for (int p = 0; p < packets; p++) { int n = r.ReadUInt16(); var data = r.ReadBytes(n); if (data.Length != n) throw new Exception("short fixture"); s.Packets.Add(data); }
                sessions.Add(s);
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new Exception("extra fixture bytes");
        }
        return sessions;
    }
    private static AcquisitionRequest Request(int bits, byte mask)
    {
        var r = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = bits };
        for (int ch = 0; ch < 3; ch++) if ((mask & (1 << ch)) != 0)
            r.Channels.Add(new ChannelRequest { ChannelId = "CH" + (ch + 1) });
        return r;
    }
    private static bool CorrectFrames(List<DeviceFrame> frames, WireSession s)
    {
        int cursor = 0;
        foreach (var f in frames)
        {
            if (f.FirstSampleIndex != cursor || f.Channels.Count != Popcount(s.Mask) || f.SampleRateHz != 1000000) return false;
            int count = f.Channels[0].Analog.Length, channelIndex = 0;
            for (int ch = 0; ch < 3; ch++) if ((s.Mask & (1 << ch)) != 0)
            {
                var channel = f.Channels[channelIndex++];
                if (channel.ChannelId != "CH" + (ch + 1) || channel.Analog.Length != count) return false;
                for (int i = 0; i < count; i++)
                {
                    uint index = (uint)(cursor + i);
                    int code = (int)((index * 731u + (uint)ch * 193u + 12u * 17u) & ((1u << s.Bits) - 1));
                    short sample = (short)((code << (16 - s.Bits)) - 32768);
                    if (ch == s.UnalignedChannel && index == s.UnalignedIndex) sample = (short)((ushort)sample | 1);
                    double expected = (sample + 32768.0) / 65535.0 * 3.3;
                    if (Math.Abs(channel.Analog[i] - expected) > 1e-12) return false;
                }
            }
            cursor += count;
        }
        return cursor == s.Total;
    }
    private static int Popcount(int n) { int c = 0; while (n != 0) { c += n & 1; n >>= 1; } return c; }
    private static void FinalsEvidence()
    {
        long estimate;
        var f = new EnfSessionFinals { Valid = true, Produced = 1000, Sent = 990, Dropped = 10 };
        Check("u32 finals support a bounded pre-wrap estimate",
            EnfSessionFinalsCheck.TryEstimate(f, 980, 0, EnfProtocol.TmRaw, out estimate) && estimate == 10);
        Check("u32 finals do not invent zero when observed samples crossed wrap",
            !EnfSessionFinalsCheck.TryEstimate(f, (1L << 32) + 1, 0, EnfProtocol.TmRaw, out estimate));
        Check("u32 finals refuse a wrap visible only via the gap axis",
            !EnfSessionFinalsCheck.TryEstimate(f, 100, (1L << 32) - 100, EnfProtocol.TmRaw, out estimate));
        Check("u32 finals refuse inconsistent/hot-started or missing evidence",
            !EnfSessionFinalsCheck.TryEstimate(f, 1001, 0, EnfProtocol.TmRaw, out estimate)
            && !EnfSessionFinalsCheck.TryEstimate(new EnfSessionFinals(), 0, 0, EnfProtocol.TmRaw, out estimate)
            && !EnfSessionFinalsCheck.TryEstimate(f, -1, 0, EnfProtocol.TmRaw, out estimate));
        var inconsistent = new EnfSessionFinals { Valid = true, Produced = 1000, Sent = 900, Dropped = 10 };
        Check("u32 finals reject inconsistent sent or visible gap totals",
            !EnfSessionFinalsCheck.TryEstimate(inconsistent, 900, 0, EnfProtocol.TmRaw, out estimate)
            && !EnfSessionFinalsCheck.TryEstimate(f, 980, 21, EnfProtocol.TmRaw, out estimate));
        for (byte mode = EnfProtocol.TmMinmax; mode <= EnfProtocol.TmSum; mode++)
            Check("aggregate finals never mix axis points with ADC grid units",
                !EnfSessionFinalsCheck.TryEstimate(f, 100, 0, mode, out estimate), "mode=" + mode);
    }
    private static void FinalsLifecycleAndLateStopDiagnostic()
    {
        var board = new HandshakeBoard();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 20, StopRetries = 1 }))
        {
            dev.Open(); dev.Configure(Request(10, 1));
            dev.LastFinals = new EnfSessionFinals { Valid = true, Produced = 100, Sent = 100 };
            dev.Start();
            Check("new START invalidates the previous session's STOP finals", !dev.LastFinals.Valid);
            // Simulate a stale previous value at the boundary as well: a lost
            // STOP reply must not make ANY older finals valid for this run.
            dev.LastFinals = new EnfSessionFinals { Valid = true, Produced = 100, Sent = 100 };
            board.SuppressStopReply = true;
            bool timeout = false;
            try { dev.Stop(); } catch (TimeoutException) { timeout = true; }
            Check("STOP timeout leaves finals unavailable rather than stale", timeout
                && !dev.LastFinals.Valid && dev.State == DeviceState.Idle);
            board.SuppressStopReply = false;
            bool recovered = true;
            try { dev.Configure(Request(10, 1)); dev.Start(); dev.Stop(); }
            catch (Exception) { recovered = false; }
            Check("STOP timeout releases its lifecycle lease for a fresh configured run",
                recovered && dev.State == DeviceState.Idle && dev.LastFinals.Valid);
        }
        {
            // Diagnostic, not a passing claim of tail continuity. A valid,
            // distinct same-SID packet after the STOP reply is accepted by
            // the parser but is cleared while the host is Idle; only its
            // arrival count advances. This pre-existing limitation remains
            // open until a bounded drain/epoch protocol is designed.
            var lateBoard = new HandshakeBoard();
            var frames = new List<DeviceFrame>();
            using (var dev = new EnfDevice(lateBoard, lateBoard, new EnfDeviceOptions { CommandTimeoutMs = 20 }))
            {
                dev.Open(); dev.Configure(Request(10, 1));
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(); lateBoard.EmitLegacy();
                dev.Stop();
                var final = dev.LastFinals;
                dev.Stop(); // the documented idle no-op must preserve the final
                Check("successful STOP publishes its own finals and idle no-op keeps them", final.Valid
                    && final.Produced == 440000u && final.Sent == 439000u && final.Dropped == 1000u
                    && dev.LastFinals.Valid && dev.LastFinals.Produced == final.Produced);
                long emitted = dev.SamplesEmitted; int frameCount = frames.Count, arrivals = dev.DatagramsReceived;
                lateBoard.EmitLegacySequence(1);
                var parser = (EnfStreamParser)typeof(EnfDevice).GetField("_parser", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dev);
                Check("known STOP gap: valid late packet accepted but not emitted while Idle",
                    frameCount > 0 && parser.LastAccepted != null && parser.LastAccepted.Sid == 1
                    && parser.LastAccepted.Dseq == 1 && parser.LastAccepted.HasData
                    && dev.DatagramsReceived == arrivals + 1 && frames.Count == frameCount
                    && dev.SamplesEmitted == emitted && dev.State == DeviceState.Idle);
            }
        }
    }
    private static void ScopeTapBeforeStopDiagnostic()
    {
        // Mirrors the Scope's existing resource-before-device teardown. The
        // fake sends a valid packet BEFORE the STOP response (the separate
        // after-response/Idle limitation is tested above). This proves only
        // the host ownership gap, not physical loss on a board.
        for (int detached = 0; detached <= 1; detached++)
        {
            var board = new HandshakeBoard();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 20 }))
            {
                dev.Open(); dev.Configure(Request(10, 1));
                var tap = new DeviceStreamSource(dev, "CH1", 1000000, 64);
                dev.Start(); board.EmitLegacy();
                int before = tap.BufferedCount;
                if (detached != 0) tap.Dispose();
                board.EmitLegacyBeforeStopReply = true;
                dev.Stop();
                bool sameWireCount = dev.SamplesEmitted == 6 && before == 3;
                if (detached != 0)
                    Check("known Scope STOP gap: transport counts samples after tap detaches",
                        sameWireCount && tap.BufferedCount == 3 && tap.FramesReceived == 1);
                else
                    Check("control: a still-subscribed tap receives the pre-reply packet",
                        sameWireCount && tap.BufferedCount == 6 && tap.FramesReceived == 2);
                tap.Dispose();
            }
        }
    }
    private static void CStreamSessions(List<WireSession> sessions)
    {
        foreach (var s in sessions)
        {
            if (s.Total != 2300) continue;
            var board = new HandshakeBoard { Session = s };
            var frames = new List<DeviceFrame>();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
            {
                dev.Open(); dev.Configure(Request(s.Bits, s.Mask));
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                dev.Start(true);
                bool payload = board.Requests.Count == 1 && board.Requests[0].Length == 4
                    && board.Requests[0][0] == 'P' && board.Requests[0][1] == 'K'
                    && board.Requests[0][2] == 1 && board.Requests[0][3] == s.Bits;
                Check("firmware C packets survive real START, early replay and volts conversion",
                    dev.PackedRawActive && payload && CorrectFrames(frames, s)
                    && dev.SamplesEmitted == s.Total && dev.DseqGaps == 0 && dev.WireGapSamples == 0
                    && dev.StartupReplayedDatagrams == s.Packets.Count + 1,
                    "bits=" + s.Bits + " mask=" + s.Mask + " packets=" + s.Packets.Count);
                // Independent header/chunk inspection of the firmware-produced
                // frames. A datagram has a common width/count for all channels;
                // these counters are per grid, not multiplied by mask popcount.
                long expectedNarrow = 0, expectedEscape = 0;
                foreach (var packet in s.Packets)
                {
                    int wireBits = packet[24], count = packet[25] | (packet[26] << 8);
                    if (wireBits == 16) expectedEscape += count;
                    else if (wireBits == s.Bits) expectedNarrow += count;
                    else throw new Exception("invalid fixture width");
                }
                var seen = dev.PackedWireObservation;
                Check("actual committed packet widths distinguish negotiated bits and escape",
                    seen.Streaming && seen.Negotiated && seen.ConfiguredBits == s.Bits
                    && seen.NarrowSamples == expectedNarrow && seen.Escape16Samples == expectedEscape
                    && expectedNarrow + expectedEscape == s.Total,
                    "bits=" + s.Bits + " mask=" + s.Mask + " narrow=" + expectedNarrow + " escape=" + expectedEscape);
                board.EmitCaptured(s); // duplicate/late packet cannot inflate observed counts
                int beforeMalformed = dev.MalformedDatagrams;
                byte[] malformed = new byte[s.Packets[0].Length + 2];
                Buffer.BlockCopy(s.Packets[0], 0, malformed, 0, s.Packets[0].Length);
                uint next = (uint)s.Packets.Count;
                malformed[8] = (byte)next; malformed[9] = (byte)(next >> 8);
                malformed[10] = (byte)(next >> 16); malformed[11] = (byte)(next >> 24);
                malformed[malformed.Length - 2] = 0xFC; malformed[malformed.Length - 1] = 1;
                board.EmitRaw(malformed); // valid data followed by an incomplete chunk
                var afterReject = dev.PackedWireObservation;
                Check("duplicate and malformed packed packets cannot inflate observed widths",
                    afterReject.NarrowSamples == expectedNarrow && afterReject.Escape16Samples == expectedEscape
                    && dev.MalformedDatagrams == beforeMalformed + 1);
                dev.Stop();
                bool cleared = !dev.PackedRawActive;
                dev.Configure(Request(s.Bits, s.Mask));
                dev.Start();  // normal interface START is a fresh legacy session
                var fresh = dev.PackedWireObservation;
                Check("packed permission is per-START; next normal START is legacy",
                    cleared && !dev.PackedRawActive && board.Requests.Count == 2 && board.Requests[1].Length == 0
                    && fresh.Streaming && !fresh.Negotiated && fresh.NarrowSamples == 0 && fresh.Escape16Samples == 0);
                dev.Stop();
            }
        }
    }
    private static void LegacyCase(string name, byte[] caps, bool prefer, int bits, byte transfer, byte status)
    {
        var board = new HandshakeBoard { ExtraInfo = caps, ExtendedStatus = status };
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            dev.Open();
            if (transfer == EnfProtocol.TmRaw) dev.Configure(Request(bits, 1));
            else dev.Configure(Request(bits, 1), transfer, 4);
            dev.Start(prefer);
            bool fallback = status != EnfProtocol.StOk && prefer && caps != null && bits == 10 && transfer == EnfProtocol.TmRaw;
            bool requests = fallback
                ? board.Requests.Count == 2 && board.Requests[0].Length == 4 && board.Requests[1].Length == 0
                : board.Requests.Count == 1 && board.Requests[0].Length == 0;
            Check(name, requests && !dev.PackedRawActive && dev.State == DeviceState.Streaming);
            dev.Stop();
        }
    }
    private static void LegacyAndFailures(WireSession s)
    {
        byte[] cap = { 0x60, 2, 1, 7 };
        LegacyCase("old firmware without capability uses legacy START", null, true, 10, 0, 0);
        LegacyCase("new firmware but preference off uses legacy START", cap, false, 10, 0, 0);
        LegacyCase("future descriptor version uses legacy START", new byte[] { 0x60, 2, 2, 7 }, true, 10, 0, 0);
        LegacyCase("duplicate capability uses legacy START", new byte[] { 0x60, 2, 1, 7, 0x60, 2, 1, 7 }, true, 10, 0, 0);
        LegacyCase("wrong descriptor length uses legacy START", new byte[] { 0x60, 1, 1 }, true, 10, 0, 0);
        LegacyCase("unsupported advertised width uses legacy START", new byte[] { 0x60, 2, 1, 6 }, true, 10, 0, 0);
        LegacyCase("unadvertised RAW12 remains legacy", new byte[] { 0x60, 2, 1, 5 }, true, 12, 0, 0);
        LegacyCase("unadvertised RAW14 remains legacy", new byte[] { 0x60, 2, 1, 3 }, true, 14, 0, 0);
        // A public capability getter is not needed: exercise each descriptor
        // bit through real START selection and the exact acknowledged width.
        foreach (int bits in new[] { 10, 12, 14 })
        {
            byte flag = (byte)(1 << ((bits - 10) / 2));
            var board = new HandshakeBoard { ExtraInfo = new byte[] { 0x60, 2, 1, flag } };
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
            {
                dev.Open(); dev.Configure(Request(bits, 1)); dev.Start(true);
                Check("single-width capability negotiates the matching START", dev.PackedRawActive
                    && board.Requests.Count == 1 && board.Requests[0].Length == 4 && board.Requests[0][3] == bits,
                    "bits=" + bits);
                dev.Stop();
            }
        }
        LegacyCase("RAW8 remains legacy I8", cap, true, 8, 0, 0);
        LegacyCase("RAW16 remains legacy I16", cap, true, 16, 0, 0);
        for (byte mode = 1; mode <= 5; mode++) LegacyCase("aggregate remains legacy mode=" + mode, cap, true, 10, mode, 0);
        LegacyCase("old firmware rejecting extended length falls back explicitly", cap, true, 10, 0, EnfProtocol.StBadLen);
        LegacyCase("firmware rejecting feature falls back explicitly", cap, true, 10, 0, EnfProtocol.StUnsupported);

        {
            // A subscriber fault can end a streaming session after its ACK.
            // Never report the no-longer-active session as packed.
            var board = new HandshakeBoard();
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
            {
                dev.Open(); dev.Configure(Request(s.Bits, s.Mask)); dev.Start(true);
                bool initiallyActive = dev.PackedRawActive;
                dev.DataAvailable += delegate { throw new InvalidOperationException("synthetic subscriber failure"); };
                board.EmitCaptured(s);
                Check("packed state is false immediately on a faulted session",
                    initiallyActive && dev.State == DeviceState.Faulted && !dev.PackedRawActive);
            }
        }

        foreach (byte[] badAck in new[] {
            new byte[] { 9 }, new byte[] { 0, (byte)'P', (byte)'K', 1, s.Bits },
            new byte[] { 9, (byte)'P', (byte)'K', 2, s.Bits },
            new byte[] { 9, (byte)'P', (byte)'K', 1, (byte)(s.Bits + 2) },
            new byte[] { 9, (byte)'P', (byte)'K', 1, s.Bits, 0 }
        })
        {
            var board = new HandshakeBoard { Session = s, OverrideAck = badAck };
            int frames = 0;
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
            {
                dev.Open(); dev.Configure(Request(s.Bits, s.Mask)); int before = board.Stops;
                dev.DataAvailable += delegate { frames++; };
                bool rejected = false;
                try { dev.Start(true); } catch (InvalidOperationException) { rejected = true; }
                Check("invalid packed ACK never publishes buffered data and attempts STOP",
                    rejected && frames == 0 && board.Requests.Count == 1 && board.Stops == before + 1
                    && !dev.PackedRawActive && dev.State == DeviceState.Idle);
            }
        }
        {
            var board = new HandshakeBoard { ExtendedStatus = EnfProtocol.StParam };
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
            {
                dev.Open(); dev.Configure(Request(10, 1)); int before = board.Stops;
                bool refused = false; string message = "";
                try { dev.Start(true); } catch (InvalidOperationException ex) { refused = true; message = ex.Message; }
                Check("ADC parameter failure never retries legacy or conceals cause", refused && message.Contains("status 0x03")
                    && board.Requests.Count == 1 && board.Stops == before + 1 && dev.State == DeviceState.Idle);
            }
        }
        {
            var board = new HandshakeBoard { DisableReply = true };
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 20 }))
            {
                dev.Open(); dev.Configure(Request(10, 1)); int before = board.Stops;
                bool timeout = false;
                try { dev.Start(true); } catch (TimeoutException) { timeout = true; }
                Check("unconfirmed packed START times out, never legacy-retries, and attempts STOP", timeout
                    && board.Requests.Count == 2 && board.Requests[0].Length == 4 && board.Requests[1].Length == 4
                    && board.Stops == before + 1 && dev.State == DeviceState.Idle);
            }
        }
    }
    private static void Main(string[] args)
    {
        if (args.Length != 1) throw new Exception("expected C fixture");
        var sessions = ReadSessions(args[0]);
        Check("C firmware fixture has 36 sessions", sessions.Count == 36);
        FinalsEvidence();
        FinalsLifecycleAndLateStopDiagnostic();
        ScopeTapBeforeStopDiagnostic();
        CStreamSessions(sessions);
        LegacyAndFailures(sessions.Find(s => s.Total == 2300 && s.Bits == 10 && s.Mask == 1));
        Console.WriteLine("Negotiated START + C firmware + actual EnfDevice: " + pass + " passed, " + fail + " failed (synthetic)");
        Environment.ExitCode = fail == 0 ? 0 : 1;
    }
}
