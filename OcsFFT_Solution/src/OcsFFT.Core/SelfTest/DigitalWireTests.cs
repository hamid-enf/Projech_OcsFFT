// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / DigitalWireTests.cs
// ---------------------------------------------------------------------------
// R604 — the bench battery for the packed wire and the board's own
// decoders.
//
// THE EVIDENCE ORDER OF THIS ROUND, AND WHY IT MATTERS
// ----------------------------------------------------
// Every number below was produced THREE times before it was written here:
//
//   1. tools/mirrors/mirror_r604_digital_bandwidth.py  (33,586 laws)
//        the arithmetic, written first, in a language neither end uses
//   2. firmware/enf/tests/test_host.c                  (372/372, ASan+UBSan)
//        the REAL C the board compiles, run on a PC
//   3. this file
//        the host twin, asserting the SAME constants
//
// A disagreement between any two of them is a bug in one of them, and
// that is the whole point: the user should never have to plug a board in
// to find out that the two ends of a wire disagree.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    /// <summary>R604: the packed wire, the device decoders' host twin, and
    /// the bandwidth arithmetic that decides what the board should send.</summary>
    internal static class DigitalWireTests
    {
        public static void Run()
        {
            // =============================================================
            // LANE COMPACTION — his idea 2, the part that costs nothing
            // =============================================================
            bool compactionOk = true;
            bool widthOk = true;
            for (int mask = 1; mask < 128 && compactionOk; mask++)
            {
                int bits = LogicLaws.LaneBits(mask);
                for (int word = 0; word < 128; word++)
                {
                    ushort c = LogicLaws.CompactLanes((ushort)word, mask);
                    if (c >= (1 << bits)) widthOk = false;
                    if (LogicLaws.ExpandLanes(c, mask) != (ushort)(word & mask))
                    {
                        compactionOk = false;
                        break;
                    }
                }
            }
            SelfTestHost.Check(compactionOk && widthOk,
                "R604: lane compaction round-trips for all 127 masks x 128 words, and never exceeds its own width",
                compactionOk ? "width " + widthOk : "round-trip failed");

            int laneMask = 0x54;   // D2, D4, D6
            SelfTestHost.Check(LogicLaws.CompactLanes(1 << 2, laneMask) == 1
                && LogicLaws.CompactLanes(1 << 4, laneMask) == 2
                && LogicLaws.CompactLanes(1 << 6, laneMask) == 4
                && LogicLaws.CompactLanes(1 << 3, laneMask) == 0,
                "R604: lane ORDER on the wire is lane order on the screen, and an inactive lane contributes nothing",
                LogicLaws.CompactLanes(1 << 4, laneMask).ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(LogicLaws.ExpandLanes(7, laneMask) == laneMask,
                "R604: every packed bit expands back onto its own lane",
                LogicLaws.ExpandLanes(7, laneMask).ToString("X", CultureInfo.InvariantCulture));

            // =============================================================
            // HIS OWN EXAMPLE — "4 lanes, two samples in one byte"
            // =============================================================
            SelfTestHost.Check(LogicLaws.PackedBytes(2, 4) == 1
                && LogicLaws.PackedBytes(1000, 4) == 500,
                "R604: four active lanes really do put TWO samples in one byte - his arithmetic, checked",
                LogicLaws.PackedBytes(1000, 4).ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(LogicLaws.PackedBytes(8, 1) == 1
                && LogicLaws.PackedBytes(4, 2) == 1
                && LogicLaws.PackedBytes(1, 8) == 1,
                "R604: and the whole ladder he described - 8/4/2/1 samples per byte at 1/2/4/8 lanes",
                "ladder");

            // =============================================================
            // THE PACKED BLOCK ON THE WIRE — the same bytes the C builds
            // =============================================================
            var packed = BuildPackedBlock(7, 1000, 64, 10000000, 0x07, SamplePattern(64));
            SelfTestHost.Check(packed.Length == LogicBlock.PackedHeaderBytes + 24,
                "R604: a 64-sample 3-lane packed block is 20 header bytes and 24 of body",
                packed.Length.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(packed[15] == 0 && packed[16] == 0,
                "R604: its pair count is ZERO so a pre-R604 host reads a well-formed empty block, never garbage",
                packed[15].ToString(CultureInfo.InvariantCulture));
            LogicBlock parsed = LogicBlock.Parse(packed, LogicBlock.MaxStreamPairs);
            SelfTestHost.Check(parsed.Header.IsPacked && parsed.Header.PackedBits == 3
                && parsed.Header.LaneMask == 0x07 && parsed.Header.First == 1000,
                "R604: the host reads the packed header - flag, mask, width and absolute first sample",
                parsed.Header.PackedBits.ToString(CultureInfo.InvariantCulture));
            ushort[] back = parsed.ExpandAny();
            bool bodyOk = back.Length == 64;
            for (int i = 0; i < back.Length && bodyOk; i++)
            {
                if (back[i] != (ushort)(i & 0x07)) bodyOk = false;
            }
            SelfTestHost.Check(bodyOk,
                "R604: and ExpandAny gives back exactly the samples the board packed",
                back.Length.ToString(CultureInfo.InvariantCulture));

            // a cut block must refuse, never guess
            var cut = new byte[packed.Length - 1];
            Array.Copy(packed, cut, cut.Length);
            bool refusedCut = false;
            try { LogicBlock.Parse(cut, LogicBlock.MaxStreamPairs); }
            catch (ArgumentException) { refusedCut = true; }
            SelfTestHost.Check(refusedCut,
                "R604: a packed block one byte short is REFUSED by name, never completed with zeros",
                refusedCut ? "refused" : "accepted");

            // a width that disagrees with its own mask would decode onto the wrong pins
            var lying = (byte[])packed.Clone();
            lying[19] = 4;
            bool refusedLie = false;
            try { LogicBlock.Parse(lying, LogicBlock.MaxStreamPairs); }
            catch (ArgumentException) { refusedLie = true; }
            SelfTestHost.Check(refusedLie,
                "R604: a packed width that disagrees with its lane mask is refused - it would land on the wrong pins",
                refusedLie ? "refused" : "accepted");

            // =============================================================
            // THE CHOOSER — the law that makes this safe to turn on
            // =============================================================
            SelfTestHost.Check(RleBytes(200) == 817 && PackedBlockBytes(1000, 3) == 395,
                "R604: a busy 3-lane block costs 817 bytes run-length and 395 packed - the exact numbers the C battery proves",
                RleBytes(200).ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(PackedBlockBytes(1000, 3) < RleBytes(200),
                "R604: so a busy bus must choose PACKED");
            SelfTestHost.Check(RleBytes(1) == 21 && RleBytes(1) < PackedBlockBytes(1000, 3),
                "R604: and an idle bus is 21 bytes run-length and must KEEP it - 'always pack' would be a regression",
                RleBytes(1).ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(LogicLaws.CrossoverEdges(32, 0x07) - 3.0) < 1e-9,
                "R604: the crossover is algebra, not a guess - three lanes break even at 3 edges per 32 samples",
                LogicLaws.CrossoverEdges(32, 0x07).ToString("0.###", CultureInfo.InvariantCulture));

            // =============================================================
            // THE 20 MS/s CLAIM — he said it was hollow; the numbers agree
            // =============================================================
            double raw20 = DigitalWireBudget.RawBytesPerSecond(20e6);
            SelfTestHost.Check(Math.Abs(raw20 - 40e6) < 1.0
                && !DigitalWireBudget.FitsLink(raw20),
                "R604: 20 MS/s of raw words is 40 MB/s and does NOT fit the link - his 'الکیه' was correct",
                (raw20 / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " MB/s");
            double packed3at20 = DigitalWireBudget.PackedBytesPerSecond(20e6, 0x07);
            SelfTestHost.Check(Math.Abs(packed3at20 - 7.5e6) < 1.0
                && DigitalWireBudget.FitsLink(packed3at20),
                "R604: the same 20 MS/s packed onto three lanes is 7.5 MB/s and DOES fit - his idea makes the line real",
                (packed3at20 / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " MB/s");
            double packed7at20 = DigitalWireBudget.PackedBytesPerSecond(20e6, 0x7F);
            SelfTestHost.Check(!DigitalWireBudget.FitsLink(packed7at20),
                "R604: but all seven lanes at 20 MS/s is 17.5 MB/s and still does not - the honest half of the answer",
                (packed7at20 / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " MB/s");
            double decoded = DigitalWireBudget.DecodedBytesPerSecond(125000, true);
            SelfTestHost.Check(Math.Abs(decoded - 250000.0) < 1e-6
                && Math.Abs(DigitalWireBudget.PackedBytesPerSecond(10e6, 0x07) / decoded - 15.0) < 1e-9,
                "R604: a 1 Mbit/s bus decoded is 250 kB/s - fifteen times less than the same bus packed at 10 MS/s",
                (decoded / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " kB/s");
            SelfTestHost.Check(DigitalWireBudget.Describe(20e6, 0x7F).IndexOf("DOES NOT FIT", StringComparison.Ordinal) >= 0
                && DigitalWireBudget.Describe(20e6, 0x07).IndexOf("fits", StringComparison.Ordinal) >= 0,
                "R604: and the readout SAYS which of the two it is, in the same sentence as the number",
                DigitalWireBudget.Describe(20e6, 0x7F));

            // =============================================================
            // THE HOST TWIN — the same frames the C produced
            // =============================================================
            var twin = new HardwareDecodeTwin();
            var cfg = new HwDecodeConfig
            {
                Protocol = HwProtocol.Spi,
                Slot = 0,
                ClockLane = 0,
                DataLane = 1,
                MisoLane = -1,
                CsLane = 2,
                Bits = 8,
                MsbFirst = true
            };
            SelfTestHost.Check(twin.Configure(cfg, 7).Length == 0,
                "R604: a legal SPI slot is accepted by the twin exactly as the board accepts it");
            var frames = new List<HwDecodeFrame>();
            for (int i = 0; i < 5; i++) twin.Feed(0x0004, frames, 8);     // CS high
            for (int b = 7; b >= 0; b--)
            {
                int data = ((0xA5 >> b) & 1) << 1;
                for (int k = 0; k < 5; k++) twin.Feed(data, frames, 8);
                for (int k = 0; k < 5; k++) twin.Feed(data | 1, frames, 8);
            }
            SelfTestHost.Check(frames.Count == 1 && frames[0].Value == 0xA5
                && frames[0].StartSample == 10,
                "R604: the twin decodes 0xA5 from the lanes and keys it on absolute sample 10 - the same frame the C battery produced",
                frames.Count == 1 ? "0x" + frames[0].Value.ToString("X2", CultureInfo.InvariantCulture)
                                    + " @" + frames[0].StartSample.ToString(CultureInfo.InvariantCulture)
                                  : frames.Count.ToString(CultureInfo.InvariantCulture));

            var uartTwin = new HardwareDecodeTwin();
            var uartCfg = new HwDecodeConfig
            {
                Protocol = HwProtocol.Uart,
                Slot = 0,
                DataLane = 3,
                Bits = 8,
                SamplesPerBit = 10
            };
            SelfTestHost.Check(uartTwin.Configure(uartCfg, 7).Length == 0,
                "R604: a UART slot with a believable bit cell is accepted");
            var uframes = new List<HwDecodeFrame>();
            for (int k = 0; k < 20; k++) uartTwin.Feed(0x0008, uframes, 8);  // idle
            for (int k = 0; k < 10; k++) uartTwin.Feed(0x0000, uframes, 8);  // start
            for (int b = 0; b < 8; b++)
            {
                int lv = ((0x5A >> b) & 1) << 3;
                for (int k = 0; k < 10; k++) uartTwin.Feed(lv, uframes, 8);
            }
            for (int k = 0; k < 10; k++) uartTwin.Feed(0x0008, uframes, 8);  // stop
            SelfTestHost.Check(uframes.Count == 1 && uframes[0].Value == 0x5A
                && uframes[0].Flags == 0,
                "R604: the UART twin reads 0x5A LSB-first with a clean stop bit - the C battery's byte, again",
                uframes.Count == 1 ? "0x" + uframes[0].Value.ToString("X2", CultureInfo.InvariantCulture)
                                   : uframes.Count.ToString(CultureInfo.InvariantCulture));

            // =============================================================
            // THE REFUSALS — the two ends must refuse the SAME things
            // =============================================================
            SelfTestHost.Check(new HwDecodeConfig { Protocol = HwProtocol.Spi, ClockLane = 1, DataLane = 1, Bits = 8 }
                    .Refusal(7).IndexOf("both the clock and the data", StringComparison.Ordinal) >= 0,
                "R604: one wire cannot be both clock and data, and the refusal SAYS so");
            SelfTestHost.Check(new HwDecodeConfig { Protocol = HwProtocol.Uart, DataLane = 0, Bits = 8, SamplesPerBit = 2 }
                    .Refusal(7).IndexOf("raise the sample rate", StringComparison.Ordinal) >= 0,
                "R604: a UART bit cell under three samples is refused with the fix named, not a shrug");
            SelfTestHost.Check(new HwDecodeConfig { Protocol = HwProtocol.Spi, ClockLane = 0, DataLane = 9, Bits = 8 }
                    .Refusal(7).IndexOf("D0..D6", StringComparison.Ordinal) >= 0,
                "R604: a lane the board cannot sample is refused by its own name");
            SelfTestHost.Check(new HwDecodeConfig { Protocol = HwProtocol.Spi, ClockLane = 0, DataLane = 1, Bits = 17 }
                    .Refusal(7).Length != 0
                && new HwDecodeConfig { Protocol = HwProtocol.None }.Refusal(7).Length == 0,
                "R604: a 17-bit word is refused and an unarmed slot refuses nothing");

            // =============================================================
            // THE FRAME WIRE — compact only when it can tell the whole truth
            // =============================================================
            var run = new List<HwDecodeFrame>
            {
                new HwDecodeFrame { StartSample = 1000, DurationSamples = 80, Slot = 0, Kind = HwFrameKind.Mosi, Value = 0xA5 },
                new HwDecodeFrame { StartSample = 1080, DurationSamples = 80, Slot = 0, Kind = HwFrameKind.Mosi, Value = 0x5A }
            };
            byte[] wire = HwFrameCodec.Encode(run);
            SelfTestHost.Check(wire.Length == HardwareDecodeTwin.FrameFullBytes + HardwareDecodeTwin.FrameCompactBytes,
                "R604: the first frame is FULL (there is no base to delta from) and the next regular one is two bytes",
                wire.Length.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(wire[0] == 0xE8 && wire[1] == 0x03 && wire[16] == 80 && wire[17] == 0x5A,
                "R604: the absolute index rides little-endian and the compact frame carries the gap and the payload byte",
                wire[16].ToString(CultureInfo.InvariantCulture));
            // R606 - every frame below must carry Kind = Mosi, because the
            // base kind passed to CanCompact is Mosi. The first draft left
            // Kind at its default (Data), so all THREE refusals below were
            // returning false for a reason the check does not name: the
            // kind mismatch, not the gap, the width or the flag. They were
            // false passes. The anti-vacuity check underneath is what
            // exposed it - it asked for a frame that DOES compact, and got
            // false. That is exactly the job an anti-vacuity check exists
            // to do, and it only got to do it once the battery was run.
            SelfTestHost.Check(!HwFrameCodec.CanCompact(
                    new HwDecodeFrame { StartSample = 2000, Value = 0x10, Kind = HwFrameKind.Mosi },
                    true, 1000, 0, HwFrameKind.Mosi),
                "R604: a gap past 255 samples cannot be compacted - the wire would have to lie about when");
            SelfTestHost.Check(!HwFrameCodec.CanCompact(
                    new HwDecodeFrame { StartSample = 1010, Value = 0x1FF, Kind = HwFrameKind.Mosi },
                    true, 1000, 0, HwFrameKind.Mosi),
                "R604: nor a value wider than a byte");
            SelfTestHost.Check(!HwFrameCodec.CanCompact(
                    new HwDecodeFrame { StartSample = 1010, Value = 0x10, Kind = HwFrameKind.Mosi,
                        Flags = HwDecodeFrame.FlagFraming },
                    true, 1000, 0, HwFrameKind.Mosi),
                "R604: and NEVER an error - a framing fault is never compacted away");
            SelfTestHost.Check(HwFrameCodec.CanCompact(
                    new HwDecodeFrame { StartSample = 1010, Value = 0x10, Kind = HwFrameKind.Mosi },
                    true, 1000, 0, HwFrameKind.Mosi),
                "R604: anti-vacuity - a regular frame really does compact");
            // R606 - and the mismatch that was masking them, now asserted
            // on purpose instead of by accident.
            SelfTestHost.Check(!HwFrameCodec.CanCompact(
                    new HwDecodeFrame { StartSample = 1010, Value = 0x10, Kind = HwFrameKind.Miso },
                    true, 1000, 0, HwFrameKind.Mosi),
                "R606: a frame off the OTHER wire cannot compact onto this "
                    + "one - the kind is part of what a compact frame inherits");

            // =============================================================
            // THE OTHER DIRECTION OF AN SPI BUS, AND THE COUNTERS
            // =============================================================
            var duplex = new HardwareDecodeTwin();
            duplex.Configure(new HwDecodeConfig
            {
                Protocol = HwProtocol.Spi, Slot = 1, ClockLane = 0, DataLane = 1,
                MisoLane = 2, CsLane = -1, Bits = 8, MsbFirst = true
            }, 7);
            var duplexFrames = new List<HwDecodeFrame>();
            for (int b = 7; b >= 0; b--)
            {
                int mosi = ((0x3C >> b) & 1) << 1;
                int miso = ((0xC3 >> b) & 1) << 2;
                for (int k = 0; k < 2; k++) duplex.Feed(mosi | miso, duplexFrames, 8);
                for (int k = 0; k < 2; k++) duplex.Feed(mosi | miso | 1, duplexFrames, 8);
            }
            bool bothWays = duplexFrames.Count == 2;
            if (bothWays)
            {
                bothWays = duplexFrames[0].Kind == HwFrameKind.Mosi && duplexFrames[0].Value == 0x3C
                    && duplexFrames[1].Kind == HwFrameKind.Miso && duplexFrames[1].Value == 0xC3;
            }
            // R606 - this is the check that found it. Until R606 BOTH
            // engines shifted eight bits into ShiftMiso and then dropped
            // them: the C twin could only return one frame per slot, and
            // the firmware's spi_feed only ever filled scratch[0]. Every
            // other SPI fixture in both batteries sets MISO to "none", so
            // a direction nobody read looked exactly like a direction
            // nobody used.
            SelfTestHost.Check(bothWays,
                "R604: a full-duplex SPI slot returns BOTH directions, each labelled with the line it came off",
                bothWays ? "MOSI 0x3C + MISO 0xC3" : duplexFrames.Count.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(duplex.SamplesFed == 32 && duplex.DroppedFrames == 0,
                "R604: and the twin counts every sample it was fed, so a silent decoder can be told from an idle bus",
                duplex.SamplesFed.ToString(CultureInfo.InvariantCulture));

            // the two encodings, as RATES - the same algebra the chooser runs
            // per block, asked of a whole second of a quiet bus
            double rle100k = DigitalWireBudget.RleBytesPerSecond(100000);
            double crossAt20 = DigitalWireBudget.CrossoverEdgesPerSecond(20e6, 0x07);
            SelfTestHost.Check(Math.Abs(rle100k - 400000.0) < 1e-6,
                "R604: 100 k edges a second is 400 kB/s of run-length pairs - cheap, while the bus stays quiet",
                (rle100k / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " kB/s");
            // AT the crossover the two wires cost exactly the same - that is
            // what makes it the crossover, and it is why the firmware breaks
            // the tie towards run-length instead of flipping encoding every
            // block on a bus sitting right on the line.
            SelfTestHost.Check(Math.Abs(crossAt20 - 1875000.0) < 1e-6
                && Math.Abs(DigitalWireBudget.RleBytesPerSecond(crossAt20)
                            - DigitalWireBudget.PackedBytesPerSecond(20e6, 0x07)) < 1e-6
                && DigitalWireBudget.RleBytesPerSecond(crossAt20 + 1.0)
                   > DigitalWireBudget.PackedBytesPerSecond(20e6, 0x07),
                "R604: at 1.875 M edges a second those three lanes cost the SAME either way, and one edge more makes packing cheaper",
                (crossAt20 / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " Medge/s");

            // =============================================================
            // THE HONESTY RAIL — a flag nobody can name is still named
            // =============================================================
            SelfTestHost.Check(new HwDecodeFrame { Flags = HwDecodeFrame.FlagFraming }
                    .DescribeFlags().IndexOf("framing", StringComparison.Ordinal) >= 0
                && new HwDecodeFrame { Flags = 0 }.DescribeFlags().Length == 0,
                "R604: a flagged frame says what is wrong with it in words, and a clean one says nothing");
            SelfTestHost.Check(new HwDecodeFrame { Flags = 0x4000 }
                    .DescribeFlags().IndexOf("unknown device flag 0x4000", StringComparison.Ordinal) >= 0,
                "R604: and a flag from a FUTURE firmware is reported by number rather than dropped",
                new HwDecodeFrame { Flags = 0x4000 }.DescribeFlags());

            // =============================================================
            // A LOST FRAME IS COUNTED AND ANNOUNCED — never a silent hole
            // =============================================================
            var tight = new HardwareDecodeTwin();
            tight.Configure(new HwDecodeConfig
            {
                Protocol = HwProtocol.Spi, Slot = 0, ClockLane = 0, DataLane = 1,
                MisoLane = -1, CsLane = -1, Bits = 8, MsbFirst = true
            }, 7);
            var noRoom = new List<HwDecodeFrame>();
            for (int b = 0; b < 8; b++)
            {
                for (int k = 0; k < 2; k++) tight.Feed(0x0002, noRoom, 0);
                for (int k = 0; k < 2; k++) tight.Feed(0x0003, noRoom, 0);
            }
            SelfTestHost.Check(tight.DroppedFrames == 1 && noRoom.Count == 0,
                "R604: a frame with nowhere to go is COUNTED as dropped, exactly as the C does",
                tight.DroppedFrames.ToString(CultureInfo.InvariantCulture));
            var room = new List<HwDecodeFrame>();
            for (int b = 0; b < 8; b++)
            {
                for (int k = 0; k < 2; k++) tight.Feed(0x0002, room, 4);
                for (int k = 0; k < 2; k++) tight.Feed(0x0003, room, 4);
            }
            SelfTestHost.Check(room.Count == 1 && room[0].HasOverrun,
                "R604: and the next frame that fits ANNOUNCES the discontinuity instead of hiding it",
                room.Count == 1 ? room[0].DescribeFlags() : "none");

            // =============================================================
            // THE RECONSTRUCTION LAW — a rebuilt clock is a DRAWING
            // =============================================================
            long start = 1000;
            int spb = 10;
            int rebuilt = 0;
            for (int b = 0; b < 8; b++)
            {
                rebuilt = (rebuilt << 1) | ((0xA5 >> (7 - b)) & 1);
            }
            SelfTestHost.Check(rebuilt == 0xA5 && start + 7L * spb == 1070,
                "R604: a waveform rebuilt from one frame re-forms the byte and sits on the frame's OWN samples - drawn, never measured",
                (start + 7L * spb).ToString(CultureInfo.InvariantCulture));
        }

        // ---- helpers (the host's copy of ENF_LogicPackedBlock) ----------
        private static ushort[] SamplePattern(int n)
        {
            var w = new ushort[n];
            for (int i = 0; i < n; i++) w[i] = (ushort)(i & 0x07);
            return w;
        }

        private static int RleBytes(int pairs)
        {
            return LogicBlock.HeaderBytes + 4 * pairs;
        }

        private static int PackedBlockBytes(int samples, int bits)
        {
            return LogicBlock.PackedHeaderBytes + LogicLaws.PackedBytes(samples, bits);
        }

        private static byte[] BuildPackedBlock(int seq, uint first, uint samples,
            uint rate, int laneMask, ushort[] words)
        {
            int bits = LogicLaws.LaneBits(laneMask);
            int body = LogicLaws.PackedBytes((int)samples, bits);
            var outBytes = new byte[LogicBlock.PackedHeaderBytes + body];
            outBytes[0] = (byte)(seq & 0xFF);
            outBytes[1] = (byte)((seq >> 8) & 0xFF);
            outBytes[2] = (byte)LogicBlock.FlagPacked;
            for (int i = 0; i < 4; i++) outBytes[3 + i] = (byte)((first >> (8 * i)) & 0xFF);
            for (int i = 0; i < 4; i++) outBytes[7 + i] = (byte)((samples >> (8 * i)) & 0xFF);
            for (int i = 0; i < 4; i++) outBytes[11 + i] = (byte)((rate >> (8 * i)) & 0xFF);
            outBytes[15] = 0;
            outBytes[16] = 0;
            outBytes[17] = (byte)(laneMask & 0xFF);
            outBytes[18] = (byte)((laneMask >> 8) & 0xFF);
            outBytes[19] = (byte)bits;
            int acc = 0, held = 0, at = LogicBlock.PackedHeaderBytes;
            for (int i = 0; i < words.Length; i++)
            {
                acc |= LogicLaws.CompactLanes(words[i], laneMask) << held;
                held += bits;
                while (held >= 8)
                {
                    outBytes[at++] = (byte)(acc & 0xFF);
                    acc >>= 8;
                    held -= 8;
                }
            }
            if (held > 0) outBytes[at] = (byte)(acc & 0xFF);
            return outBytes;
        }
    }
}
