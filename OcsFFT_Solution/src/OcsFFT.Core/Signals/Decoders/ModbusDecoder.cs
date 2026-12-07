// =====================================================================
// ENF OcsFFT - Core / Signals / Decoders / ModbusDecoder.cs
// ---------------------------------------------------------------------------
// R155 (Epoch 4.7): MODBUS over the shared UART byte engine (the L1 gap,
// part one). The 50-device scan's finding: bench LAs ship Modbus as a
// separate decoder with its own serial engine; ours frames THE SAME
// BYTES the UART view shows (UartBytes - one truth), so a Modbus frame
// and the byte rows always agree.
//
//   * RTU - SILENCE framing: frames are runs of bytes whose inter-byte
//     gap stays under 3.5 SPEC char times; the char time is ALWAYS 11
//     bits (the spec's number, whatever the serial config - documented,
//     and the boundary is pinned by a self-test at 9600 baud / 96 kS/s:
//     a gap of exactly 385 samples splits, 384 stays one frame). R104
//     (S17b2-05, his V2 audit): above 19200 baud the spec REPLACES the
//     char-time rule with the FIXED t3.5 = 1.75 ms - the char-time gap
//     shrank with baud (334 us at 115200) and the COMMON 334-750 us
//     inter-byte pause of a fast microcontroller SHARDED one frame
//     (and the CRC then honestly failed). The 1.75 ms boundary is
//     pinned too: 1750 samples at 1 MS/s / 100 kbaud splits, 1749
//     stays one frame.
//     CRC-16/MODBUS (poly 0xA001, init 0xFFFF, reflected, no xorout -
//     the standard check value of "123456789" is 0x4B37, pinned). A bad
//     CRC is an error row with want/got; frames under 4 bytes are honest
//     "too short" rows; frames over 256 bytes split. Framing-error bytes
//     (stop bit low) are excluded from framing (unreliable); parity-
//     flagged bytes are included - the CRC verdict decides.
//   * ASCII - ':' ... CR LF framing, hex digit pairs, LRC = the two's
//     complement of the byte sum. A ':' restarts the frame (the spec
//     receiver rule); a missing CRLF is an honest "unterminated" row;
//     non-hex bytes, odd digit counts and LRC mismatches are error rows
//     with the numbers - never silently skipped.
//
// All row texts/spans are the Python mirror's output (mirror_r155.py,
// computed BEFORE this file - the mirror caught three of my own fixture
// mistakes first: the lead-in scale, the span arithmetic and the hex
// nibble conversion).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The Modbus checksums + the function-name vocabulary
    /// (shared by the RTU and ASCII decoders).</summary>
    public static class Modbus
    {
        /// <summary>CRC-16/MODBUS: poly 0xA001 (reflected 0x8005), init
        /// 0xFFFF, no final xor. The standard check value of
        /// "123456789" is 0x4B37.</summary>
        public static int Crc16(IList<int> data, int count)
        {
            int crc = 0xFFFF;
            for (int i = 0; i < count; i++)
            {
                crc ^= data[i] & 0xFF;
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 1) != 0) crc = (crc >> 1) ^ 0xA001;
                    else crc >>= 1;
                }
            }
            return crc & 0xFFFF;
        }

        /// <summary>LRC: the two's complement of the byte sum.</summary>
        public static int Lrc(IList<int> data, int count)
        {
            int sum = 0;
            for (int i = 0; i < count; i++)
            {
                sum += data[i] & 0xFF;
            }
            return (-(sum & 0xFF)) & 0xFF;
        }

        /// <summary>"read holding registers (0x03)" / "unknown function (0x41)".</summary>
        public static string FunctionText(int functionCode)
        {
            if (functionCode >= 0x80 && functionCode <= 0xFF)
                return "exception to " + FunctionText(functionCode & 0x7F);
            string name;
            switch (functionCode)
            {
                case 0x01: name = "read coils"; break;
                case 0x02: name = "read discrete inputs"; break;
                case 0x03: name = "read holding registers"; break;
                case 0x04: name = "read input registers"; break;
                case 0x05: name = "write single coil"; break;
                case 0x06: name = "write single register"; break;
                case 0x07: name = "read exception status"; break;
                case 0x08: name = "diagnostics"; break;
                case 0x0B: name = "get comm event counter"; break;
                case 0x0C: name = "get comm event log"; break;
                case 0x0F: name = "write multiple coils"; break;
                case 0x10: name = "write multiple registers"; break;
                case 0x11: name = "report slave id"; break;
                case 0x16: name = "mask write register"; break;
                case 0x17: name = "read/write multiple registers"; break;
                default: name = "unknown function"; break;
            }
            return name + " (0x" + functionCode.ToString("X2", CultureInfo.InvariantCulture) + ")";
        }
    }

    /// <summary>Modbus RTU: silence-delimited frames over the shared UART
    /// byte engine, CRC-16 verified.</summary>
    public sealed class ModbusRtuDecoder : IDecoder
    {
        /// <summary>Pin role of the receive line (required).</summary>
        public const string RxPin = "rx";
        /// <summary>Pin role of the transmit line (optional, decoded too).</summary>
        public const string TxPin = "tx";
        /// <summary>Option: baud rate (default "9600").</summary>
        public const string BaudOption = "baud";
        /// <summary>Option: data bits 5..8 (default "8").</summary>
        public const string DataBitsOption = "data-bits";
        /// <summary>Option: stop bits 1..2 (default "1").</summary>
        public const string StopBitsOption = "stop-bits";
        /// <summary>Option: parity none/even/odd (default "none").</summary>
        public const string ParityOption = "parity";

        public string Name { get { return "Modbus RTU"; } }
        public string Description
        {
            get { return "Modbus RTU frames over the UART byte engine: silence-delimited (3.5 spec char times), CRC-16 verified."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(RxPin, true), new DecoderPin(TxPin, false) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            // R713 (v2 audit B/M-1): count only what this window owns.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? rx = config.LaneOf(RxPin);
            if (rx == null)
            {
                result.Error = "Modbus RTU needs the '" + RxPin + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = RxPin + " lane " + rx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            int? tx = config.LaneOf(TxPin);
            if (tx == rx)
            {
                result.Error = "RX and TX must be different physical lanes.";
                return result;
            }
            if (tx != null && (tx.Value < 0 || tx.Value >= capture.LaneCount))
            {
                result.Error = TxPin + " lane " + tx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            string serialError;
            long baud;
            int dataBits, stopBits;
            string parity;
            if (!ParseSerial(config, out serialError, out baud, out dataBits, out stopBits, out parity))
            {
                result.Error = "Modbus RTU " + serialError;
                return result;
            }
            double samplesPerBit = capture.SampleRateHz / baud;
            if (samplesPerBit < 2.0)
            {
                result.Error = "Modbus RTU baud " + baud
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + samplesPerBit.ToString("F2", CultureInfo.InvariantCulture) + ").";
                return result;
            }

            DecodeRtuLane(capture, rx.Value, "rtu", baud, dataBits, stopBits, parity, result);
            if (tx != null)
            {
                DecodeRtuLane(capture, tx.Value, "rtu-tx", baud, dataBits, stopBits, parity, result);
            }
            return result;
        }

        internal static bool ParseSerial(DecoderConfig config, out string error,
            out long baud, out int dataBits, out int stopBits, out string parity)
        {
            // R155a (ENF's catch): C# requires EVERY out parameter assigned on
            // EVERY return path - the early failure returns below were CS0177
            // on ENF's machine (the compiler-only error class; the sandbox has
            // no compiler and the manual review missed it). Definite
            // assignment up front; the parsers overwrite on success.
            error = null;
            baud = 0;
            dataBits = 8;
            stopBits = 1;
            parity = "none";
            string baudText = config.Option(BaudOption, "9600").Trim();
            if (!long.TryParse(baudText, NumberStyles.Integer, CultureInfo.InvariantCulture, out baud)
                || baud <= 0)
            {
                error = "option '" + BaudOption + "' must be a positive whole number, got '"
                    + baudText + "'.";
                return false;
            }
            string dataBitsText = config.Option(DataBitsOption, "8").Trim();
            if (!int.TryParse(dataBitsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out dataBits)
                || dataBits < 5 || dataBits > 8)
            {
                error = "option '" + DataBitsOption + "' must be 5..8, got '" + dataBitsText + "'.";
                return false;
            }
            string stopBitsText = config.Option(StopBitsOption, "1").Trim();
            if (!int.TryParse(stopBitsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out stopBits)
                || stopBits < 1 || stopBits > 2)
            {
                error = "option '" + StopBitsOption + "' must be 1..2, got '" + stopBitsText + "'.";
                return false;
            }
            parity = config.Option(ParityOption, "none").Trim();
            if (parity != "none" && parity != "even" && parity != "odd")
            {
                error = "option '" + ParityOption + "' must be none/even/odd, got '" + parity + "'.";
                return false;
            }
            return true;
        }

        // ---- the silence framing -------------------------------------------

        private static void DecodeRtuLane(LogicCapture capture, int lane, string kind,
            long baud, int dataBits, int stopBits, string parity, DecoderResult result)
        {
            double fs = capture.SampleRateHz;
            // R713 (v2 audit B/M-2): a refused frame is a byte the CRC will
            // never see, which matters more here than in the raw UART view.
            UartFrameDrops drops;
            List<UartByte> all = UartBytes.Extract(capture, lane, baud, dataBits,
                stopBits, parity, result, out drops);
            UartBytes.AddFrameDropWarning(result, lane, drops);
            UartBytes.AddBitAnnotations(capture, lane, baud, dataBits, stopBits,
                parity, all, result);
            // Stop-low bytes cannot be framed. Parity-failed bytes remain
            // available for a separate CRC calculation, but CRC of the data
            // bits is never proof the physical parity bit was correct.
            var clean = new List<UartByte>();
            int badStopCount = 0;
            foreach (UartByte item in all)
            {
                if (item.StopHigh) clean.Add(item);
                else if (result.CountsSample(item.StartSample)) badStopCount++;
            }
            if (badStopCount > 0)
                result.AddCountedWarning("Modbus RTU: ", badStopCount,
                    " byte(s) with low stop bits excluded; CRC of a shortened frame is not a wire verdict.");
            // R104 (S17b2-05, his V2 audit): the spec fixes t3.5 = 1.75 ms
            // for baud > 19200 (the boundary is STRICT: at 19200 exactly
            // the classic 3.5 x 11-bit char times keep holding).
            double gap = baud > 19200
                ? 0.00175 * fs
                : 3.5 * 11.0 * fs / baud;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            long idleSamples = gap >= capture.SampleCount
                ? (long)capture.SampleCount + 1 : (long)Math.Ceiling(gap);
            int i = 0;
            while (i < clean.Count)
            {
                int segmentStart, segmentEnd;
                // F-03: a start at/past EOF cannot bound a segment; skip
                // rather than let SegmentBoundsAt take the whole decode down.
                if (clean[i].StartSample < 0 || clean[i].StartSample >= capture.SampleCount) { i++; continue; }
                LogicFilter.SegmentBoundsAt(capture.SampleCount, (int)clean[i].StartSample,
                    seams, out segmentStart, out segmentEnd);
                int j = i;
                while (j + 1 < clean.Count && clean[j + 1].StartSample < segmentEnd
                    && clean[j + 1].StartSample - clean[j].EndSample < gap)
                {
                    j++;
                }

                // A gap is not silence. Beside a seam, a frame boundary is
                // known only when t3.5 idle-high samples were observed on
                // that side. Do not turn a truncated fragment into CRC OK.
                long before = clean[i].StartSample;
                long after = (long)Math.Ceiling(clean[j].EndSample);
                bool startKnown = segmentStart == 0 || ObservedIdle(capture, lane,
                    before - idleSamples, before, segmentStart, segmentEnd);
                bool endKnown = segmentEnd == capture.SampleCount || ObservedIdle(capture, lane,
                    after, after + idleSamples, segmentStart, segmentEnd);
                if (!startKnown || !endKnown)
                {
                    double startSeconds = clean[i].StartSample / fs;
                    double endSeconds = clean[j].EndSample / fs;
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                        "RTU frame may be incomplete at capture discontinuity", lane)
                        { Diagnostic = DecoderRowDiagnostic.Incomplete });
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                }
                else
                {
                    JudgeRtu(clean, i, j, fs, lane, kind, result, badStopCount);
                }
                i = j + 1;
            }
        }

        private static bool ObservedIdle(LogicCapture capture, int lane, long from, long to,
            int segmentStart, int segmentEnd)
        {
            if (from < segmentStart || to > segmentEnd || from >= to) return false;
            for (long sample = from; sample < to; sample++)
            {
                if (capture.Level(lane, (int)sample) != 1) return false;
            }
            return true;
        }

        private static void JudgeRtu(List<UartByte> items, int from, int to,
            double fs, int lane, string kind, DecoderResult result, int badStopCount)
        {
            int count = to - from + 1;
            double startSeconds = items[from].StartSample / fs;
            double endSeconds = items[to].EndSample / fs;
            int badParityCount = 0;        // frame-wide: drives the row label
            int ownedBadParityCount = 0;   // this window owns: drives the counted warning
            for (int k = from; k <= to; k++)
                if (items[k].ParityBit != items[k].WantParity)
                {
                    // F-07: the LABEL must see every parity-bad byte in the
                    // frame, not only the ones this window owns; otherwise a
                    // byte owned by a sibling window left this window's row
                    // reading "rtu CRC OK" with no parity fault flagged. The
                    // ownership filter stays on the WARNING so overlapping
                    // windows do not count the same byte three times.
                    badParityCount++;
                    if (result.CountsSample(items[k].StartSample)) ownedBadParityCount++;
                }
            if (ownedBadParityCount > 0)
                result.AddCountedWarning("Modbus RTU: ", ownedBadParityCount,
                    " UART byte(s) had a parity error; CRC checks data bits only.");
            // R282a (the external audit's F-02): this guard used to sit
            // BELOW the items[from + 1] read — a stray SINGLE byte (its
            // own silence group on the lane) THREW instead of judging,
            // killing the whole decode pass; the 256-split recursion
            // inherited the same crash for a 1-byte tail. The contract
            // (IDecoder never throws on invalid data) rides first.
            if (count < 4)
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    "RTU frame too short (" + count + " bytes)", lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                return;
            }
            if (count > 256)
            {
                // One diagnostic and one bounded stack frame per group,
                // even for millions of bytes without an idle interval.
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    "RTU frame exceeds 256 bytes (" + count + " bytes)" , lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds,
                    endSeconds, lane, "ERR"));
                return;
            }
            int addr = items[from].Value;
            int function = items[from + 1].Value;
            string head = "RTU addr " + addr + " · " + Modbus.FunctionText(function)
                + " · " + count + " bytes · ";
            var payload = new List<int>(count - 2);
            for (int k = from; k <= to - 2; k++)
            {
                payload.Add(items[k].Value);
            }
            int want = Modbus.Crc16(payload, payload.Count);
            int got = items[to - 1].Value | (items[to].Value << 8);   // little-endian
            if (want == got)
            {
                // A shortened frame whose CRC matches its own remainder proves
                // nothing about the wire: same words, same CRC. The row must not
                // read as a verified protocol exchange when stop-low bytes were
                // dropped from the calculation — Incomplete (amber), not Fault.
                bool stopShort = badStopCount > 0;
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds,
                    (stopShort || badParityCount > 0) ? "error" : kind,
                    head + (stopShort
                        ? "CRC OK — frame incomplete (low-stop bytes excluded); CRC of a shortened frame is not a wire verdict"
                        : "CRC OK")
                    + (badParityCount > 0
                        ? " · UART parity error (CRC does not certify parity)" : ""), lane)
                    { Diagnostic = stopShort
                        ? DecoderRowDiagnostic.Incomplete
                        : (badParityCount > 0
                            ? DecoderRowDiagnostic.Fault : DecoderRowDiagnostic.Unspecified) });
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane,
                    badParityCount > 0 ? "ERR" : addr.ToString("X2", CultureInfo.InvariantCulture)
                        + " " + function.ToString("X2", CultureInfo.InvariantCulture)));
            }
            else
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    head + "CRC error (want 0x" + want.ToString("X4", CultureInfo.InvariantCulture)
                    + ", got 0x" + got.ToString("X4", CultureInfo.InvariantCulture) + ")", lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
            }
        }
    }

    /// <summary>Modbus ASCII: ':' ... CR LF delimited frames, hex digit
    /// pairs, LRC verified - over the shared UART byte engine.</summary>
    public sealed class ModbusAsciiDecoder : IDecoder
    {
        /// <summary>Pin role of the receive line (required).</summary>
        public const string RxPin = "rx";
        /// <summary>Pin role of the transmit line (optional, decoded too).</summary>
        public const string TxPin = "tx";
        /// <summary>Option: baud rate (default "9600").</summary>
        public const string BaudOption = "baud";
        /// <summary>Option: data bits 5..8 (default "8").</summary>
        public const string DataBitsOption = "data-bits";
        /// <summary>Option: stop bits 1..2 (default "1").</summary>
        public const string StopBitsOption = "stop-bits";
        /// <summary>Option: parity none/even/odd (default "none").</summary>
        public const string ParityOption = "parity";

        public string Name { get { return "Modbus ASCII"; } }
        public string Description
        {
            get { return "Modbus ASCII frames over the UART byte engine: ':' ... CR LF delimited, hex pairs, LRC verified."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(RxPin, true), new DecoderPin(TxPin, false) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? rx = config.LaneOf(RxPin);
            if (rx == null)
            {
                result.Error = "Modbus ASCII needs the '" + RxPin + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = RxPin + " lane " + rx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            int? tx = config.LaneOf(TxPin);
            if (tx == rx)
            {
                result.Error = "RX and TX must be different physical lanes.";
                return result;
            }
            if (tx != null && (tx.Value < 0 || tx.Value >= capture.LaneCount))
            {
                result.Error = TxPin + " lane " + tx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            string serialError;
            long baud;
            int dataBits, stopBits;
            string parity;
            if (!ModbusRtuDecoder.ParseSerial(config, out serialError, out baud,
                out dataBits, out stopBits, out parity))
            {
                result.Error = "Modbus ASCII " + serialError;
                return result;
            }
            double samplesPerBit = capture.SampleRateHz / baud;
            if (samplesPerBit < 2.0)
            {
                result.Error = "Modbus ASCII baud " + baud
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + samplesPerBit.ToString("F2", CultureInfo.InvariantCulture) + ").";
                return result;
            }

            DecodeAsciiLane(capture, rx.Value, "ascii", baud, dataBits, stopBits, parity, result);
            if (tx != null)
            {
                DecodeAsciiLane(capture, tx.Value, "ascii-tx", baud, dataBits, stopBits, parity, result);
            }
            return result;
        }

        // ---- the ':' ... CRLF framing --------------------------------------

        private static void DecodeAsciiLane(LogicCapture capture, int lane, string kind,
            long baud, int dataBits, int stopBits, string parity, DecoderResult result)
        {
            double fs = capture.SampleRateHz;
            // R713 (v2 audit B/M-2): same for the ASCII framing.
            UartFrameDrops drops;
            List<UartByte> items = UartBytes.Extract(capture, lane, baud, dataBits,
                stopBits, parity, result, out drops);
            UartBytes.AddFrameDropWarning(result, lane, drops);
            UartBytes.AddBitAnnotations(capture, lane, baud, dataBits, stopBits,
                parity, items, result);
            int parityFailures = 0;
            foreach (UartByte item in items)
                if (item.ParityBit != item.WantParity && result.CountsSample(item.StartSample))
                    parityFailures++;
            if (parityFailures > 0)
                result.AddCountedWarning("Modbus ASCII: ", parityFailures,
                    " UART byte(s) had a parity error; LRC checks data bits only.");
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            int i = 0;
            while (i < items.Count)
            {
                if (items[i].Value != 0x3A)        // ':'
                {
                    i++;
                    continue;
                }
                if (!items[i].StopHigh) { i++; continue; }
                int startIdx = i;
                int segmentStart, segmentEnd;
                // F-03: EOF guard, same reason as above.
                if (items[i].StartSample < 0 || items[i].StartSample >= capture.SampleCount) { i++; continue; }
                LogicFilter.SegmentBoundsAt(capture.SampleCount, (int)items[i].StartSample,
                    seams, out segmentStart, out segmentEnd);
                int j = i + 1;
                bool closed = false;
                int badStop = -1;
                while (j < items.Count && items[j].StartSample < segmentEnd)
                {
                    if (!items[j].StopHigh) { badStop = j; break; }
                    int v = items[j].Value;
                    if (v == 0x3A) break;          // a ':' restarts the frame
                    if (v == 0x0D && j + 1 < items.Count
                        && items[j + 1].StartSample < segmentEnd && items[j + 1].Value == 0x0A)
                    {
                        if (!items[j + 1].StopHigh) { badStop = j + 1; break; }
                        closed = true;
                        break;
                    }
                    j++;
                }
                if (badStop >= 0)
                {
                    double startTime = items[startIdx].StartSample / fs;
                    double endTime = items[badStop].EndSample / fs;
                    result.Rows.Add(new DecoderRow(startTime, endTime, "error",
                        "ASCII frame: UART stop bit low", lane));
                    result.Annotations.Add(new DecoderAnnotation(startTime, endTime, lane, "ERR"));
                    i = badStop + 1;
                    continue;
                }
                if (!closed)
                {
                    // R83 (S17b2-04, his V2 audit): the error row spans ITS
                    // OWN frame — to the last byte before the break (the new
                    // ':' or the stream end) — and the loop CONTINUES from
                    // that ':'. The old law stretched the error to the END
                    // OF THE CAPTURE and returned: every frame after the
                    // first broken one was silently dropped (one missing
                    // CRLF killed the lane). The RTU lane already owned the
                    // law (the R282a stray-byte card) — the ASCII lane
                    // joins it.
                    // R98b (the compile shadow): UartByte.EndSample is a
                    // DOUBLE (StartSample is the long) — the span's end
                    // rides the same type, fs-divided at the row below.
                    double errorEnd = items[j - 1].EndSample;
                    bool interrupted = segmentEnd < capture.SampleCount
                        && (j >= items.Count || items[j].StartSample >= segmentEnd);
                    result.Rows.Add(new DecoderRow(items[startIdx].StartSample / fs,
                        errorEnd / fs, "error", interrupted
                            ? "ASCII frame interrupted by capture discontinuity"
                            : "ASCII frame: missing CRLF (unterminated)", lane));
                    result.Annotations.Add(new DecoderAnnotation(
                        items[startIdx].StartSample / fs,
                        errorEnd / fs, lane, "ERR"));
                    i = j;               // continue from the new ':' (or the end)
                    continue;
                }
                var digits = new List<int>(j - i - 1);
                for (int k = i + 1; k < j; k++)
                {
                    digits.Add(items[k].Value);
                }
                bool frameParityBad = false;
                for (int k = startIdx; k <= j + 1; k++)
                    if (items[k].ParityBit != items[k].WantParity) frameParityBad = true;
                JudgeAscii(digits, items[startIdx].StartSample / fs,
                    items[j + 1].EndSample / fs, lane, kind, result, frameParityBad);
                i = j + 2;
            }
        }

        private static void JudgeAscii(List<int> digits, double startSeconds,
            double endSeconds, int lane, string kind, DecoderResult result, bool parityBad)
        {
            foreach (int digit in digits)
            {
                if (!IsHex(digit))
                {
                    string printable = digit >= 0x20 && digit <= 0x7E
                        ? " '" + (char)digit + "'" : "";
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                        "ASCII frame: non-hex byte 0x"
                        + digit.ToString("X2", CultureInfo.InvariantCulture) + printable, lane));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                    return;
                }
            }
            if (digits.Count % 2 != 0)
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    "ASCII frame: odd hex digit count (" + digits.Count + ")", lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                return;
            }
            // The decoded gate reserves context for the largest legal 256-byte
            // Modbus ADU (512 hex characters plus colon/CRLF). Never declare
            // an oversized, out-of-window line a verified LRC-OK frame.
            if (digits.Count > 512)
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    "ASCII frame exceeds 256 bytes (" + (digits.Count / 2) + " bytes)", lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                return;
            }
            var data = new List<int>(digits.Count / 2);
            for (int k = 0; k < digits.Count; k += 2)
            {
                data.Add((Nibble(digits[k]) << 4) | Nibble(digits[k + 1]));
            }
            if (data.Count < 3)
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    "ASCII frame too short (" + data.Count + " bytes)", lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                return;
            }
            var payload = new List<int>(data.Count - 1);
            for (int k = 0; k < data.Count - 1; k++)
            {
                payload.Add(data[k]);
            }
            int want = Modbus.Lrc(payload, payload.Count);
            int got = data[data.Count - 1];
            int addr = data[0];
            int function = data[1];
            string head = "ASCII addr " + addr + " · " + Modbus.FunctionText(function)
                + " · " + data.Count + " bytes · ";
            if (want == got)
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds,
                    parityBad ? "error" : kind,
                    head + "LRC OK" + (parityBad
                        ? " · UART parity error (LRC does not certify parity)" : ""), lane)
                    { Diagnostic = parityBad
                        ? DecoderRowDiagnostic.Fault : DecoderRowDiagnostic.Unspecified });
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane,
                    parityBad ? "ERR" : addr.ToString("X2", CultureInfo.InvariantCulture)
                        + " " + function.ToString("X2", CultureInfo.InvariantCulture)));
            }
            else
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                    head + "LRC error (want 0x" + want.ToString("X2", CultureInfo.InvariantCulture)
                    + ", got 0x" + got.ToString("X2", CultureInfo.InvariantCulture) + ")", lane));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
            }
        }

        private static bool IsHex(int value)
        {
            return (value >= 0x30 && value <= 0x39)
                || (value >= 0x41 && value <= 0x46)
                || (value >= 0x61 && value <= 0x66);
        }

        private static int Nibble(int hexChar)
        {
            if (hexChar >= 0x30 && hexChar <= 0x39) return hexChar - 0x30;
            if (hexChar >= 0x41 && hexChar <= 0x46) return hexChar - 0x41 + 10;
            return hexChar - 0x61 + 10;
        }
    }
}
