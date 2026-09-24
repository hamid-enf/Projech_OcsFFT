// =====================================================================
// ENF OcsFFT — Core / Xmodem.cs
// ---------------------------------------------------------------------------
// R179 (C4): the classic XMODEM file transfer over the serial console —
// the console row's last missing capability (the R176 state scan's C4).
// 128-byte blocks, block numbers start at 1 and wrap 0xFF -> 0x00, the
// last block padded with 0x1A (Ctrl-Z), CRC-16/CCITT poly 0x1021 init
// 0x0000 unreflected — a DIFFERENT polynomial from the MODBUS 0x8005
// the C1 command checksums use (one CRC engine per protocol, never
// shared settings). Startup: the receiver polls 'C' (CRC mode) three
// times, then falls back to NAK (classic 8-bit checksum) up to ten
// attempts total — so ancient checksum-only senders still work; the
// sender waits for 'C' or NAK the same ten attempts and matches the
// receiver's polarity.
//
// THE ENGINES are pure Core over an injected IXmodemWire (one Read with
// a timeout, one raw Write) — the engine never owns a port, exactly the
// ISequenceWire doctrine. Receive writes every ACCEPTED block to the
// output stream INCLUDING the 0x1A padding of the last block — classic
// XMODEM cannot know the true file length (YMODEM's block-0 size header
// is a documented parked slot); Send counts the REAL bytes it consumed.
// Every accepted block is ACKed; a duplicate retransmission (same block
// number as the last good one) is ACKed but never written twice; a
// sequence break (want N got M) is fatal — CAN CAN and an honest
// ProtocolError; ten retries per block then CAN CAN; two consecutive
// CANs at the header position mean the peer cancelled; a faulted write
// is a ProtocolError, never a silent skip.
//
// HONEST LIMITS: single-file XMODEM only (no YMODEM batch, no batch
// header, no streaming mode); the sender treats a single CAN as a
// cancellation (the spec sends two — we are lenient); a CAN in the
// MIDDLE of a block is data, honoured at the header position only;
// receive-side timeouts resync with NAK (the classic retry dance).
// =====================================================================

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Enf.OcsFFT.Core
{
    /// <summary>How a transfer ended. Cancelled and TimedOut carry no
    /// blame; ProtocolError names the break.</summary>
    public enum XmodemStatus
    {
        /// <summary>All blocks transferred and the EOT ACKed.</summary>
        Ok,
        /// <summary>The cancel flag fired (the user pressed Stop) or the
        /// peer sent CAN/CAN — CAN CAN was written where the protocol
        /// demands it.</summary>
        Cancelled,
        /// <summary>The startup handshake expired (ten attempts).</summary>
        TimedOut,
        /// <summary>A protocol-level break (sequence, retries, a refused
        /// write) — Error names it.</summary>
        ProtocolError
    }

    /// <summary>The result of one transfer.</summary>
    public sealed class XmodemResult
    {
        public readonly XmodemStatus Status;
        /// <summary>Null for Ok/Cancelled/TimedOut; the ProtocolError
        /// text otherwise.</summary>
        public readonly string Error;
        /// <summary>Blocks accepted (receive) or ACKed (send).</summary>
        public readonly int Blocks;
        /// <summary>Receive: bytes written INCLUDING the last block's
        /// padding. Send: real input bytes consumed.</summary>
        public readonly long Bytes;
        /// <summary>True when the handshake fell back to the 8-bit
        /// checksum (a checksum-only peer).</summary>
        public readonly bool ChecksumMode;
        /// <summary>Total retries (NAKs answered + timeouts resynced)
        /// across the whole run.</summary>
        public readonly int Retries;
        /// <summary>Wall-clock duration in seconds.</summary>
        public readonly double DurationSeconds;

        public XmodemResult(XmodemStatus status, string error, int blocks,
            long bytes, bool checksumMode, int retries, double durationSeconds)
        {
            Status = status;
            Error = error;
            Blocks = blocks;
            Bytes = bytes;
            ChecksumMode = checksumMode;
            Retries = retries;
            DurationSeconds = durationSeconds;
        }
    }

    /// <summary>The byte pipe a transfer runs over (the App side rides
    /// the console's SerialService through an exclusive raw tap).</summary>
    public interface IXmodemWire
    {
        /// <summary>One byte, or -1 when the timeout expired.</summary>
        int Read(int timeoutMs);

        /// <summary>Raw bytes out; false when the port refused them.</summary>
        bool Write(byte[] payload);
    }

    /// <summary>The XMODEM engines (C4).</summary>
    public static class Xmodem
    {
        public const byte Soh = 0x01;
        public const byte Eot = 0x04;
        public const byte Ack = 0x06;
        public const byte Nak = 0x15;
        public const byte Can = 0x18;
        /// <summary>'C' — the CRC-mode startup poll.</summary>
        public const byte CrcRequest = 0x43;
        /// <summary>Payload bytes per block.</summary>
        public const int DataLength = 128;
        /// <summary>SOH + seq + ~seq + 128 data + crc16 hi/lo.</summary>
        public const int CrcPacketLength = 133;
        /// <summary>SOH + seq + ~seq + 128 data + sum8.</summary>
        public const int ChecksumPacketLength = 132;
        /// <summary>Ctrl-Z — the classic last-block padding.</summary>
        public const byte Padding = 0x1A;
        /// <summary>Retries per block (then CAN CAN).</summary>
        public const int MaxRetries = 10;
        /// <summary>Startup attempts: 'C' x3 then NAK to ten total.</summary>
        public const int StartupAttempts = 10;
        /// <summary>Per-byte read timeout.</summary>
        public const int ReadTimeoutMs = 1000;

        /// <summary>CRC-16/XMODEM: poly 0x1021, init 0x0000, MSB-first,
        /// no reflection, no xorout. Known vector: "123456789" ->
        /// 0x31C3.</summary>
        public static ushort Crc16(byte[] data, int offset, int count)
        {
            if (data == null) throw new ArgumentNullException("data");
            ushort crc = 0;
            for (int i = 0; i < count; i++)
            {
                crc ^= (ushort)(data[offset + i] << 8);
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 0x8000) != 0
                        ? (ushort)((crc << 1) ^ 0x1021)
                        : (ushort)(crc << 1);
                }
            }
            return crc;
        }

        /// <summary>The classic 8-bit checksum: the low byte of the sum.</summary>
        public static byte Sum8(byte[] data, int offset, int count)
        {
            if (data == null) throw new ArgumentNullException("data");
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                total += data[offset + i];
            }
            return (byte)(total & 0xFF);
        }

        /// <summary>Compose one block: SOH, block, ~block, the data padded
        /// with 0x1A to 128 bytes, then the check field (CRC-16
        /// big-endian, or sum8 in checksum mode).</summary>
        public static byte[] ComposePacket(byte blockNumber, byte[] data,
            int offset, int count, bool checksumMode)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (count < 0 || count > DataLength)
            {
                throw new ArgumentOutOfRangeException("count",
                    "a block carries 0..128 bytes (got " + count + ").");
            }
            byte[] packet = new byte[checksumMode
                ? ChecksumPacketLength : CrcPacketLength];
            packet[0] = Soh;
            packet[1] = blockNumber;
            packet[2] = (byte)~blockNumber;
            for (int i = 0; i < DataLength; i++)
            {
                packet[3 + i] = i < count ? data[offset + i] : Padding;
            }
            if (checksumMode)
            {
                packet[3 + DataLength] = Sum8(packet, 3, DataLength);
            }
            else
            {
                ushort crc = Crc16(packet, 3, DataLength);
                packet[3 + DataLength] = (byte)(crc >> 8);
                packet[4 + DataLength] = (byte)(crc & 0xFF);
            }
            return packet;
        }

        /// <summary>Receive a file: poll 'C'/NAK, read blocks to the
        /// output stream, ACK the good, NAK the bad, ACK the EOT.
        /// Never throws for protocol problems — every break is an
        /// honest XmodemResult. (Null streams are programmer errors.)</summary>
        public static XmodemResult Receive(IXmodemWire wire, Stream output,
            Func<bool> cancelRequested, Action<long, int> onProgress)
        {
            if (wire == null) throw new ArgumentNullException("wire");
            if (output == null) throw new ArgumentNullException("output");
            Stopwatch watch = Stopwatch.StartNew();
            int retries = 0;          // per-block budget, resets on a good block
            int totalRetries = 0;     // the run's total, rides the result
            int blocks = 0;
            int last = -1;

            // ---- startup: 'C' x3 (CRC), then NAK (checksum) to 10 tries
            bool polarityCrc = true;
            int tries = 0;
            int first = -1;
            while (tries < StartupAttempts)
            {
                if (!wire.Write(new byte[] { polarityCrc ? CrcRequest : Nak }))
                {
                    return new XmodemResult(XmodemStatus.ProtocolError,
                        "the port refused the write", blocks,
                        (long)blocks * DataLength, false, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                if (cancelRequested != null && cancelRequested())
                {
                    return new XmodemResult(XmodemStatus.Cancelled, null,
                        blocks, (long)blocks * DataLength, false, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                int polled = wire.Read(ReadTimeoutMs);
                if (polled == Soh || polled == Eot || polled == Can)
                {
                    first = polled;
                    break;
                }
                tries++;
                if (polarityCrc && tries >= 3)
                {
                    polarityCrc = false;
                }
            }
            if (first < 0)
            {
                return new XmodemResult(XmodemStatus.TimedOut,
                    "the sender never started (10 attempts: C x3 then NAK)",
                    blocks, (long)blocks * DataLength, false, totalRetries,
                    watch.Elapsed.TotalSeconds);
            }

            // ---- the transfer loop (first holds the first header byte)
            bool checksumMode = !polarityCrc;
            int header = first;
            int canCount = 0;
            byte[] data = new byte[DataLength];
            while (true)
            {
                if (cancelRequested != null && cancelRequested())
                {
                    wire.Write(new byte[] { Can, Can });
                    return new XmodemResult(XmodemStatus.Cancelled, null,
                        blocks, (long)blocks * DataLength, checksumMode,
                        totalRetries, watch.Elapsed.TotalSeconds);
                }
                if (header < 0)
                {
                    header = wire.Read(ReadTimeoutMs);
                }
                if (header < 0)
                {
                    // a header timeout — resync with NAK, the classic retry
                    retries++;
                    totalRetries++;
                    if (retries > MaxRetries)
                    {
                        wire.Write(new byte[] { Can, Can });
                        return new XmodemResult(XmodemStatus.ProtocolError,
                            "too many retries (10) waiting for a block",
                            blocks, (long)blocks * DataLength, checksumMode,
                            totalRetries, watch.Elapsed.TotalSeconds);
                    }
                    wire.Write(new byte[] { Nak });
                    header = -1;
                    continue;
                }
                if (header == Eot)
                {
                    wire.Write(new byte[] { Ack });
                    return new XmodemResult(XmodemStatus.Ok, null, blocks,
                        (long)blocks * DataLength, checksumMode, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                if (header == Can)
                {
                    canCount++;
                    if (canCount >= 2)
                    {
                        return new XmodemResult(XmodemStatus.Cancelled, null,
                            blocks, (long)blocks * DataLength, checksumMode,
                            totalRetries, watch.Elapsed.TotalSeconds);
                    }
                    header = -1;
                    continue;
                }
                if (header != Soh)
                {
                    // garbage at the header position — resync like a timeout
                    retries++;
                    totalRetries++;
                    if (retries > MaxRetries)
                    {
                        wire.Write(new byte[] { Can, Can });
                        return new XmodemResult(XmodemStatus.ProtocolError,
                            "too many retries (10) on garbage headers",
                            blocks, (long)blocks * DataLength, checksumMode,
                            totalRetries, watch.Elapsed.TotalSeconds);
                    }
                    wire.Write(new byte[] { Nak });
                    header = -1;
                    continue;
                }
                canCount = 0;
                // ---- the block: seq, ~seq, 128 data, the check field
                int seq = wire.Read(ReadTimeoutMs);
                int complement = wire.Read(ReadTimeoutMs);
                bool ok = seq >= 0 && complement >= 0
                    && (seq ^ complement) == 0xFF;
                for (int i = 0; i < DataLength; i++)
                {
                    int value = wire.Read(ReadTimeoutMs);
                    if (value < 0)
                    {
                        ok = false;
                    }
                    data[i] = (byte)value;
                }
                if (ok)
                {
                    if (checksumMode)
                    {
                        int got = wire.Read(ReadTimeoutMs);
                        ok = got >= 0 && got == (int)Sum8(data, 0, DataLength);
                    }
                    else
                    {
                        int hi = wire.Read(ReadTimeoutMs);
                        int lo = wire.Read(ReadTimeoutMs);
                        ok = hi >= 0 && lo >= 0
                            && ((hi << 8) | lo) == (int)Crc16(data, 0, DataLength);
                    }
                }
                if (!ok)
                {
                    retries++;
                    totalRetries++;
                    if (retries > MaxRetries)
                    {
                        wire.Write(new byte[] { Can, Can });
                        return new XmodemResult(XmodemStatus.ProtocolError,
                            "too many retries (10) on bad blocks",
                            blocks, (long)blocks * DataLength, checksumMode,
                            totalRetries, watch.Elapsed.TotalSeconds);
                    }
                    wire.Write(new byte[] { Nak });
                    header = -1;
                    continue;
                }
                // ---- sequence bookkeeping
                int expected = blocks == 0 ? 1 : (last + 1) & 0xFF;
                if (seq == last)
                {
                    // a duplicate retransmission — ACK, never double-write
                    wire.Write(new byte[] { Ack });
                    header = -1;
                    continue;
                }
                if (seq != expected)
                {
                    wire.Write(new byte[] { Can, Can });
                    return new XmodemResult(XmodemStatus.ProtocolError,
                        "block sequence broke (want " + expected.ToString(
                            CultureInfo.InvariantCulture) + " got "
                            + seq.ToString(CultureInfo.InvariantCulture) + ")",
                        blocks, (long)blocks * DataLength, checksumMode,
                        totalRetries, watch.Elapsed.TotalSeconds);
                }
                output.Write(data, 0, DataLength);
                blocks++;
                last = seq;
                retries = 0;
                wire.Write(new byte[] { Ack });
                if (onProgress != null)
                {
                    onProgress((long)blocks * DataLength, blocks);
                }
                header = -1;
            }
        }

        /// <summary>Send a file: wait for the receiver's polarity ('C' =
        /// CRC, NAK = checksum), push blocks until ACKed, then the EOT
        /// dance (a NAKed EOT is resent — the classic end). Never throws
        /// for protocol problems.</summary>
        public static XmodemResult Send(IXmodemWire wire, Stream input,
            Func<bool> cancelRequested, Action<long, int> onProgress)
        {
            if (wire == null) throw new ArgumentNullException("wire");
            if (input == null) throw new ArgumentNullException("input");
            Stopwatch watch = Stopwatch.StartNew();
            int totalRetries = 0;

            // ---- startup: wait for 'C' (CRC) or NAK (checksum)
            int mode = 0;             // 0 none, 1 crc, 2 checksum
            int tries = 0;
            while (tries < StartupAttempts)
            {
                int polled = wire.Read(ReadTimeoutMs);
                if (polled == Can)
                {
                    return new XmodemResult(XmodemStatus.Cancelled,
                        "the receiver sent CAN", 0, 0, false, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                if (polled == CrcRequest)
                {
                    mode = 1;
                    break;
                }
                if (polled == Nak)
                {
                    mode = 2;
                    break;
                }
                tries++;
            }
            if (mode == 0)
            {
                return new XmodemResult(XmodemStatus.TimedOut,
                    "the receiver never started (10 attempts)", 0, 0, false,
                    totalRetries, watch.Elapsed.TotalSeconds);
            }
            bool checksumMode = mode == 2;

            // ---- the blocks
            byte[] buffer = new byte[DataLength];
            int block = 1;
            int blocks = 0;
            long position = 0;
            while (true)
            {
                int count = input.Read(buffer, 0, DataLength);
                if (count <= 0)
                {
                    break;
                }
                if (cancelRequested != null && cancelRequested())
                {
                    wire.Write(new byte[] { Can, Can });
                    return new XmodemResult(XmodemStatus.Cancelled, null,
                        blocks, position, checksumMode, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                byte[] packet = ComposePacket((byte)block, buffer, 0, count,
                    checksumMode);
                int attempt = 0;
                while (true)
                {
                    if (!wire.Write(packet))
                    {
                        return new XmodemResult(XmodemStatus.ProtocolError,
                            "the port refused the write", blocks, position,
                            checksumMode, totalRetries,
                            watch.Elapsed.TotalSeconds);
                    }
                    int verdict = wire.Read(ReadTimeoutMs);
                    if (verdict == Ack)
                    {
                        break;
                    }
                    if (verdict == Can)
                    {
                        return new XmodemResult(XmodemStatus.Cancelled, null,
                            blocks, position, checksumMode, totalRetries,
                            watch.Elapsed.TotalSeconds);
                    }
                    attempt++;
                    totalRetries++;
                    if (attempt > MaxRetries)
                    {
                        wire.Write(new byte[] { Can, Can });
                        return new XmodemResult(XmodemStatus.ProtocolError,
                            "the receiver stopped ACKing (10 retries)",
                            blocks, position, checksumMode, totalRetries,
                            watch.Elapsed.TotalSeconds);
                    }
                }
                blocks++;
                position += count;
                block = (block + 1) & 0xFF;
                if (onProgress != null)
                {
                    onProgress(position, blocks);
                }
            }

            // ---- the EOT (a NAK here means resend it, the classic dance)
            int eotTries = 0;
            while (true)
            {
                if (cancelRequested != null && cancelRequested())
                {
                    wire.Write(new byte[] { Can, Can });
                    return new XmodemResult(XmodemStatus.Cancelled, null,
                        blocks, position, checksumMode, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                wire.Write(new byte[] { Eot });
                int verdict = wire.Read(ReadTimeoutMs);
                if (verdict == Ack)
                {
                    return new XmodemResult(XmodemStatus.Ok, null, blocks,
                        position, checksumMode, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                if (verdict == Can)
                {
                    return new XmodemResult(XmodemStatus.Cancelled, null,
                        blocks, position, checksumMode, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
                eotTries++;
                totalRetries++;
                if (eotTries > MaxRetries)
                {
                    wire.Write(new byte[] { Can, Can });
                    return new XmodemResult(XmodemStatus.ProtocolError,
                        "the receiver never ACKed the EOT (10 retries)",
                        blocks, position, checksumMode, totalRetries,
                        watch.Elapsed.TotalSeconds);
                }
            }
        }
    }
}
