// =====================================================================
// ENF OcsFFT — Transport / WireSelfTest.cs
// ---------------------------------------------------------------------------
// R114 (E2.3): the wire stack end-to-end — WireSource -> FrameCodec ->
// LoopbackTransport -> WireDevice -> IAcquisitionDevice events. Every
// golden (the 37-byte frame hex, the sine values, the gap/duplicate
// arithmetic) was derived in a Python mirror BEFORE the C# existed.
// Registered into Core's self-test via SelfTestHost.RegisterExternal (the App
// composes the assemblies; Core never references Transport).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Transport
{
    public static class WireSelfTest
    {
        public static void Run()
        {
            SelfTestHost.Section("Transport/wire device (E2.3)");

            // ---- the byte goldens (the Python mirror) ----------------------
            byte[] payload = WireProtocol.EncodeAnalogChunk(0, 0x1234, new[] { 0.7, -0.25, 1.0 }, 0, 3);
            SelfTestHost.Check(Hex(payload) == "003412000003666666666666E63F000000000000D0BF000000000000F03F",
                "wire payload bytes are exact (ch 0, first 0x1234, [0.7, -0.25, 1.0])",
                Hex(payload));
            byte[] frame = FrameCodec.Encode(WireProtocol.FrameTypeAnalogChunk, 7, payload);
            // R149 (his bench selftest caught it): this card still expected
            // the v1 CRC-8 golden (one trailing byte 0x06) after R147 moved
            // the wire to CRC-16/CCITT-FALSE — the codec was right, the
            // CARD was stale. The v2 golden below was re-derived by hand
            // from the spec (CRC-16/CCITT-FALSE, poly 0x1021 init 0xFFFF,
            // over [type..payload], stored little-endian = 0x9FD8 -> D89F)
            // and matches mirror_r147_wire_v2's law; the literal v1 frame
            // is REJECTED by the decoder (the next card).
            SelfTestHost.Check(Hex(frame) == "454E201E0700003412000003666666666666E63F000000000000D0BF000000000000F03FD89F",
                "the full FrameCodec frame is exact (magic, type 0x20, len 30, seq 7, CRC-16 0x9FD8 LE)",
                Hex(frame));
            var v2Decoder = new FrameDecoder();
            List<DecodedFrame> roundTripped = v2Decoder.Push(frame, 0, frame.Length);
            SelfTestHost.Check(roundTripped.Count == 1
                && roundTripped[0].Type == WireProtocol.FrameTypeAnalogChunk
                && roundTripped[0].Sequence == 7
                && Hex(roundTripped[0].Payload) == Hex(payload),
                "the v2 frame decodes back (type, seq, payload byte-exact)");
            byte[] v1Frame = BytesFromHex("454E201E0700003412000003666666666666E63F000000000000D0BF000000000000F03F06");
            var v1Decoder = new FrameDecoder();
            SelfTestHost.Check(v1Decoder.Push(v1Frame, 0, v1Frame.Length).Count == 0,
                "the literal v1 frame (CRC-8) is rejected by the v2 decoder (no silent compat)");
            int chIdx; long firstIdx; double[] samples;
            bool decoded = WireProtocol.TryDecodeAnalogChunk(payload, out chIdx, out firstIdx, out samples);
            SelfTestHost.Check(decoded && chIdx == 0 && firstIdx == 0x1234 && samples.Length == 3
                && samples[0] == 0.7 && samples[1] == -0.25 && samples[2] == 1.0,
                "payload decode round-trips bit-exact");
            SelfTestHost.Check(!WireProtocol.TryDecodeAnalogChunk(new byte[5], out chIdx, out firstIdx, out samples)
                && !WireProtocol.TryDecodeAnalogChunk(new byte[14], out chIdx, out firstIdx, out samples),
                "malformed payloads (short, count mismatch) decode to false");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            {
                WireProtocol.EncodeAnalogChunk(0, 0, new double[32], 0, 32);
            }, "more than 31 samples per wire frame is refused at the encoder");

            // ---- scenario A: clean stream -----------------------------------
            ScenarioResult clean = RunWireScenario(20, 0, 0, 0);
            SelfTestHost.Check(clean.Frames.Count == 20 && clean.Device.GapCount == 0
                && clean.Device.CorruptFrames == 0 && clean.Device.DuplicateFramesSkipped == 0
                && clean.Frames[1].FirstSampleIndex == 16
                && Near(clean.Frames[1].Channels[0].Analog[0], 0.5910295478514105)
                && Near(clean.Frames[19].FirstSampleIndex == 304 ? clean.Frames[19].Channels[0].Analog[0] : -1, 0.17408292101539688),
                "clean wire: 20 frames, no gaps/corruption, sine goldens at indexes 16 and 304");

            // ---- scenario B: drops -> honest gaps (catch #18) ----------------
            // 4 frames were dropped (numbers 5/10/15/20), but only THREE gaps
            // are detectable at the wire: gap detection needs a LATER frame
            // carrying a higher index, and the 4th drop was the TAIL frame —
            // indistinguishable from silence until an end marker exists (v0
            // has none). The device is honest: 16 frames written, 16
            // delivered, 3 mid-stream discontinuities (48 samples). The full
            // truth lives in the SOURCE's own accounting: 320 pushed vs 256
            // delivered. (My Python mirror computed dropped frames, not
            // DETECTED gaps — it modeled the source, not the detector.)
            ScenarioResult drops = RunWireScenario(20, 5, 0, 0);
            SelfTestHost.Check(drops.Frames.Count == 16 && drops.Device.GapCount == 3
                && drops.Device.GapSamples == 48
                && drops.Frames[4].FirstSampleIndex == 80
                && Near(drops.Frames[4].Channels[0].Analog[0], -0.6657395614066076)
                && drops.Source.SamplesPushed == 320,
                "drops: 4 dropped -> 3 DETECTED mid-stream gaps (48 samples), stream continues at index 80 with the exact value; the tail drop is visible only in the source's accounting (320 pushed vs 256 delivered)",
                "gaps " + drops.Device.GapCount + " / " + drops.Device.GapSamples
                    + " samples, pushed " + drops.Source.SamplesPushed);

            // ---- scenario C: corruption -> CRC reject + resync ---------------
            ScenarioResult corrupt = RunWireScenario(20, 0, 7, 0);
            SelfTestHost.Check(corrupt.Frames.Count == 18 && corrupt.Device.CorruptFrames == 2
                && corrupt.Device.GapCount == 2 && corrupt.Device.GapSamples == 32
                && corrupt.Frames[13].FirstSampleIndex == 240
                && Near(corrupt.Frames[13].Channels[0].Analog[0], 0.4114496766047325),
                "corruption: 2 CRC-failed frames rejected + resynced, their samples gap-accounted, values intact after",
                "corrupt " + corrupt.Device.CorruptFrames + ", gaps " + corrupt.Device.GapCount);

            // ---- scenario D: duplicates -> skipped whole ---------------------
            ScenarioResult dupes = RunWireScenario(20, 0, 0, 6);
            SelfTestHost.Check(dupes.Frames.Count == 20 && dupes.Device.DuplicateFramesSkipped == 3
                && dupes.Device.GapCount == 0 && dupes.Device.GapSamples == 0
                && Near(dupes.Frames[1].Channels[0].Analog[0], 0.5910295478514105),
                "duplicates: 3 duplicated frames skipped whole — no repeats, no gaps, values exact");

            // ---- R88 (S1-22): a restart is a FRESH ledger --------------------
            {
                var transport = new LoopbackTransport(0);
                WireDevice device = new WireDevice(OneChannelCaps(), transport);
                device.Open();
                device.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH1" } }
                });
                var run1 = new List<DeviceFrame>();
                var done1 = new ManualResetEvent(false);
                EventHandler<DeviceDataEventArgs> collect1 = delegate(object s, DeviceDataEventArgs e)
                {
                    lock (run1) { run1.Add(e.Frame); if (run1.Count >= 16) done1.Set(); }
                };
                device.DataAvailable += collect1;
                device.Start();
                var source1 = new WireSource(transport,
                    new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1), 0, 16)
                {
                    DropEveryN = 5     // 16 delivered, 3 detected gaps, head 304
                };
                source1.PushFrames(20);
                done1.WaitOne(5000);
                device.Stop();

                var run2 = new List<DeviceFrame>();
                var done2 = new ManualResetEvent(false);
                EventHandler<DeviceDataEventArgs> collect2 = delegate(object s, DeviceDataEventArgs e)
                {
                    lock (run2) { run2.Add(e.Frame); if (run2.Count >= 20) done2.Set(); }
                };
                device.DataAvailable -= collect1;
                device.DataAvailable += collect2;
                device.Configure(new AcquisitionRequest     // Idle -> Armed
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH1" } }
                });
                device.Start();                             // the FRESH ledger (the clear)
                var source2 = new WireSource(transport,
                    new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1), 0, 16);
                source2.PushFrames(20);                     // a fresh source, index 0 again
                done2.WaitOne(5000);
                device.Stop();
                device.Close();
                SelfTestHost.Check(run2.Count == 20 && device.DuplicateFramesSkipped == 0
                    && device.GapCount == 0 && device.GapSamples == 0,
                    "R88 the restart ledger (S1-22): a second Start is a FRESH run — 20 frames from index 0 all DELIVER with the counters RESET (the stale ledger called 19 duplicates and SEWED frame 19 onto the old head)",
                    "run2 " + run2.Count.ToString(CultureInfo.InvariantCulture)
                        + " frames, dupes " + device.DuplicateFramesSkipped.ToString(CultureInfo.InvariantCulture)
                        + ", gaps " + device.GapCount.ToString(CultureInfo.InvariantCulture));
            }

            // ---- R88 (S1-23): the channel is its NAME ------------------------
            {
                var transport = new LoopbackTransport(0);
                WireDevice device = new WireDevice(TwoChannelCaps(), transport);
                device.Open();
                device.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH2" } }    // CH2 ALONE
                });
                var frames = new List<DeviceFrame>();
                var done = new ManualResetEvent(false);
                device.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                {
                    lock (frames) { frames.Add(e.Frame); if (frames.Count >= 20) done.Set(); }
                };
                device.Start();
                var ch1 = new WireSource(transport,
                    new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1), 0, 16);
                var ch2 = new WireSource(transport,
                    new SignalGenerator(100000.0, new[] { new Tone(2000.0, 0.5, 0.0) }, 0.0, 0.0, 1), 1, 16);
                ch1.PushFrames(20);
                ch2.PushFrames(20);
                done.WaitOne(5000);
                device.Stop();
                device.Close();
                bool allCh2 = true;
                // R98e (the compile shadow): the method-scope golden
                // `byte[] frame` (the FrameCodec hex card) OWNS the name —
                // the foreach redeclared it in this child block (CS0136).
                foreach (DeviceFrame chFrame in frames)
                {
                    if (chFrame.Channels.Count != 1 || chFrame.Channels[0].ChannelId != "CH2")
                    {
                        allCh2 = false;
                        break;
                    }
                }
                SelfTestHost.Check(frames.Count == 20 && allCh2,
                    "R88 the channel is its NAME (S1-23): request CH2 ALONE on a CH1+CH2 wire — 20 frames, every one CH2 (the old positional map wanted null for wire 1: NOTHING ever arrived)",
                    frames.Count.ToString(CultureInfo.InvariantCulture) + " frames, allCh2=" + allCh2);
            }

            // ---- R88 (S1-24): the consumer's exception is the consumer's -----
            {
                var transport = new LoopbackTransport(0);
                WireDevice device = new WireDevice(OneChannelCaps(), transport);
                device.Open();
                device.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH1" } }
                });
                int invocations = 0;
                var errors = new List<string>();
                var errorSeen = new ManualResetEvent(false);
                device.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                {
                    Interlocked.Increment(ref invocations);
                    throw new InvalidOperationException("consumer boom");
                };
                device.Error += delegate(object s, DeviceErrorEventArgs e)
                {
                    lock (errors) { errors.Add(e.Message); errorSeen.Set(); }
                };
                device.Start();
                var source = new WireSource(transport,
                    new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1), 0, 16);
                source.PushFrames(20);
                errorSeen.WaitOne(5000);
                long deadline = Environment.TickCount + 5000;
                while (invocations < 20 && Environment.TickCount < deadline)
                {
                    Thread.Sleep(10);
                }
                bool stillStreaming = device.State == DeviceState.Streaming;
                device.Stop();
                device.Close();
                SelfTestHost.Check(invocations == 20 && errors.Count >= 1
                    && errors[0].StartsWith("DataAvailable consumer failed:", StringComparison.Ordinal)
                    && stillStreaming,
                    "R88 the consumer's exception is the consumer's (S1-24): a throwing handler fires 'DataAvailable consumer failed' and the pump LIVES — all 20 frames still reached it, the state stayed Streaming (the old shape killed the pump at frame 1 as 'Wire read failed' and landed Faulted)",
                    "invocations " + invocations.ToString(CultureInfo.InvariantCulture)
                        + ", errors " + errors.Count.ToString(CultureInfo.InvariantCulture)
                        + ", first=" + (errors.Count > 0 ? errors[0] : "none"));
            }

            // ---- R88 (S1-21): a dead link is an ERROR, never silence ---------
            {
                var transport = new DeadLinkTransport();
                WireDevice device = new WireDevice(OneChannelCaps(), transport);
                device.Open();
                device.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH1" } }
                });
                var errors = new List<string>();
                var errorSeen = new ManualResetEvent(false);
                device.Error += delegate(object s, DeviceErrorEventArgs e)
                {
                    lock (errors) { errors.Add(e.Message); errorSeen.Set(); }
                };
                device.Start();
                bool surfaced = errorSeen.WaitOne(5000);
                bool faulted = device.State == DeviceState.Faulted;
                device.Close();
                SelfTestHost.Check(surfaced && faulted && errors.Count >= 1
                    && errors[0].StartsWith("Wire read failed:", StringComparison.Ordinal),
                    "R88 a dead link is an ERROR (S1-21): a transport whose BytesAvailable throws faults the pump ('Wire read failed: ...') — never the eternal silent idle the serial swallow made",
                    "surfaced=" + surfaced + " faulted=" + faulted
                        + " first=" + (errors.Count > 0 ? errors[0] : "none"));
            }

            // ---- the state machine (the border contract) ---------------------
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate
            {
                var transport = new LoopbackTransport(0);
                var device = new WireDevice(OneChannelCaps(), transport);
                device.Open();
                device.Start();
            }, "wire device: Start before Configure is refused");
        }

        private sealed class ScenarioResult
        {
            public WireDevice Device;
            public WireSource Source;
            public List<DeviceFrame> Frames;
        }

        /// <summary>One deterministic wire run: a fresh loopback + device, the
        /// sine far end pushing 20 chunks of 16 samples with the given fault
        /// hooks, all events collected until the expected count lands.</summary>
        private static ScenarioResult RunWireScenario(int frameCount, int dropEveryN, int corruptEveryN, int duplicateEveryN)
        {
            var transport = new LoopbackTransport(0);
            WireDevice device = new WireDevice(OneChannelCaps(), transport);
            device.Open();
            device.Configure(new AcquisitionRequest
            {
                SampleRateHz = 100000.0,
                Channels = { new ChannelRequest { ChannelId = "CH1" } }
            });
            var frames = new List<DeviceFrame>();
            var done = new ManualResetEvent(false);
            int expected = frameCount;
            if (dropEveryN > 0)
            {
                expected = frameCount - frameCount / dropEveryN;
            }
            if (corruptEveryN > 0)
            {
                expected = frameCount - frameCount / corruptEveryN;
            }
            device.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
            {
                lock (frames)
                {
                    frames.Add(e.Frame);
                    if (frames.Count >= expected) done.Set();
                }
            };
            device.Start();

            var source = new WireSource(transport,
                new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1),
                0, 16)
            {
                DropEveryN = dropEveryN,
                CorruptEveryN = corruptEveryN,
                DuplicateEveryN = duplicateEveryN
            };
            source.PushFrames(frameCount);
            done.WaitOne(5000);
            device.Stop();
            device.Close();
            var result = new ScenarioResult { Device = device, Source = source, Frames = frames };
            return result;
        }

        private static DeviceCapabilities OneChannelCaps()
        {
            var caps = new DeviceCapabilities { DeviceId = "wire:test", Model = "wire test", MaxSampleRateHz = 100000 };
            caps.Channels.Add(new DeviceChannel
            {
                Id = "CH1", Name = "CH1", MinRateHz = 1, MaxRateHz = 100000,
                Profile = SensorProfile.Volts()
            });
            return caps;
        }

        private static DeviceCapabilities TwoChannelCaps()
        {
            var caps = new DeviceCapabilities { DeviceId = "wire:2ch", Model = "wire test 2ch", MaxSampleRateHz = 100000 };
            caps.Channels.Add(new DeviceChannel
            {
                Id = "CH1", Name = "CH1", MinRateHz = 1, MaxRateHz = 100000,
                Profile = SensorProfile.Volts()
            });
            caps.Channels.Add(new DeviceChannel
            {
                Id = "CH2", Name = "CH2", MinRateHz = 1, MaxRateHz = 100000,
                Profile = SensorProfile.Volts()
            });
            return caps;
        }

        /// <summary>R88 (S1-21): a transport whose link died — BytesAvailable
        /// THROWS (a pulled cable), exactly what SerialPortTransport now does
        /// instead of translating the error to zero.</summary>
        private sealed class DeadLinkTransport : ITransport
        {
            public string Description { get { return "dead-link test"; } }
            public bool IsOpen { get { return true; } }
            public int BytesAvailable { get { throw new IOException("The port is gone."); } }
            public void Open() { }
            public void Close() { }
            public int Read(byte[] buffer, int offset, int count) { return 0; }
            public void Write(byte[] buffer, int offset, int count) { }
            public bool Dtr { get; set; }
            public bool Rts { get; set; }
            public void PurgeBuffers() { }
            // R98d (the compile shadow): ITransport is IDisposable — the
            // R88 double missed the member (the Transport project had
            // not compiled since). The family law: Dispose closes.
            public void Dispose() { Close(); }
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Max(1.0, Math.Abs(expected));
        }

        // R149: the inverse of Hex() (the golden literals' door back in)
        private static byte[] BytesFromHex(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = byte.Parse(hex.Substring(2 * i, 2),
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            return bytes;
        }

        private static string Hex(byte[] bytes)
        {
            var text = new StringBuilder();
            foreach (byte b in bytes) text.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }
}
