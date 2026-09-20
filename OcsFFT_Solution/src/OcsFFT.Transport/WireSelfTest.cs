// =====================================================================
// ENF OcsFFT — Transport / WireSelfTest.cs
// ---------------------------------------------------------------------------
// R114 (E2.3): the wire stack end-to-end — WireSource -> FrameCodec ->
// LoopbackTransport -> WireDevice -> IAcquisitionDevice events. Every
// golden (the 37-byte frame hex, the sine values, the gap/duplicate
// arithmetic) was derived in a Python mirror BEFORE the C# existed.
// Registered into Core's self-test via SelfTest.RegisterExternal (the App
// composes the assemblies; Core never references Transport).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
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
            SelfTest.Section("Transport/wire device (E2.3)");

            // ---- the byte goldens (the Python mirror) ----------------------
            byte[] payload = WireProtocol.EncodeAnalogChunk(0, 0x1234, new[] { 0.7, -0.25, 1.0 }, 0, 3);
            SelfTest.Check(Hex(payload) == "003412000003666666666666E63F000000000000D0BF000000000000F03F",
                "wire payload bytes are exact (ch 0, first 0x1234, [0.7, -0.25, 1.0])",
                Hex(payload));
            byte[] frame = FrameCodec.Encode(WireProtocol.FrameTypeAnalogChunk, 7, payload);
            SelfTest.Check(Hex(frame) == "454E201E0700003412000003666666666666E63F000000000000D0BF000000000000F03F06",
                "the full FrameCodec frame is exact (magic, type 0x20, len 30, seq 7, CRC 0x06)",
                Hex(frame));
            int chIdx; long firstIdx; double[] samples;
            bool decoded = WireProtocol.TryDecodeAnalogChunk(payload, out chIdx, out firstIdx, out samples);
            SelfTest.Check(decoded && chIdx == 0 && firstIdx == 0x1234 && samples.Length == 3
                && samples[0] == 0.7 && samples[1] == -0.25 && samples[2] == 1.0,
                "payload decode round-trips bit-exact");
            SelfTest.Check(!WireProtocol.TryDecodeAnalogChunk(new byte[5], out chIdx, out firstIdx, out samples)
                && !WireProtocol.TryDecodeAnalogChunk(new byte[14], out chIdx, out firstIdx, out samples),
                "malformed payloads (short, count mismatch) decode to false");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                WireProtocol.EncodeAnalogChunk(0, 0, new double[32], 0, 32);
            }, "more than 31 samples per wire frame is refused at the encoder");

            // ---- scenario A: clean stream -----------------------------------
            ScenarioResult clean = RunWireScenario(20, 0, 0, 0);
            SelfTest.Check(clean.Frames.Count == 20 && clean.Device.GapCount == 0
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
            SelfTest.Check(drops.Frames.Count == 16 && drops.Device.GapCount == 3
                && drops.Device.GapSamples == 48
                && drops.Frames[4].FirstSampleIndex == 80
                && Near(drops.Frames[4].Channels[0].Analog[0], -0.6657395614066076)
                && drops.Source.SamplesPushed == 320,
                "drops: 4 dropped -> 3 DETECTED mid-stream gaps (48 samples), stream continues at index 80 with the exact value; the tail drop is visible only in the source's accounting (320 pushed vs 256 delivered)",
                "gaps " + drops.Device.GapCount + " / " + drops.Device.GapSamples
                    + " samples, pushed " + drops.Source.SamplesPushed);

            // ---- scenario C: corruption -> CRC reject + resync ---------------
            ScenarioResult corrupt = RunWireScenario(20, 0, 7, 0);
            SelfTest.Check(corrupt.Frames.Count == 18 && corrupt.Device.CorruptFrames == 2
                && corrupt.Device.GapCount == 2 && corrupt.Device.GapSamples == 32
                && corrupt.Frames[13].FirstSampleIndex == 240
                && Near(corrupt.Frames[13].Channels[0].Analog[0], 0.4114496766047325),
                "corruption: 2 CRC-failed frames rejected + resynced, their samples gap-accounted, values intact after",
                "corrupt " + corrupt.Device.CorruptFrames + ", gaps " + corrupt.Device.GapCount);

            // ---- scenario D: duplicates -> skipped whole ---------------------
            ScenarioResult dupes = RunWireScenario(20, 0, 0, 6);
            SelfTest.Check(dupes.Frames.Count == 20 && dupes.Device.DuplicateFramesSkipped == 3
                && dupes.Device.GapCount == 0 && dupes.Device.GapSamples == 0
                && Near(dupes.Frames[1].Channels[0].Analog[0], 0.5910295478514105),
                "duplicates: 3 duplicated frames skipped whole — no repeats, no gaps, values exact");

            // ---- the state machine (the border contract) ---------------------
            SelfTest.CheckThrows<InvalidOperationException>(delegate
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

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Max(1.0, Math.Abs(expected));
        }

        private static string Hex(byte[] bytes)
        {
            var text = new StringBuilder();
            foreach (byte b in bytes) text.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }
}
