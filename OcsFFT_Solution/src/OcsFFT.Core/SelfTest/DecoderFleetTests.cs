// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / DecoderFleetTests.cs
// ---------------------------------------------------------------------------
// R605 — the host's half of the fleet battery.
//
// Every constant here was produced three times before it was written:
//
//   1. tools/mirrors/mirror_r605_decoder_fleet.py    133 laws
//        independent reference engines, in Python, written FIRST
//   2. firmware/enf/tests/test_host.c                435/435, ASan+UBSan
//        the real C the board compiles, run on a PC
//   3. this file
//        the host twin, asserting the SAME numbers
//
// A disagreement between any two of them is a bug in one of them, and
// finding it here costs a test run instead of a bench session.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DecoderFleetTests
    {
        public static void Run()
        {
            // =============================================================
            // THE CATALOGUE — all sixteen placed, none forgotten
            // =============================================================
            SelfTestHost.Check(DecoderFleet.All.Count == 18,
                "R605: every one of the app's eighteen decoders is in the catalogue",
                DecoderFleet.All.Count.ToString(CultureInfo.InvariantCulture));

            // AND the catalogue is checked against the REAL registry, by
            // name, so the two can never drift apart again. The first draft
            // of the catalogue guessed six names wrong - "DMX" for "DMX512",
            // "Parallel" for "Parallel bus" - and every one of them would
            // have made the feature silently do nothing at runtime.
            var registry = new Enf.OcsFFT.Core.Signals.Decoders.IDecoder[]
            {
                new Enf.OcsFFT.Core.Signals.Decoders.ActivityDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.UartDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.I2cDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.ModbusRtuDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.ModbusAsciiDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.ParallelBusDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.LinDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.OneWireDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.CanWireDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.I2sDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.ManchesterDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.SmbusDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.Ps2Decoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.NecIrDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.DmxDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.JtagDecoder(),
                new Enf.OcsFFT.Core.Signals.Decoders.CanFdWireDecoder()
            };
            string missing = null;
            for (int i = 0; i < registry.Length; i++)
            {
                if (DecoderFleet.Find(registry[i].Name) == null) missing = registry[i].Name;
            }
            SelfTestHost.Check(missing == null,
                "R605: and every decoder the Logic Analyzer actually offers is FOUND in it, by its own name",
                missing == null ? "all " + registry.Length : "missing " + missing);
            SelfTestHost.Check(registry.Length == DecoderFleet.All.Count,
                "R605: the two lists are the same length, so the catalogue invents nothing either",
                registry.Length + " vs " + DecoderFleet.All.Count);

            int engines = 0, layers = 0, hostOnly = 0;
            bool everyReasonGiven = true;
            for (int i = 0; i < DecoderFleet.All.Count; i++)
            {
                HwDecoderEntry e = DecoderFleet.All[i];
                if (e.Tier == HwDecodeTier.BoardEngine) engines++;
                else if (e.Tier == HwDecodeTier.BoardLayer) layers++;
                else hostOnly++;
                if (string.IsNullOrEmpty(e.Reason)) everyReasonGiven = false;
            }
            SelfTestHost.Check(engines == 10 && layers == 5 && hostOnly == 3,
                "R605: ten run as their own engine on the board, five ride one of those engines, three stay here",
                engines + "/" + layers + "/" + hostOnly);
            SelfTestHost.Check(everyReasonGiven,
                "R605: and every single one carries the REASON it is where it is - no decoder is placed by fiat");

            bool layersRideRealEngines = true;
            for (int i = 0; i < DecoderFleet.All.Count; i++)
            {
                HwDecoderEntry e = DecoderFleet.All[i];
                if (e.Tier != HwDecodeTier.BoardLayer) continue;
                if ((HwProtocols.CurrentCaps & (1 << (int)e.Primitive)) == 0)
                {
                    layersRideRealEngines = false;
                }
            }
            SelfTestHost.Check(layersRideRealEngines,
                "R605: every layered decoder rides a primitive the board really runs - SMBus on I2C, Modbus and LIN and DMX on UART");
            SelfTestHost.Check(HwProtocols.CurrentCaps == 0x07FE
                && (HwProtocols.CurrentCaps & 1) == 0,
                "R605: the caps word advertises exactly protocols 1..10 and never advertises None",
                "0x" + HwProtocols.CurrentCaps.ToString("X4", CultureInfo.InvariantCulture));

            // =============================================================
            // WHERE A DECODER RUNS — asked, never assumed
            // =============================================================
            SelfTestHost.Check(DecoderFleet.PlanFor("I2C", HwProtocols.CurrentCaps) == "board",
                "R605: a known protocol on a current board runs on the board",
                DecoderFleet.PlanFor("I2C", HwProtocols.CurrentCaps));
            SelfTestHost.Check(DecoderFleet.PlanFor("SMBus", HwProtocols.CurrentCaps) == "board + host layer",
                "R605: SMBus rides the board's I2C engine and this side adds the PEC - one engine, two decoders");
            SelfTestHost.Check(DecoderFleet.PlanFor("CAN", HwProtocols.CurrentCaps)
                    .IndexOf("bit stuffing", StringComparison.Ordinal) >= 0,
                "R605: CAN says WHY it stays on the host instead of just failing quietly",
                DecoderFleet.PlanFor("CAN", HwProtocols.CurrentCaps));
            SelfTestHost.Check(DecoderFleet.PlanFor("I2C", 0).IndexOf("firmware", StringComparison.Ordinal) >= 0,
                "R605: an un-flashed board answers caps = 0 and every decoder falls back BY NAME",
                DecoderFleet.PlanFor("I2C", 0));
            SelfTestHost.Check(DecoderFleet.PlanFor("Modbus RTU", 1 << (int)HwProtocol.I2c)
                    .IndexOf("Uart", StringComparison.Ordinal) >= 0,
                "R605: a board with I2C but no UART cannot serve Modbus, and names the engine it is missing");
            SelfTestHost.Check(DecoderFleet.OffloadableCount(HwProtocols.CurrentCaps) == 15
                && DecoderFleet.OffloadableCount(0) == 0,
                "R605: fifteen of the eighteen get help from a current board, and none at all from an old one",
                DecoderFleet.OffloadableCount(HwProtocols.CurrentCaps).ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(DecoderFleet.Find("nonsense") == null
                && DecoderFleet.Describe("nonsense", 0).IndexOf("not one of", StringComparison.Ordinal) >= 0,
                "R605: and a name that is not one of the sixteen is refused rather than half-handled");
            SelfTestHost.Check(DecoderFleet.Describe("1-Wire", HwProtocols.CurrentCaps)
                    .IndexOf("low duration", StringComparison.Ordinal) >= 0,
                "R605: the readout beside a decoder says where it runs AND how, in one sentence",
                DecoderFleet.Describe("1-Wire", HwProtocols.CurrentCaps));

            // =============================================================
            // D6 — the integer bit cell corrupts bytes. The headline.
            // =============================================================
            long exact = BitCell.Q16Of(1000000L, 115200L);
            SelfTestHost.Check(exact == 568889L,
                "R605 D6: at 1 MS/s and 115200 baud the true bit cell is 8.68 samples, to a part in 65,536",
                (exact / 65536.0).ToString("0.####", CultureInfo.InvariantCulture));
            SelfTestHost.Check((exact >> 16) == 8L,
                "R605 D6: and a whole-sample field can only hold 8 of them");
            double drift = BitCell.DriftCells(1000000.0, 115200.0, 9);
            SelfTestHost.Check(drift > 0.5,
                "R605 D6: so by the stop bit the truncated decoder has walked MORE THAN HALF a cell - it reads the neighbouring bit",
                drift.ToString("0.###", CultureInfo.InvariantCulture));
            SelfTestHost.Check(BitCell.WholeCellCorrupts(1000000.0, 115200.0),
                "R605 D6: which is a CORRUPTION, not a rounding nit - and it is named as one");
            SelfTestHost.Check(!BitCell.WholeCellCorrupts(20000000.0, 115200.0),
                "R605 D6: anti-vacuity - at 20 MS/s the same baud has 173 samples a cell and is fine",
                BitCell.DriftCells(20000000.0, 115200.0, 9).ToString("0.###", CultureInfo.InvariantCulture));

            // the exact cell holds across the grid, not at one lucky pair
            double worst = 0.0;
            int pairs = 0;
            long[] rates = { 1000000L, 2000000L, 5000000L, 10000000L, 20000000L };
            long[] bauds = { 9600L, 19200L, 38400L, 57600L, 115200L, 230400L, 460800L, 921600L };
            for (int r = 0; r < rates.Length; r++)
            {
                for (int b = 0; b < bauds.Length; b++)
                {
                    long cell = BitCell.Q16Of(rates[r], bauds[b]);
                    if (cell < BitCell.MinQ16) continue;
                    pairs++;
                    double trueCell = rates[r] / (double)bauds[b];
                    for (int bit = 0; bit < 10; bit++)
                    {
                        double want = trueCell * (bit + 1.5);
                        double got = (cell + (cell >> 1) + bit * cell) / 65536.0;
                        double err = Math.Abs(want - got) / trueCell;
                        if (err > worst) worst = err;
                    }
                }
            }
            SelfTestHost.Check(pairs >= 30,
                "R605 D6: the rate/baud sweep really covered the grid",
                pairs.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(worst < 0.001,
                "R605 D6: and across every pair in it the 16.16 instant never leaves a thousandth of a cell - the drift is GONE, not reduced",
                worst.ToString("0.#########", CultureInfo.InvariantCulture));
            SelfTestHost.Check(BitCell.Q16Of(30000L, 10000L) == BitCell.MinQ16
                && BitCell.Q16Of(29999L, 10000L) < BitCell.MinQ16,
                "R605 D6: three samples a bit is exactly 3.0 cells, and a hair under is refused by the same comparison");

            // and a real configuration refuses with the fix named
            var slow = new HwDecodeConfig
            {
                Protocol = HwProtocol.Uart, DataLane = 0, Bits = 8,
                CellQ16 = BitCell.Q16Of(100000L, 115200L)
            };
            SelfTestHost.Check(slow.Refusal(7).IndexOf("raise the sample rate", StringComparison.Ordinal) >= 0,
                "R605 D6: a bit cell under three samples is refused with the fix named, not a shrug");

            // =============================================================
            // D7 — a clipped duration must say it was clipped
            // =============================================================
            int flags = 0;
            SelfTestHost.Check(HardwareDecodeTwin.ClampDuration(300L, ref flags) == 300 && flags == 0,
                "R605 D7: a short frame keeps its exact span and raises nothing");
            flags = 0;
            SelfTestHost.Check(HardwareDecodeTwin.ClampDuration(65535L, ref flags) == 65535 && flags == 0,
                "R605 D7: a frame exactly at the ceiling is still exact");
            flags = 0;
            SelfTestHost.Check(HardwareDecodeTwin.ClampDuration(65536L, ref flags) == 65535
                && flags == HwDecodeFrame.FlagLong,
                "R605 D7: one sample past it saturates AND raises LONG - R604 clipped in silence");
            SelfTestHost.Check(new HwDecodeFrame { Flags = HwDecodeFrame.FlagLong }
                    .DescribeFlags().IndexOf("clipped", StringComparison.Ordinal) >= 0,
                "R605 D7: and the row says the number it is showing is clipped",
                new HwDecodeFrame { Flags = HwDecodeFrame.FlagLong }.DescribeFlags());

            // where it is actually reachable - derived, not assumed
            long uartOverflowBaud = (long)(10 * 20000000.0 / 65535.0);
            SelfTestHost.Check(uartOverflowBaud == 3051L,
                "R605 D7: at 20 MS/s every UART slower than 3051 baud overflows the duration field",
                uartOverflowBaud.ToString(CultureInfo.InvariantCulture));
            flags = 0;
            HardwareDecodeTwin.ClampDuration(10L * 20000000L / 2400L, ref flags);
            SelfTestHost.Check(flags == HwDecodeFrame.FlagLong,
                "R605 D7: so a 2400-baud byte - a real legacy rate - is clipped and must admit it");
            flags = 0;
            HardwareDecodeTwin.ClampDuration(10L * 20000000L / 4800L, ref flags);
            SelfTestHost.Check(flags == 0,
                "R605 D7: while 4800 baud still fits, which is why the flag is per frame and not per protocol");

            // =============================================================
            // D8 — the budget, and the refusal that comes BEFORE the capture
            // =============================================================
            var spiFull = new HwDecodeConfig
            {
                Protocol = HwProtocol.Spi, ClockLane = 0, DataLane = 1,
                MisoLane = 2, CsLane = 3, Bits = 8
            };
            var spiThin = new HwDecodeConfig
            {
                Protocol = HwProtocol.Spi, ClockLane = 0, DataLane = 1,
                MisoLane = -1, CsLane = -1, Bits = 8
            };
            var uart = new HwDecodeConfig
            {
                Protocol = HwProtocol.Uart, DataLane = 4, Bits = 8, SamplesPerBit = 10
            };
            // R656 (B13) SUPERSEDES R605 D8's three cost claims. R605 said
            // the cost "follows the WIRING"; nothing had ever measured it.
            // tools/offload_parity benchmarks the real firmware engine and
            // the fleet's per-sample cost spans 1.5x where the formula spanned
            // 3.3x - a lane is a shift on a word already in hand, not a read.
            // The worst case was an 8-lane parallel slot over-charged by 277%
            // and REFUSED. Kept from R605: the absolute scale and the rule
            // that a refusal leans pessimistic.
            SelfTestHost.Check(DecodeBudget.WorkUnits(spiFull) == DecodeBudget.WorkUnitsPerSlot,
                "R656: a fully wired SPI slot costs the flat per-slot charge - its wiring does not price it",
                DecodeBudget.WorkUnits(spiFull).ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(DecodeBudget.WorkUnits(spiThin) == DecodeBudget.WorkUnitsPerSlot,
                "R656: and clock-plus-MOSI costs exactly the same, because it measured the same");
            SelfTestHost.Check(DecodeBudget.WorkUnits(uart)
                    == DecodeBudget.WorkUnitsPerSlot + DecodeBudget.WorkUnitsVote,
                "R656: UART costs one unit more - the vote window is the one thing that really is extra work");
            SelfTestHost.Check(DecodeBudget.WorkUnits(new HwDecodeConfig
                {
                    Protocol = HwProtocol.Uart, DataLane = 4, Bits = 8, SamplesPerBit = 3
                }) == DecodeBudget.WorkUnitsPerSlot,
                "R656: a UART cell too narrow to vote in pays the flat rate, because it does no extra work");
            SelfTestHost.Check(DecodeBudget.WorkUnitsPerSlot == 4 && DecodeBudget.WorkUnitsVote == 1,
                "R656: and the two constants are the firmware's ENF_DEC_WU_PER_SLOT and ENF_DEC_WU_VOTE");
            SelfTestHost.Check(Math.Abs(DecodeBudget.Available(20000000.0) - 4.0) < 1e-9,
                "R605 D8: at 20 MS/s the whole 480 MHz core affords exactly four work units a sample",
                DecodeBudget.Available(20000000.0).ToString("0.##", CultureInfo.InvariantCulture));

            var one = new List<HwDecodeConfig>();
            one.Add(spiFull);
            SelfTestHost.Check(DecodeBudget.Fits(one, 20000000.0, 1.0),
                "R656: ONE fully wired SPI slot at 20 MS/s is ACCEPTED - the old refusal priced wires, not work");
            SelfTestHost.Check(DecodeBudget.Fits(one, 20000000.0, 2.0),
                "R605 D8: and the run fast path only has to average TWO samples a run to close it");
            var thin = new List<HwDecodeConfig>();
            thin.Add(spiThin);
            SelfTestHost.Check(DecodeBudget.Fits(thin, 20000000.0, 1.0),
                "R605 D8: clock-plus-MOSI alone fits sample by sample, which is why the refusal must name the wiring");
            thin.Add(uart);
            SelfTestHost.Check(!DecodeBudget.Fits(thin, 20000000.0, 1.0),
                "R605 D8: adding a UART to it does not, and the board says so before the capture starts");
            SelfTestHost.Check(DecodeBudget.Fits(thin, 1000000.0, 1.0),
                "R605 D8: while the same pair fits comfortably at 1 MS/s");
            SelfTestHost.Check(Math.Abs(DecodeBudget.Needed(thin, 1.0)
                    - (2 * DecodeBudget.WorkUnitsPerSlot + DecodeBudget.WorkUnitsVote)) < 1e-9,
                "R605 D8 (intact, R656 numbers): the cost it reports is still the SUM of the slots, never a verdict with no arithmetic behind it",
                DecodeBudget.Needed(thin, 1.0).ToString("0.##", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(DecodeBudget.MaxRate(thin, 1.0) - 8888888.888888889) < 1.0,
                "R605 D8 (intact, R656 numbers): and it still quotes the highest rate that WOULD work - 8.89 MS/s for this pair",
                (DecodeBudget.MaxRate(thin, 1.0) / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " MS/s");
            SelfTestHost.Check(DecodeBudget.Describe(thin, 20000000.0, 1.0)
                    .IndexOf("DOES NOT FIT", StringComparison.Ordinal) >= 0
                && DecodeBudget.Describe(thin, 1000000.0, 1.0)
                    .IndexOf("fits", StringComparison.Ordinal) >= 0,
                "R605 D8: and the readout SAYS which of the two it is, with both numbers in the sentence",
                DecodeBudget.Describe(thin, 20000000.0, 1.0));
            SelfTestHost.Check(DecodeBudget.Needed(null, 1.0) == 0.0
                && DecodeBudget.Fits(new List<HwDecodeConfig>(), 20000000.0, 1.0),
                "R605 D8: an empty configuration costs nothing and is never refused");

            // =============================================================
            // THE FLEET'S REFUSALS — the two ends must refuse the SAME things
            // =============================================================
            SelfTestHost.Check(new HwDecodeConfig
            {
                Protocol = HwProtocol.Parallel, ClockLane = 2, BaseLane = 0, Lanes = 4, Bits = 8, DataLane = 0
            }.Refusal(7).IndexOf("latch itself", StringComparison.Ordinal) >= 0,
                "R605: a strobe INSIDE the data field it latches is refused - it would latch itself");
            SelfTestHost.Check(new HwDecodeConfig
            {
                Protocol = HwProtocol.Parallel, ClockLane = 6, BaseLane = 4, Lanes = 4, Bits = 8, DataLane = 4
            }.Refusal(7).IndexOf("runs off the end", StringComparison.Ordinal) >= 0,
                "R605: and a bus that runs off the end of the board's lanes is refused by name");
            SelfTestHost.Check(new HwDecodeConfig
            {
                Protocol = HwProtocol.I2s, ClockLane = 0, WsLane = 0, DataLane = 2, Bits = 8
            }.Refusal(7).IndexOf("cannot share a wire", StringComparison.Ordinal) >= 0,
                "R605: I2S word-select sharing the clock pin is refused");
            SelfTestHost.Check(new HwDecodeConfig
            {
                Protocol = HwProtocol.OneWire, DataLane = 0, Bits = 8,
                CellQ16 = 700L * BitCell.Q16, ResetQ16 = 700L * BitCell.Q16
            }.Refusal(7).IndexOf("told apart", StringComparison.Ordinal) >= 0,
                "R605: a 1-Wire reset threshold no longer than a bit slot is refused - it could not tell a reset from a write-0");
            SelfTestHost.Check(new HwDecodeConfig
            {
                Protocol = HwProtocol.I2c, ClockLane = 1, DataLane = 1, Bits = 8
            }.Refusal(7).IndexOf("both the clock and the data", StringComparison.Ordinal) >= 0,
                "R605: and one wire cannot be both SCL and SDA either");
            SelfTestHost.Check(new HwDecodeConfig
            {
                Protocol = HwProtocol.I2c, ClockLane = 0, DataLane = 1, Bits = 8
            }.Refusal(7).Length == 0,
                "R605: anti-vacuity - a legal I2C slot really is accepted");

            // =============================================================
            // EVERY KIND HAS A NAME — a row must never make him decode twice
            // =============================================================
            SelfTestHost.Check(new HwDecodeFrame { Kind = HwFrameKind.Tdi }.KindLabel() == "TDI"
                && new HwDecodeFrame { Kind = HwFrameKind.Tdo }.KindLabel() == "TDO",
                "R605: JTAG's two directions are named TDI and TDO on the row, never 8 and 9");
            SelfTestHost.Check(new HwDecodeFrame { Kind = HwFrameKind.Addr }.KindLabel() == "address"
                && new HwDecodeFrame { Kind = HwFrameKind.Start }.KindLabel() == "START"
                && new HwDecodeFrame { Kind = HwFrameKind.Stop }.KindLabel() == "STOP",
                "R605: and so are I2C's address, START and STOP");
            SelfTestHost.Check(new HwDecodeFrame { Kind = HwFrameKind.Left }.KindLabel() == "left"
                && new HwDecodeFrame { Kind = HwFrameKind.Right }.KindLabel() == "right"
                && new HwDecodeFrame { Kind = HwFrameKind.Reset }.KindLabel() == "reset"
                && new HwDecodeFrame { Kind = HwFrameKind.Presence }.KindLabel() == "presence",
                "R605: I2S's two channels, and 1-Wire's reset and presence");
            SelfTestHost.Check(new HwDecodeFrame { Kind = (HwFrameKind)42 }
                    .KindLabel().IndexOf("device kind 42", StringComparison.Ordinal) >= 0,
                "R605: and a kind from a FUTURE firmware is reported by number rather than dropped",
                new HwDecodeFrame { Kind = (HwFrameKind)42 }.KindLabel());

            // =============================================================
            // THE LAW OF THE ROUND — the fast path IS the decoder
            // =============================================================
            var cfg = new HwDecodeConfig
            {
                Protocol = HwProtocol.Spi, Slot = 0, ClockLane = 0, DataLane = 1,
                MisoLane = -1, CsLane = -1, Bits = 8, MsbFirst = true
            };
            var sampleTwin = new HardwareDecodeTwin();
            var runTwin = new HardwareDecodeTwin();
            sampleTwin.Configure(cfg, 7);
            runTwin.Configure(cfg, 7);
            var byRun = new List<HwDecodeFrame>();
            var bySample = new List<HwDecodeFrame>();
            var stream = new List<int>();
            for (int b = 7; b >= 0; b--)
            {
                int data = ((0xA5 >> b) & 1) << 1;
                for (int k = 0; k < 3; k++) stream.Add(data);
                for (int k = 0; k < 3; k++) stream.Add(data | 1);
            }
            for (int i = 0; i < stream.Count; i++) sampleTwin.Feed(stream[i], bySample, 8);
            int at = 0;
            int runs = 0;
            while (at < stream.Count)
            {
                int j = at;
                while (j < stream.Count && stream[j] == stream[at]) j++;
                runTwin.FeedRun(stream[at], j - at, byRun, 8);
                runs++;
                at = j;
            }
            bool identical = byRun.Count == bySample.Count && bySample.Count == 1;
            if (identical)
            {
                identical = byRun[0].StartSample == bySample[0].StartSample
                    && byRun[0].DurationSamples == bySample[0].DurationSamples
                    && byRun[0].Value == bySample[0].Value
                    && byRun[0].Flags == bySample[0].Flags
                    && byRun[0].Kind == bySample[0].Kind;
            }
            SelfTestHost.Check(identical,
                "R605: the run path and the sample path produce a byte-identical frame - same value, same ABSOLUTE index, same flags",
                identical ? "0x" + byRun[0].Value.ToString("X2", CultureInfo.InvariantCulture)
                            + " @" + byRun[0].StartSample.ToString(CultureInfo.InvariantCulture)
                          : byRun.Count + " vs " + bySample.Count);
            SelfTestHost.Check(runs * 2 <= stream.Count,
                "R605: and the stream really collapsed - the comparison was not run against runs of length one",
                runs + " runs for " + stream.Count + " samples");

            var edge = new HardwareDecodeTwin();
            edge.Configure(cfg, 7);
            var sink = new List<HwDecodeFrame>();
            SelfTestHost.Check(edge.FeedRun(0, 0, sink, 8) == 0 && edge.SamplesFed == 0,
                "R605: a run of ZERO emits nothing and does not move the clock");
            edge.FeedRun(0, 1, sink, 8);
            SelfTestHost.Check(edge.SamplesFed == 1,
                "R605: and a run of ONE advances it by exactly one sample - the boundary nobody tests",
                edge.SamplesFed.ToString(CultureInfo.InvariantCulture));

            // =============================================================
            // R747 (LA logic audit L2): the Timing view's two halves sit on
            // ONE axis. Before this check the run struct carried
            // FirstSample = origin + start beside StartSeconds = start / rate,
            // so a view built from sample 5000 said "first sample 5000,
            // starts at 0.000 s" and its DurationSeconds was measured on an
            // axis nobody was looking at. The check is written to fail on
            // exactly that disagreement: the sample index and the time must
            // name the same instant, at three different origins.
            // =============================================================
            bool timingAxesAgree = true;
            string timingDetail = string.Empty;
            foreach (long origin in new long[] { 0L, 5000L, 123456789L })
            {
                var levels = new List<int> { 0, 0, 1, 1, 1, 0 };
                // R747: `timingRuns`, not `runs` — the enclosing method already
                // owns an `int runs` (the R605 collapse counter), and C# forbids
                // a local from shadowing an enclosing local even inside a nested
                // block (CS0136). The build caught it; nothing else did.
                List<TimingRun> timingRuns = TimingView.Build(0, levels, origin, 1000000.0,
                    TimingEvidence.Observed);
                if (timingRuns.Count != 3) { timingAxesAgree = false; timingDetail = timingRuns.Count + " runs"; break; }
                for (int tr = 0; tr < timingRuns.Count; tr++)
                {
                    double fromSample = timingRuns[tr].FirstSample / 1000000.0;
                    double fromTime = timingRuns[tr].StartSeconds;
                    double endSample = (timingRuns[tr].LastSample + 1) / 1000000.0;
                    if (Math.Abs(fromSample - fromTime) > 1e-12
                        || Math.Abs(endSample - timingRuns[tr].EndSeconds) > 1e-12
                        || Math.Abs(timingRuns[tr].DurationSeconds
                            - (timingRuns[tr].LastSample - timingRuns[tr].FirstSample + 1) / 1000000.0) > 1e-12)
                    {
                        timingAxesAgree = false;
                        timingDetail = "origin " + origin.ToString(CultureInfo.InvariantCulture)
                            + " run " + tr.ToString(CultureInfo.InvariantCulture)
                            + ": FirstSample=" + timingRuns[tr].FirstSample.ToString(CultureInfo.InvariantCulture)
                            + " -> " + fromSample.ToString("R", CultureInfo.InvariantCulture)
                            + " s, StartSeconds=" + fromTime.ToString("R", CultureInfo.InvariantCulture)
                            + " s";
                        break;
                    }
                }
                if (!timingAxesAgree) break;
            }
            SelfTestHost.Check(timingAxesAgree,
                "R747: a Timing run's sample index and its seconds name the same instant at every origin",
                timingDetail);

            // The truncated-run contract: a run that touches the end is
            // reported AT the end, so a caller can tell it apart from a
            // complete interval. Checked because Build's own summary
            // promises it and nothing called Build before R747.
            var tailLevels = new List<int> { 1, 1, 1, 1 };
            List<TimingRun> tail = TimingView.Build(3, tailLevels, 10L, 1000.0,
                TimingEvidence.Drawn);
            SelfTestHost.Check(tail.Count == 1
                    && tail[0].FirstSample == 10L && tail[0].LastSample == 13L
                    && tail[0].Lane == 3 && tail[0].Evidence == TimingEvidence.Drawn,
                "R747: one flat lane is one run, reported at its own origin and its own evidence",
                tail.Count == 0 ? "no runs"
                    : tail[0].FirstSample.ToString(CultureInfo.InvariantCulture) + ".."
                      + tail[0].LastSample.ToString(CultureInfo.InvariantCulture));

            // =============================================================
            // R747 (LA logic audit L2): the two surface bars must not
            // contradict each other. Under a rebuilt clock the raw bar
            // says "contains a RECONSTRUCTED lane"; the Timing bar used
            // to be asked a per-LANE question with a constant `false` and
            // answered DerivedFromConfig, leaving TimingEvidence.Drawn a
            // value no caller could ever produce. Checked as a MATRIX so
            // the reachable-source states are enumerated, not sampled:
            // the arbiter sets RawLanesOnWire and ClockIsDrawn from one
            // enum, so they are never both true.
            // =============================================================
            var rebuilt = new DecodeSourceDecision
            {
                Requested = DecodeSource.BoardRebuiltClock,
                Actual = DecodeSource.BoardRebuiltClock,
                Label = DecodeSourceArbiter.LabelOf(DecodeSource.BoardRebuiltClock),
                RawLanesOnWire = false,
                ClockIsDrawn = true
            };
            var boardOnly = new DecodeSourceDecision
            {
                Requested = DecodeSource.Board,
                Actual = DecodeSource.Board,
                Label = DecodeSourceArbiter.LabelOf(DecodeSource.Board),
                RawLanesOnWire = false,
                ClockIsDrawn = false
            };
            var onHost = new DecodeSourceDecision
            {
                Requested = DecodeSource.Host,
                Actual = DecodeSource.Host,
                Label = DecodeSourceArbiter.LabelOf(DecodeSource.Host),
                RawLanesOnWire = true,
                ClockIsDrawn = false
            };

            ViewClaims rebuiltTiming = DecodeViewSwitch.ClaimsFor(DecodeView.Timing, rebuilt);
            TimingEvidence rebuiltEvidence =
                DecodeViewSwitch.EvidenceForView(DecodeView.Timing, rebuilt);
            SelfTestHost.Check(rebuiltTiming.ContainsDrawnLane
                    && rebuiltEvidence == TimingEvidence.Drawn,
                "R747: under a rebuilt clock the Timing bar and the raw bar agree - both name the drawing",
                rebuiltEvidence.ToString() + ", containsDrawn="
                    + rebuiltTiming.ContainsDrawnLane.ToString());

            SelfTestHost.Check(DecodeViewSwitch.EvidenceForView(DecodeView.Timing, boardOnly)
                        == TimingEvidence.DerivedFromConfig
                    && DecodeViewSwitch.EvidenceForView(DecodeView.Timing, onHost)
                        == TimingEvidence.Observed
                    && DecodeViewSwitch.EvidenceForView(DecodeView.Timing, null)
                        == TimingEvidence.Observed,
                "R747: and the other three source states keep their own answer - derived, observed, unknown");

            // The per-lane question and the per-view question must AGREE
            // exactly where they ask the same thing: the drawn clock lane
            // inside a view that shows it. They are ALLOWED to differ
            // anywhere else, and must — a non-clock lane under a rebuilt
            // clock really is DerivedFromConfig even though the table that
            // holds it also contains a drawing. That difference is the
            // reason both functions exist; asserting a blanket equality
            // would have been a test of the author's wish, not the law.
            SelfTestHost.Check(DecodeViewSwitch.EvidenceFor(rebuilt, true)
                        == DecodeViewSwitch.EvidenceForView(DecodeView.Timing, rebuilt)
                    && DecodeViewSwitch.EvidenceFor(rebuilt, false)
                        == TimingEvidence.DerivedFromConfig
                    && DecodeViewSwitch.EvidenceFor(rebuilt, false)
                        != DecodeViewSwitch.EvidenceForView(DecodeView.Timing, rebuilt),
                "R747: the lane question and the view question agree on the drawn lane and honestly differ on the others");

            // The bar's word is prose, not an enum name. A readout that
            // prints \"DerivedFromConfig\" is the same defect as a drawing
            // that cannot be told from a measurement.
            SelfTestHost.Check(DecodeViewSwitch.Describe(TimingEvidence.Drawn).IndexOf("DRAWN",
                        StringComparison.Ordinal) >= 0
                    && DecodeViewSwitch.Describe(TimingEvidence.DerivedFromConfig)
                        .IndexOf("DerivedFromConfig", StringComparison.Ordinal) < 0
                    && DecodeViewSwitch.Describe(TimingEvidence.Observed)
                        .IndexOf("Observed", StringComparison.Ordinal) < 0,
                "R747: every evidence word is a sentence a user can act on, never the enum's own name",
                DecodeViewSwitch.Describe(TimingEvidence.DerivedFromConfig));
        }
    }
}
