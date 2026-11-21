// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / SmbusDecoder.cs
// ---------------------------------------------------------------------------
// R177 (decoder wave 2): the System Management Bus decoder — the L1
// tail's two-wire management row. SMBus rides ON I2C wires: this decoder
// reuses the SHARED I2C extraction (I2cBytes — the one-truth rule: the
// bytes an SMBus verdict is judged on are the SAME bytes the I2C view
// shows) and interprets the TRANSACTION layer above them.
//
// The protocols (SMBus 2.0 §5.5, pinned from the specification):
//   Quick Command, Send/Receive Byte, Write/Read Byte, Write/Read Word
//   (LITTLE-ENDIAN: the low byte is sent first), Process Call, Block
//   Write/Block Read (a leading count byte; a count that does not match
//   the remaining bytes is an UNRECOGNIZED shape — never a guess),
//   Host Notify (a Write-Word-shaped message to the SMBus Host address
//   0x08 whose command code is REPLACED by the alerting device's
//   address, byte = address << 1) and the Alert Response read (ARA
//   0x0C, one byte: the alerting device's address << 1).
//
// PEC (packet error checking, SMBus 1.1+): CRC-8 with the polynomial
// x^8 + x^2 + x + 1 (0x07), initialised to zero, computed over ALL
// message bytes INCLUDING the address bytes — across repeated starts —
// and EXCLUDING the ack bits and the start/stop conditions. When pec is
// on, the LAST byte of the transaction is the PEC and a mismatch is
// flagged loudly in the row (want/got). When pec is off the trailing
// byte stays DATA — the decoder never guesses a PEC presence.
//
// Reserved 7-bit addresses (SMBus 2.0 Table 4) are NAMED in the row:
// 0x00 general call, 0x01 CBUS, 0x02 different bus format, 0x03-0x07
// reserved, 0x08 SMBus Host, 0x0C Alert Response, 0x28 ACCESS.bus host,
// 0x37 ACCESS.bus default, 0x61 Device Default (ARP), 0x78-0x7B 10-bit
// addressing, 0x7C-0x7F reserved.
//
// HONESTY RULES: a transaction whose shape matches NO standard protocol
// is reported as kind smbus-unrecognized (the bytes shown, the semantics
// never invented); a transaction cut by the capture end (no STOP) is
// still judged on the bytes that were genuinely clocked; config problems
// (bad pins, a bad pec option) go to DecoderResult.Error before any
// decoding. AUTO-DETECT is deliberately NOT extended to SMBus: the wire
// is indistinguishable from I2C — the choice is the user's.
//
// All semantics were verified by the Python mirror (mirror_r177.py)
// BEFORE this file existed — texts, PEC goldens, the reserved names and
// the unrecognized paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// System Management Bus decoder: SCL + SDA pins (both required, two
    /// different lanes — the I2C wiring). Option: pec (on|off, default off).
    /// </summary>
    public sealed class SmbusDecoder : IDecoder
    {
        /// <summary>Pin role of the clock line (required).</summary>
        public const string SclPin = "scl";
        /// <summary>Pin role of the data line (required).</summary>
        public const string SdaPin = "sda";
        /// <summary>Option: "on" to verify the trailing PEC byte.</summary>
        public const string PecOption = "pec";

        public string Name { get { return "SMBus"; } }
        public string Description
        {
            get
            {
                return "System Management Bus on the I2C wires: Quick/Send/Receive/Write/Read "
                    + "Byte+Word, Process Call, Block Read/Write, Host Notify, Alert Response, "
                    + "reserved-address naming and optional PEC (CRC-8) verification.";
            }
        }
        public DecoderPin[] Pins
        {
            get
            {
                return new[] { new DecoderPin(SclPin, true), new DecoderPin(SdaPin, true) };
            }
        }

        /// <summary>The SMBus PEC: CRC-8, polynomial x^8+x^2+x+1 (0x07),
        /// init 0, MSB first, no reflection, no final xor.</summary>
        public static int Crc8(IEnumerable<int> message)
        {
            if (message == null) throw new ArgumentNullException("message");
            int crc = 0;
            foreach (int value in message)
            {
                crc ^= value & 0xFF;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 0x80) != 0 ? ((crc << 1) ^ 0x07) & 0xFF : (crc << 1) & 0xFF;
                }
            }
            return crc;
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? scl = config.LaneOf(SclPin);
            if (scl == null)
            {
                result.Error = "SMBus needs the '" + SclPin + "' pin mapped to a lane.";
                return result;
            }
            int? sda = config.LaneOf(SdaPin);
            if (sda == null)
            {
                result.Error = "SMBus needs the '" + SdaPin + "' pin mapped to a lane.";
                return result;
            }
            if (scl.Value < 0 || scl.Value >= capture.LaneCount)
            {
                result.Error = SclPin + " lane " + scl.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (sda.Value < 0 || sda.Value >= capture.LaneCount)
            {
                result.Error = SdaPin + " lane " + sda.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (scl.Value == sda.Value)
            {
                result.Error = "SMBus needs '" + SclPin + "' and '" + SdaPin
                    + "' on two DIFFERENT lanes (both mapped to " + scl.Value + ").";
                return result;
            }
            string pec = config.Option(PecOption, "off");
            if (pec != "on" && pec != "off")
            {
                result.Error = "SMBus pec option must be on or off, got '" + pec + "'.";
                return result;
            }
            bool pecOn = pec == "on";

            double fs = capture.SampleRateHz;

            List<I2cItem> items = I2cBytes.Extract(capture, scl.Value, sda.Value);
            I2cBytes.AddBitAnnotations(capture, scl.Value, sda.Value, items, result);

            // ---- group the items into transactions (Start .. Stop; a
            // Restart stays INSIDE the current transaction — SMBus read
            // protocols are one transaction across the repeated start).
            var transactions = new List<Transaction>();
            Transaction current = null;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            int seamIndex = 0;
            foreach (I2cItem item in items)
            {
                long itemStart = item.Kind == I2cItem.KindByte
                    ? item.StartSample : item.ConditionSample;
                while (seamIndex < seams.Length && itemStart >= seams[seamIndex])
                {
                    // A partial SMBus transaction cannot be judged across a
                    // gap, even when completed I2C bytes preceded the gap.
                    current = null;
                    seamIndex++;
                }
                if (item.Kind == I2cItem.KindStart)
                {
                    if (current != null)
                    {
                        current.LastSample = item.ConditionSample;
                        transactions.Add(current);   // no STOP: still judged, honestly
                    }
                    current = new Transaction();
                    current.StartSample = item.ConditionSample;
                }
                else if (item.Kind == I2cItem.KindStop)
                {
                    if (current != null)
                    {
                        current.StopSample = item.ConditionSample;
                        current.HasStop = true;
                        transactions.Add(current);
                        current = null;
                    }
                }
                else if (item.Kind == I2cItem.KindByte && current != null)
                {
                    current.LastSample = Math.Max(current.LastSample, (long)Math.Ceiling(item.EndSample));
                    // A read terminates with a deliberate NACK from the master.
                    // A NACK on the address, or on a write's data, is different.
                    if (!item.Acked && (item.IsAddress
                        || (current.Segments.Count > 0 && current.Segments[current.Segments.Count - 1].Rw == 0)))
                        current.UnexpectedNacks++;
                    if (item.IsAddress)
                    {
                        Segment segment = new Segment();
                        segment.Address = item.Value >> 1;
                        segment.Rw = item.Value & 1;
                        segment.Data.Add(item.Value);
                        current.Segments.Add(segment);
                    }
                    else if (current.Segments.Count > 0)
                    {
                        current.Segments[current.Segments.Count - 1].Data.Add(item.Value);
                    }
                }
            }
            // There may be no item after the last gap to trigger the loop
            // above; an open transaction from before that gap is incomplete.
            if (current != null && seamIndex == seams.Length)
            {
                transactions.Add(current);
            }

            foreach (Transaction transaction in transactions)
            {
                AppendTransaction(transaction, fs, pecOn, sda.Value, result);
            }
            result.AssignUnknownRowLanes(config.LaneOf(SdaPin));
            return result;
        }

        private static void AppendTransaction(Transaction transaction, double fs,
            bool pecOn, int sdaLane, DecoderResult result)
        {
            double startSeconds = transaction.StartSample / fs;
            double endSeconds = transaction.HasStop
                ? (transaction.StopSample + 1) / fs
                : Math.Max(transaction.StartSample + 1, transaction.LastSample) / fs;
            if (transaction.Segments.Count == 0)
            {
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "smbus-empty",
                    "Empty START/STOP" + (transaction.HasStop ? "" : " · no STOP"), sdaLane));
                return;
            }

            // peel the PEC: the last byte of the whole transaction (only
            // when there is at least one data byte — Quick Command has
            // no PEC variant).
            int? pecByte = null;
            int payload = 0;
            foreach (Segment segment in transaction.Segments)
            {
                payload += segment.Data.Count - 1;
            }
            Segment lastSegment = transaction.Segments[transaction.Segments.Count - 1];
            if (pecOn && payload >= 1 && lastSegment.Data.Count >= 2)
                pecByte = lastSegment.Data[lastSegment.Data.Count - 1];

            var views = new List<List<int>>();
            var message = new List<int>();
            for (int si = 0; si < transaction.Segments.Count; si++)
            {
                List<int> data = new List<int>(transaction.Segments[si].Data);
                if (si == transaction.Segments.Count - 1 && pecByte != null)
                {
                    data.RemoveAt(data.Count - 1);
                }
                views.Add(data);
                message.AddRange(data);
            }
            bool pecOk = pecByte != null && Crc8(message) == pecByte.Value;

            Segment first = transaction.Segments.Count > 0 ? transaction.Segments[0] : null;
            int address = first != null ? first.Address : 0;
            int rw = first != null ? first.Rw : 0;
            List<int> payloadBytes = new List<int>();
            if (first != null)
            {
                for (int i = 1; i < views[0].Count; i++) payloadBytes.Add(views[0][i]);
            }

            bool recognized = true;
            string text = null;
            // R177b: initialized explicitly - the flag-correlated assignment
            // below (every leaf assigns OR sets recognized=false, and the
            // !recognized block assigns) is LOGICALLY exhaustive but not
            // DEFINITE-ASSIGNMENT-provable: the compiler cannot correlate
            // the recognized flag with the assignment guards (CS0165).
            string annotation = null;

            if (transaction.Segments.Count == 1)
            {
                if (payloadBytes.Count == 0)
                {
                    text = "Quick Command 0x" + Hex2(address) + " "
                        + (rw == 0 ? "W" : "R");
                    annotation = "Quick Command 0x" + Hex2(address);
                }
                else if (rw == 0 && payloadBytes.Count == 1)
                {
                    text = "Send Byte 0x" + Hex2(address) + " = 0x" + Hex2(payloadBytes[0]);
                    annotation = "Send Byte 0x" + Hex2(address);
                }
                else if (rw == 1 && payloadBytes.Count == 1)
                {
                    if (address == 0x0C)
                    {
                        text = "Alert Response · device 0x" + Hex2(payloadBytes[0] >> 1);
                        annotation = "Alert Response";
                    }
                    else
                    {
                        text = "Receive Byte 0x" + Hex2(address) + " = 0x"
                            + Hex2(payloadBytes[0]);
                        annotation = "Receive Byte 0x" + Hex2(address);
                    }
                }
                else if (rw == 0 && payloadBytes.Count == 2)
                {
                    text = "Write Byte 0x" + Hex2(address) + " cmd 0x" + Hex2(payloadBytes[0])
                        + " data 0x" + Hex2(payloadBytes[1]);
                    annotation = "Write Byte 0x" + Hex2(address);
                }
                else if (rw == 0 && address == 0x08 && payloadBytes.Count == 3)
                {
                    int value = Word(payloadBytes, 1);
                    text = "Host Notify · device 0x" + Hex2(payloadBytes[0] >> 1)
                        + " data 0x" + value.ToString("X4", CultureInfo.InvariantCulture)
                        + " (" + value.ToString(CultureInfo.InvariantCulture) + ")";
                    annotation = "Host Notify";
                }
                else if (rw == 0 && payloadBytes.Count == 3)
                {
                    int value = Word(payloadBytes, 1);
                    text = "Write Word 0x" + Hex2(address) + " cmd 0x" + Hex2(payloadBytes[0])
                        + " = 0x" + value.ToString("X4", CultureInfo.InvariantCulture)
                        + " (" + value.ToString(CultureInfo.InvariantCulture) + ")";
                    annotation = "Write Word 0x" + Hex2(address);
                }
                else if (rw == 0 && payloadBytes.Count >= 3)
                {
                    int count = payloadBytes[1];
                    if (payloadBytes.Count == 2 + count)
                    {
                        text = "Block Write 0x" + Hex2(address) + " cmd 0x"
                            + Hex2(payloadBytes[0]) + " · "
                            + count.ToString(CultureInfo.InvariantCulture) + " bytes: "
                            + FormatBytes(payloadBytes, 2);
                        annotation = "Block Write 0x" + Hex2(address);
                    }
                    else
                    {
                        recognized = false;
                    }
                }
                else
                {
                    recognized = false;
                }
            }
            else if (transaction.Segments.Count == 2
                && transaction.Segments[0].Address == transaction.Segments[1].Address
                && transaction.Segments[0].Rw == 0
                && transaction.Segments[1].Rw == 1)
            {
                List<int> written = new List<int>();
                for (int i = 1; i < views[0].Count; i++) written.Add(views[0][i]);
                List<int> read = new List<int>();
                for (int i = 1; i < views[1].Count; i++) read.Add(views[1][i]);
                if (written.Count == 1 && read.Count == 1)
                {
                    text = "Read Byte 0x" + Hex2(address) + " cmd 0x" + Hex2(written[0])
                        + " = 0x" + Hex2(read[0]);
                    annotation = "Read Byte 0x" + Hex2(address);
                }
                else if (written.Count == 1 && read.Count == 2)
                {
                    int value = Word(read, 0);
                    text = "Read Word 0x" + Hex2(address) + " cmd 0x" + Hex2(written[0])
                        + " = 0x" + value.ToString("X4", CultureInfo.InvariantCulture)
                        + " (" + value.ToString(CultureInfo.InvariantCulture) + ")";
                    annotation = "Read Word 0x" + Hex2(address);
                }
                else if (written.Count == 1 && read.Count >= 1)
                {
                    int count = read[0];
                    if (read.Count == 1 + count)
                    {
                        text = "Block Read 0x" + Hex2(address) + " cmd 0x" + Hex2(written[0])
                            + " · " + count.ToString(CultureInfo.InvariantCulture) + " bytes: "
                            + FormatBytes(read, 1);
                        annotation = "Block Read 0x" + Hex2(address);
                    }
                    else
                    {
                        recognized = false;
                    }
                }
                else if (written.Count == 3 && read.Count == 2)
                {
                    int writtenValue = Word(written, 1);
                    int readValue = Word(read, 0);
                    text = "Process Call 0x" + Hex2(address) + " cmd 0x" + Hex2(written[0])
                        + " write 0x" + writtenValue.ToString("X4", CultureInfo.InvariantCulture)
                        + " (" + writtenValue.ToString(CultureInfo.InvariantCulture) + ")"
                        + " read 0x" + readValue.ToString("X4", CultureInfo.InvariantCulture)
                        + " (" + readValue.ToString(CultureInfo.InvariantCulture) + ")";
                    annotation = "Process Call 0x" + Hex2(address);
                }
                else
                {
                    recognized = false;
                }
            }
            else
            {
                recognized = false;
            }

            if (!recognized)
            {
                text = "Unrecognized 0x" + Hex2(address) + " · "
                    + payloadBytes.Count.ToString(CultureInfo.InvariantCulture) + " bytes";
                annotation = "Unrecognized 0x" + Hex2(address);
            }

            if (pecByte != null)
            {
                if (pecOk)
                {
                    text += " · PEC ok";
                }
                else
                {
                    text += " · PEC BAD (want 0x" + Hex2(Crc8(message)) + ", got 0x"
                        + Hex2(pecByte.Value) + ")";
                }
            }

            if (!transaction.HasStop) text += " · no STOP";
            if (transaction.UnexpectedNacks > 0)
                text += " · NACK on address/write data (" + transaction.UnexpectedNacks
                    .ToString(CultureInfo.InvariantCulture) + ")";
            string reserved = ReservedName(address);
            if (reserved != null
                && !text.StartsWith("Host Notify", StringComparison.Ordinal)
                && !text.StartsWith("Alert Response", StringComparison.Ordinal))
            {
                text += " · " + reserved;
            }

            result.Rows.Add(new DecoderRow(startSeconds, endSeconds,
                recognized ? "smbus" : "smbus-unrecognized", text));
            result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds,
                sdaLane, annotation));
            if ((pecByte != null && !pecOk) || transaction.UnexpectedNacks > 0 || !transaction.HasStop)
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds,
                    sdaLane, "ERR"));
        }

        private static string FormatBytes(List<int> bytes, int from)
        {
            var parts = new List<string>();
            for (int i = from; i < bytes.Count; i++) parts.Add(Hex2(bytes[i]));
            return string.Join(" ", parts.ToArray());
        }

        /// <summary>A little-endian 16-bit word at the given offset.</summary>
        private static int Word(List<int> bytes, int offset)
        {
            return ((bytes[offset + 1] & 0xFF) << 8) | (bytes[offset] & 0xFF);
        }

        private static string Hex2(int value)
        {
            return value.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>The SMBus 2.0 Table 4 reserved-address names (null when
        /// the address is a free device address).</summary>
        private static string ReservedName(int address)
        {
            if (address == 0x00) return "general call";
            if (address == 0x01) return "CBUS address";
            if (address == 0x02) return "reserved (different bus format)";
            if (address == 0x08) return "SMBus Host";
            if (address == 0x0C) return "Alert Response address";
            if (address == 0x28) return "ACCESS.bus host";
            if (address == 0x37) return "ACCESS.bus default address";
            if (address == 0x61) return "Device Default address (ARP)";
            if (address >= 0x03 && address <= 0x07) return "reserved";
            if (address >= 0x78 && address <= 0x7B) return "10-bit addressing";
            if (address >= 0x7C) return "reserved";
            return null;
        }

        private sealed class Segment
        {
            public int Address;
            public int Rw;
            public readonly List<int> Data = new List<int>();   // Data[0] = address byte
        }

        private sealed class Transaction
        {
            public long StartSample;
            public long StopSample;
            public bool HasStop;
            public long LastSample;
            public int UnexpectedNacks;
            public readonly List<Segment> Segments = new List<Segment>();
        }
    }
}
