// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / CanFdWireDecoder.cs
// ---------------------------------------------------------------------------
// R192 (batch 2 of the scan harvest, gap A3): CAN FD FROM LANES — the
// wire-level FD decoder, the sibling of R156's CanWireDecoder. The
// scan's finding: the modern bus long tail (CAN FD is the highest-value
// single addition — the same frame family we already parse).
//
// The contract, standards-pinned (the sources):
//   * ISO 11898-1:2015 frame layout (CiA "CAN FD — the basic idea";
//     ST AN5348; Wikipedia "CAN FD"): SOF | ID11 | RRS | IDE |
//     [SRR | ID18 | RRS] | FDF(recessive) | res(dominant) | BRS |
//     ESI | DLC4 | data 0..64 | stuff count | CRC-17/21 | CRC
//     delimiter | ACK slot | ACK delimiter | EOF(7x1).
//   * BRS is RECESSIVE when the second (faster) rate applies, and the
//     switch happens AT THE SAMPLE POINT OF BRS (CiA): the BRS bit is
//     the last arbitration-rate bit, ESI is the first data-rate bit;
//     the switch back happens at the CRC delimiter (the delimiter is
//     the first arbitration-rate bit again).
//   * DLC mapping: 0..8 direct, 9..15 -> 12/16/20/24/32/48/64 bytes.
//   * The dynamic stuff rule is the CLASSIC 5-bit rule from SOF
//     through the last data bit, in BOTH phases (ISO 11898-1:2015 —
//     the jcom1939 CAN FD architecture paper and the CANalyzer-verified
//     worked example agree; the 4-bit "dynamic" rule of the draft Bosch
//     spec did not survive into the standard).
//   * The stuff count: the number of dynamic stuff bits, mod 8,
//     Gray-coded (3 bits) + the XOR parity of the gray bits (1 bit).
//   * The CRC field (count + sequence) carries FIXED stuff bits:
//     the field STARTS with one (the complement of the last data-phase
//     wire bit), then one after every COMPLETE 4-bit group — 6 FSBs
//     for CRC-17, 7 for CRC-21. R133 (S17b2-02): the leading FSB was
//     missing here until this round (decoder, demo builder and test
//     builder agreed on the wrong 5/6 grid, so every synthetic frame
//     decoded and every REAL ISO frame miscarried); the authority is
//     the ISO task-force article "CAN FD and the CRC issue" (CAN
//     Newsletter, on ISO/CD 11898-1 2014-10-15): "the CRC field
//     starts with a fixed stuff bit", Figure 13's exemplary sequences
//     (S00001CCCCS...SC). Wikipedia's 6/7 was right all along.
//   * CRC-17: poly 0x1685B, init 0x10000, MSB-first, no reflect, no
//     xorout — over the STUFFED SOF..last-data-bit stream followed by
//     the 4 count bits. CRC-21 (> 16 data bytes): poly 0x102899, init
//     0x100000. THE INDEPENDENT ANCHOR (pinned in the self-test AND
//     mirror_r192.py): the CANalyzer-verified worked example (Stack
//     Exchange question 76852533) — ID 0x5AA, DLC 8, 8 x 0xFF, BRS on,
//     ESI active: 12 stuff bits at raw 27..93, count field 1100,
//     CRC-17 0x6BD.
//
// HONESTY: every failure is a loud error row (the R155b contract) —
// a classic frame is refused with a POINTER to the CAN decoder, never
// half-parsed; after a failed frame the parser resyncs at the next
// run of >= 7 arbitration bit times recessive (an EOF-shaped gap).
// The two-rate walk is PARSE-DRIVEN: bits never span runs (every CAN
// edge is a bit boundary), so the feeder consumes exactly one bit
// time at the CURRENT rate — a run may hold bits of MIXED widths
// across the BRS switch (8-sample BRS + 2-sample ESI in one run).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The CAN FD wire vocabulary: the two CRCs, the gray
    /// stuff count and the DLC length mapping — one truth shared by the
    /// decoder, the demo builder and the self-test.</summary>
    public static class CanFdWire
    {
        /// <summary>CRC-17/CAN FD (poly 0x1685B, init 0x10000, MSB-first,
        /// no reflection, no xorout) over the given bit values.</summary>
        public static int Crc17(IList<int> bits)
        {
            if (bits == null) throw new ArgumentNullException("bits");
            int crc = 0x10000;
            for (int i = 0; i < bits.Count; i++)
            {
                int msb = (crc >> 16) & 1;
                crc = (crc << 1) & 0x1FFFF;
                if ((msb ^ bits[i]) != 0)
                {
                    crc ^= 0x1685B;
                }
            }
            return crc;
        }

        /// <summary>CRC-21/CAN FD (poly 0x102899, init 0x100000,
        /// MSB-first, no reflection, no xorout).</summary>
        public static int Crc21(IList<int> bits)
        {
            if (bits == null) throw new ArgumentNullException("bits");
            int crc = 0x100000;
            for (int i = 0; i < bits.Count; i++)
            {
                int msb = (crc >> 20) & 1;
                crc = (crc << 1) & 0x1FFFFF;
                if ((msb ^ bits[i]) != 0)
                {
                    crc ^= 0x102899;
                }
            }
            return crc;
        }

        /// <summary>The 3-bit Gray code of the mod-8 stuff count.</summary>
        public static int Gray3(int count)
        {
            return (count ^ (count >> 1)) & 7;
        }

        /// <summary>The parity bit of the 3 gray bits.</summary>
        public static int Parity3(int gray)
        {
            return ((gray >> 2) & 1) ^ ((gray >> 1) & 1) ^ (gray & 1);
        }

        /// <summary>The FD data length of a DLC code: 0..8 direct,
        /// 9..15 -> 12/16/20/24/32/48/64 bytes.</summary>
        public static int DataLengthOf(int dlc)
        {
            if (dlc < 0 || dlc > 15)
            {
                throw new ArgumentException("The FD DLC must be 0..15.");
            }
            if (dlc <= 8) return dlc;
            int[] map = { 12, 16, 20, 24, 32, 48, 64 };
            return map[dlc - 9];
        }
    }

    /// <summary>CAN FD over a raw digital lane: a parse-driven
    /// two-rate run walk, classic destuffing, the gray stuff count,
    /// CRC-17/21, fixed-form verdicts.</summary>
    public sealed class CanFdWireDecoder : IDecoder
    {
        /// <summary>Pin role of the CAN line (required; dominant =
        /// low).</summary>
        public const string RxPin = "rx";
        /// <summary>Option: the ARBITRATION bit rate (default
        /// "500000").</summary>
        public const string BitrateOption = "bitrate";
        /// <summary>Option: the DATA bit rate (default "2000000").</summary>
        public const string DataBitrateOption = "databitrate";

        public string Name { get { return "CAN FD"; } }
        public string Description
        {
            get
            {
                return "CAN FD from a raw lane: the two-rate run walk "
                    + "(arbitration + data phase), classic destuffing, the "
                    + "gray stuff count, CRC-17/21 (poly 0x1685B/0x102899), "
                    + "ACK/EOF verdicts.";
            }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(RxPin, true) }; }
        }

        private sealed class LevelRun
        {
            public readonly int Level;
            public readonly long StartSample;
            public readonly long Length;

            /// <summary>R651 (A-PC-09): cut short by a capture
            /// discontinuity rather than by a level change.</summary>
            public readonly bool SeamEnded;

            public LevelRun(int level, long startSample, long length)
                : this(level, startSample, length, false)
            {
            }

            public LevelRun(int level, long startSample, long length, bool seamEnded)
            {
                Level = level;
                StartSample = startSample;
                Length = length;
                SeamEnded = seamEnded;
            }
        }

        private sealed class Feed
        {
            private readonly List<LevelRun> _runs;
            public int RunIndex;
            public long Offset;
            public double Spb;
            public readonly double SpbArbitration;
            public readonly double SpbData;
            // R104 (S17b2-03, his V2 audit): the SEGMENT this tiling
            // budgets — a (run, rate) stretch; a new run or a rate
            // switch begins a new one.
            private long _segmentBase = -1;
            private double _segmentSpb;
            private int _segmentBits;
            private int _segmentPulled;

            public Feed(List<LevelRun> runs, int runIndex, double spbArbitration,
                double spbData)
            {
                _runs = runs;
                RunIndex = runIndex;
                Spb = spbArbitration;
                SpbArbitration = spbArbitration;
                SpbData = spbData;
            }

            /// <summary>Consume exactly ONE bit at the current rate.
            /// R104 (S17b2-03, his V2 audit): the old Pull took ⌈spb⌉
            /// samples per bit, so a run of L samples yielded
            /// floor-ish pulls — at 5 Mbit/s on 12 MS/s (spb 2.4) a
            /// 12-sample run, FIVE bits, was pulled FOUR times. THE
            /// SEGMENT BUDGET: a (run, rate) segment holds
            /// round(len/spb) bits (at least 1 — a requested bit is
            /// answered); each pull steps ~⌈spb⌉ samples, so a RATE
            /// SWITCH mid-run ends the segment and leaves the remainder
            /// for the new rate (the 8-sample BRS + 2-sample ESI shape,
            /// byte-exact with the old walk); when the budget is spent
            /// the sub-bit residue is skipped to the run end. At integer
            /// spb every cleanly tiled run (a multiple of spb — the
            /// shape of every shipped fixture) is pull-for-pull the old
            /// count; off-tile lengths land on round(L/spb), the clock
            /// estimate — the old tail-tolerance counted STALE samples
            /// after a quantization-lagged edge as bits, the overcount
            /// twin of this undercount.</summary>
            public int Pull(string field)
            {
                while (RunIndex < _runs.Count
                    && Offset >= _runs[RunIndex].Length)
                {
                    if (_runs[RunIndex].SeamEnded)
                        throw new IncompleteException("capture gap");
                    RunIndex++;
                    Offset = 0;
                    _segmentBase = -1;   // a new run begins a new segment
                }
                if (RunIndex >= _runs.Count)
                {
                    throw new IncompleteException(field);
                }
                LevelRun run = _runs[RunIndex];
                long remaining = run.Length - Offset;
                if (_segmentBase < 0 || _segmentSpb != Spb)
                {
                    _segmentBase = Offset;
                    _segmentSpb = Spb;
                    _segmentBits = (int)Math.Round(remaining / Spb);
                    if (_segmentBits < 1) _segmentBits = 1;
                    _segmentPulled = 0;
                }
                if (_segmentPulled >= _segmentBits)
                {
                    Offset = run.Length;       // the residue is sub-bit — skip it
                    _segmentBase = -1;
                    return Pull(field);        // the requested bit lives in the next run
                }
                long take = (long)Math.Ceiling((_segmentPulled + 1) * Spb)
                    - (Offset - _segmentBase);
                if (take > remaining) take = remaining;
                if (take < 1) take = 1;
                _segmentPulled++;
                Offset += take;
                return run.Level;
            }

            /// <summary>The sample position just past the last consumed
            /// bit (the honest row end).</summary>
            public long PositionSample
            {
                get
                {
                    if (RunIndex >= _runs.Count)
                    {
                        return _runs.Count > 0
                            ? _runs[_runs.Count - 1].StartSample
                                + _runs[_runs.Count - 1].Length
                            : 0;
                    }
                    return _runs[RunIndex].StartSample + Offset;
                }
            }
        }

        private sealed class IncompleteException : Exception
        {
            public readonly string Field;
            public IncompleteException(string field) { Field = field; }
        }

        private sealed class StuffException : Exception
        {
            public StuffException() { }
        }

        private sealed class FormException : Exception
        {
            public FormException(string message) : base(message) { }
        }

        private sealed class RefusedFrameException : Exception
        {
            public RefusedFrameException(string message) : base(message) { }
        }

        private sealed class ParseOutcome
        {
            public string Kind;
            public string Text;
            public double StartSeconds;
            public double EndSeconds;
            /// <summary>true when the frame failed (the resync starts
            /// from the feeder's position).</summary>
            public bool Failed;
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? rx = config.LaneOf(RxPin);
            if (rx == null)
            {
                result.Error = "CAN FD needs the '" + RxPin
                    + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = RxPin + " lane " + rx.Value
                    + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            string arbText = config.Option(BitrateOption, "500000").Trim();
            long arbitration;
            if (!long.TryParse(arbText, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out arbitration)
                || arbitration <= 0)
            {
                result.Error = "CAN FD option '" + BitrateOption
                    + "' must be a positive whole number, got '" + arbText
                    + "'.";
                return result;
            }
            string dataText = config.Option(DataBitrateOption, "2000000").Trim();
            long dataRate;
            if (!long.TryParse(dataText, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out dataRate)
                || dataRate <= 0)
            {
                result.Error = "CAN FD option '" + DataBitrateOption
                    + "' must be a positive whole number, got '" + dataText
                    + "'.";
                return result;
            }
            double spbArbitration = capture.SampleRateHz / arbitration;
            if (spbArbitration < 2.0)
            {
                result.Error = "CAN FD arbitration bit rate " + arbitration
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + spbArbitration.ToString("F2", CultureInfo.InvariantCulture)
                    + ").";
                return result;
            }
            double spbData = capture.SampleRateHz / dataRate;
            if (spbData < 2.0)
            {
                result.Error = "CAN FD data bit rate " + dataRate
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + spbData.ToString("F2", CultureInfo.InvariantCulture)
                    + ").";
                return result;
            }
            if (dataRate < arbitration)
            {
                result.Error = "CAN FD data bit rate " + dataRate
                    + " must be at least the arbitration bit rate "
                    + arbitration + ".";
                return result;
            }

            double fs = capture.SampleRateHz;
            List<LevelRun> runs = BuildRuns(capture, rx.Value);
            int i = 0;
            while (i < runs.Count)
            {
                // R651 (A-PC-09): a dominant run cut short by a capture
                // discontinuity cannot open a frame - the SOF it looks
                // like may be the tail of missing time. Resync on the
                // next segment.
                if (runs[i].Level == 1 || runs[i].SeamEnded)
                {
                    i++;
                    continue;
                }
                var feed = new Feed(runs, i, spbArbitration, spbData);
                ParseOutcome outcome = ParseFrame(feed, runs[i].StartSample,
                    fs, arbitration, dataRate);
                result.Rows.Add(new DecoderRow(outcome.StartSeconds,
                    outcome.EndSeconds, outcome.Kind, outcome.Text)
                    { Diagnostic = outcome.Text.StartsWith("CAN FD frame incomplete", StringComparison.Ordinal)
                        ? DecoderRowDiagnostic.Incomplete : DecoderRowDiagnostic.Unspecified });
                result.Annotations.Add(new DecoderAnnotation(
                    outcome.StartSeconds, outcome.EndSeconds, rx.Value,
                    outcome.Kind == "error" ? "ERR" : "CANFD"));
                // A verified frame already consumed its EOF. Start the
                // next search from the parser's actual position, not after
                // another EOF-shaped run that may belong to the next frame.
                i = outcome.Kind == "canfd"
                    ? Math.Max(i + 1, feed.RunIndex)
                    : Resync(runs, feed.RunIndex, spbArbitration);
            }
            result.AssignUnknownRowLanes(config.LaneOf(RxPin));
            return result;
        }

        /// <summary>Words → runs (level, start sample, length).</summary>
        private static List<LevelRun> BuildRuns(LogicCapture capture, int lane)
        {
            var runs = new List<LevelRun>();
            uint[] words = capture.Words;
            uint mask = 1u << lane;
            int n = words.Length;
            // R651 (A-PC-09): see SeamRuns. A run that swallows a gap is
            // not a long bit, it is two bits with missing time between
            // them, and CAN-FD's bit-rate switch makes that worse.
            int[] seams = SeamRuns.SeamsOf(capture);
            int segEnd = SeamRuns.SegmentEndAfter(seams, -1, n);
            int i = 0;
            while (i < n)
            {
                if (i >= segEnd) segEnd = SeamRuns.SegmentEndAfter(seams, i, n);
                int level = (words[i] & mask) != 0u ? 1 : 0;
                int j = i;
                while (j < segEnd && (((words[j] & mask) != 0u) ? 1 : 0) == level) j++;
                runs.Add(new LevelRun(level, i, j - i,
                    SeamRuns.EndsAtSeam(seams, j, n)));
                i = j;
            }
            return runs;
        }

        /// <summary>After a frame (good or failed): the next recessive
        /// run of >= 7 arbitration bit times (an EOF-shaped gap), else
        /// the end.</summary>
        private static int Resync(List<LevelRun> runs, int from, double spbArbitration)
        {
            int i = from;
            while (i < runs.Count && runs[i].Level == 0)
            {
                i++;
            }
            while (i < runs.Count)
            {
                if (runs[i].Level == 1
                    && runs[i].Length >= 7.0 * spbArbitration)
                {
                    return i;
                }
                i++;
            }
            return runs.Count;
        }

        private static ParseOutcome ParseFrame(Feed feed, long sofSample,
            double fs, long arbitration, long dataRate)
        {
            var stuffed = new List<int>();       // the CRC input, SOF..data
            int stuffCount = 0;
            int run = 0;
            int last = -1;
            try
            {
                // ---- arbitration + control (classic destuffing) ----
                Take(feed, stuffed, ref stuffCount, ref run, ref last, 1,
                    "arbitration");                              // SOF
                int frameId = TakeInt(feed, stuffed, ref stuffCount,
                    ref run, ref last, 11, "arbitration");
                Take(feed, stuffed, ref stuffCount, ref run, ref last, 1,
                    "arbitration");                              // RRS
                int ideBit = TakeInt(feed, stuffed, ref stuffCount, ref run,
                    ref last, 1, "arbitration");
                bool isExt = ideBit == 1;
                if (isExt)
                {
                    int ext = TakeInt(feed, stuffed, ref stuffCount,
                        ref run, ref last, 18, "arbitration");
                    frameId = (frameId << 18) | ext;
                    Take(feed, stuffed, ref stuffCount, ref run, ref last, 1,
                        "arbitration");                          // RRS
                }
                int fdf = TakeInt(feed, stuffed, ref stuffCount, ref run,
                    ref last, 1, "control");
                if (fdf == 0)
                {
                    throw new RefusedFrameException(
                        "CAN FD decoder: the FDF bit is dominant - a classic "
                        + "CAN frame, decode it with the CAN decoder");
                }
                if (TakeInt(feed, stuffed, ref stuffCount, ref run, ref last, 1,
                    "control") != 0)
                {
                    throw new FormException(
                        "CAN FD form error - the res bit must be dominant");
                }
                int brs = TakeInt(feed, stuffed, ref stuffCount, ref run,
                    ref last, 1, "control");
                if (brs == 1)
                {
                    feed.Spb = feed.SpbData;    // the sample-point switch
                }
                int esi = TakeInt(feed, stuffed, ref stuffCount, ref run,
                    ref last, 1, "control");
                int dlc = TakeInt(feed, stuffed, ref stuffCount, ref run,
                    ref last, 4, "control");
                int length = CanFdWire.DataLengthOf(dlc);
                var data = new List<int>();
                for (int b = 0; b < length; b++)
                {
                    data.Add(TakeInt(feed, stuffed, ref stuffCount, ref run,
                        ref last, 8, "data"));
                }

                // ---- the CRC field: FIXED stuffing -------------------
                // R133 (S17b2-02): the field STARTS with a fixed stuff
                // bit — the complement of the last data-phase wire bit
                // (`last` has carried every wire bit, stuff bits
                // included, since R76). Without this pull the whole
                // field read one bit early: the FSB was eaten as the
                // gray MSB and every real ISO frame was refused.
                int leadFsb = feed.Pull("CRC");
                if (leadFsb != 1 - last)
                {
                    throw new FormException(
                        "CAN FD form error - the CRC field does not "
                        + "open with the fixed stuff bit (the complement "
                        + "of the last data bit)");
                }
                int wantBits = 4 + (length <= 16 ? 17 : 21);
                var body = new List<int>(wantBits);
                int bitsRead = 0;
                while (bitsRead < wantBits)
                {
                    int bit = feed.Pull("CRC");
                    body.Add(bit);
                    bitsRead++;
                    if (bitsRead % 4 == 0 && bitsRead < wantBits)
                    {
                        int fsb = feed.Pull("CRC");
                        if (fsb != 1 - bit)
                        {
                            throw new FormException(
                                "CAN FD form error - a fixed stuff bit is "
                                + "not the complement of the previous bit");
                        }
                    }
                }
                int gray = CanFdWire.Gray3(stuffCount % 8);
                var wantCount = new List<int>
                {
                    (gray >> 2) & 1, (gray >> 1) & 1, gray & 1,
                    CanFdWire.Parity3(gray)
                };
                var gotCount = body.GetRange(0, 4);
                var crcBits = body.GetRange(4, body.Count - 4);
                bool countOk = true;
                for (int b = 0; b < 4; b++)
                {
                    if (wantCount[b] != gotCount[b])
                    {
                        countOk = false;
                    }
                }
                if (!countOk)
                {
                    throw new RefusedFrameException(
                        "CAN FD stuff count mismatch (want "
                        + BitsText(wantCount) + ", got "
                        + BitsText(gotCount) + ")");
                }
                var crcInput = new List<int>(stuffed.Count + 4);
                for (int b = 0; b < stuffed.Count; b++) crcInput.Add(stuffed[b]);
                for (int b = 0; b < 4; b++) crcInput.Add(wantCount[b]);
                int receivedCrc = 0;
                for (int b = 0; b < crcBits.Count; b++)
                {
                    receivedCrc = (receivedCrc << 1) | crcBits[b];
                }
                if (length <= 16)
                {
                    int wantCrc = CanFdWire.Crc17(crcInput);
                    if (wantCrc != receivedCrc)
                    {
                        throw new RefusedFrameException("CAN FD CRC17 error (want 0x"
                            + wantCrc.ToString("X4", CultureInfo.InvariantCulture)
                            + ", got 0x"
                            + receivedCrc.ToString("X4",
                                CultureInfo.InvariantCulture) + ")");
                    }
                }
                else
                {
                    int wantCrc = CanFdWire.Crc21(crcInput);
                    if (wantCrc != receivedCrc)
                    {
                        throw new RefusedFrameException("CAN FD CRC21 error (want 0x"
                            + wantCrc.ToString("X5", CultureInfo.InvariantCulture)
                            + ", got 0x"
                            + receivedCrc.ToString("X5",
                                CultureInfo.InvariantCulture) + ")");
                    }
                }

                // ---- the switch back + the fixed-form tail ------------
                feed.Spb = feed.SpbArbitration;
                if (feed.Pull("CRC delimiter") != 1)
                {
                    throw new FormException(
                        "CAN FD form error - the CRC delimiter must be "
                        + "recessive");
                }
                if (feed.Pull("ACK") != 0)
                {
                    throw new FormException(
                        "CAN FD ACK error - the slot stayed recessive "
                        + "(nobody acknowledged)");
                }
                if (feed.Pull("ACK delimiter") != 1)
                {
                    throw new FormException(
                        "CAN FD form error - the ACK delimiter must be "
                        + "recessive");
                }
                for (int b = 0; b < 7; b++)
                {
                    if (feed.Pull("EOF") != 1)
                    {
                        throw new FormException(
                            "CAN FD form error - the EOF must be recessive");
                    }
                }

                string idText = isExt
                    ? "0x" + frameId.ToString("X8", CultureInfo.InvariantCulture) + " ext"
                    : "0x" + frameId.ToString("X3", CultureInfo.InvariantCulture) + " std";
                string payload;
                if (length == 0)
                {
                    payload = "0 data bytes";
                }
                else
                {
                    var hex = new StringBuilder();
                    for (int b = 0; b < data.Count; b++)
                    {
                        if (b > 0) hex.Append(' ');
                        hex.Append(data[b].ToString("X2",
                            CultureInfo.InvariantCulture));
                    }
                    payload = length.ToString(CultureInfo.InvariantCulture)
                        + " data bytes (" + hex + ")";
                }
                string rate = brs == 1
                    ? "BRS " + RateText(arbitration) + "\u2192"
                        + RateText(dataRate)
                    : "BRS off";
                var ok = new ParseOutcome();
                ok.Kind = "canfd";
                ok.Text = "CAN FD " + idText + " \u00b7 " + payload + " \u00b7 "
                    + rate + " \u00b7 ESI "
                    + (esi == 1 ? "error-passive" : "error-active")
                    + " \u00b7 stuff " + stuffCount.ToString(
                        CultureInfo.InvariantCulture)
                    + " \u00b7 " + (length <= 16 ? "CRC17" : "CRC21")
                    + " OK \u00b7 ACK";
                ok.StartSeconds = sofSample / fs;
                ok.EndSeconds = feed.PositionSample / fs;
                ok.Failed = false;
                return ok;
            }
            catch (IncompleteException exc)
            {
                return Error("CAN FD frame incomplete - the capture ends in "
                    + "the " + exc.Field + " field", sofSample, feed, fs);
            }
            catch (StuffException)
            {
                return Error("CAN FD stuff error - the stuff bit at raw bit "
                    + stuffed.Count.ToString(CultureInfo.InvariantCulture)
                    + " is not the complement of the 5 before it",
                    sofSample, feed, fs);
            }
            catch (FormException exc)
            {
                return Error(exc.Message, sofSample, feed, fs);
            }
            catch (RefusedFrameException exc)
            {
                return Error(exc.Message, sofSample, feed, fs);
            }
        }

        /// <summary>Classic destuffing: on a run of 5 identical bits the
        /// next bit must be their complement (a stuff bit — it joins the
        /// CRC input but is never part of a field value). Returns the
        /// DATA bits only: reading the "last N" back out of the stuffed
        /// list drops the first data bit whenever a stuff bit lands
        /// inside the take (the R156 Destuffer lesson, re-learned by the
        /// mirror in R192b).</summary>
        private static int[] Take(Feed feed, List<int> stuffed,
            ref int stuffCount, ref int run, ref int last, int count,
            string field)
        {
            var dataBits = new int[count];
            for (int n = 0; n < count; n++)
            {
                if (run == 5)
                {
                    int stuffBit = feed.Pull(field);
                    stuffed.Add(stuffBit);
                    if (stuffBit == last)
                    {
                        throw new StuffException();
                    }
                    // R76 (S17b2-01, the FD face of S17b-01): the stuff
                    // bit is a WIRE bit — it joins the run (last = stuff,
                    // run = 1); the old run = 0 sat one behind the wire
                    // at every boundary and the next five-run's check ate
                    // a DATA bit.
                    last = stuffBit;
                    run = 1;
                    stuffCount++;
                }
                int bit = feed.Pull(field);
                stuffed.Add(bit);
                dataBits[n] = bit;
                if (bit == last)
                {
                    run++;
                }
                else
                {
                    run = 1;
                    last = bit;
                }
            }
            return dataBits;
        }

        private static int TakeInt(Feed feed, List<int> stuffed,
            ref int stuffCount, ref int run, ref int last, int count,
            string field)
        {
            int[] bits = Take(feed, stuffed, ref stuffCount, ref run,
                ref last, count, field);
            int value = 0;
            for (int n = 0; n < bits.Length; n++)
            {
                value = (value << 1) | bits[n];
            }
            return value;
        }

        private static ParseOutcome Error(string message, long sofSample,
            Feed feed, double fs)
        {
            var outcome = new ParseOutcome();
            outcome.Kind = "error";
            outcome.Text = message;
            outcome.StartSeconds = sofSample / fs;
            outcome.EndSeconds = feed.PositionSample / fs;
            outcome.Failed = true;
            return outcome;
        }

        private static string BitsText(List<int> bits)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < bits.Count; i++)
            {
                builder.Append(bits[i]);
            }
            return builder.ToString();
        }

        /// <summary>A rate as text: whole thousands as "500k", anything
        /// else verbatim (never a rounded lie).</summary>
        private static string RateText(long rate)
        {
            if (rate % 1000 == 0)
            {
                return (rate / 1000).ToString(CultureInfo.InvariantCulture)
                    + "k";
            }
            return rate.ToString(CultureInfo.InvariantCulture);
        }
    }
}
