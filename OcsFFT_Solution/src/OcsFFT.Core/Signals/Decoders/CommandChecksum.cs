// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / CommandChecksum.cs
// ---------------------------------------------------------------------------
// R161 (Epoch 4.7, gap C1): CONSOLE CHECKSUMS — sum-8 / XOR-8 / CRC-16
// appended to sent commands, the Docklight/RealTerm class. The console
// (SendPanel) computes the checksum over the PAYLOAD BYTES and appends
// it as readable uppercase hex before the line terminator:
//   - ASCII mode: "MEAS?" -> "MEAS? F631" (the checksum rides as text);
//   - HEX mode: "01 03" -> "01 03 4B37" — the hex parser then appends
//     the checksum BYTES to the wire payload (binary framing).
// ONE ENGINE: the CRC-16 delegates to the RTU decoder's Modbus.Crc16
// (poly 0xA001, init 0xFFFF; the standard anchor "123456789" ->
// 0x4B37, already pinned by the Modbus tests) — never a second CRC.
// Semantics pinned by mirror_r161.py, written BEFORE this file.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The console checksum family.</summary>
    public enum CommandChecksumKind
    {
        /// <summary>No checksum (the text passes through unchanged).</summary>
        None,
        /// <summary>Sum of the payload bytes, truncated to 8 bits.</summary>
        Sum8,
        /// <summary>XOR of the payload bytes.</summary>
        Xor8,
        /// <summary>CRC-16/MODBUS over the payload bytes.</summary>
        Crc16
    }

    /// <summary>The console checksum engine (R161, C1).</summary>
    public static class CommandChecksum
    {
        /// <summary>The checksum value: Sum8/Xor8 as 0..255, Crc16 as
        /// 0..0xFFFF, None as 0. The empty payload computes its honest
        /// identities (sum 0, xor 0, CRC 0xFFFF - the init survives).</summary>
        public static int Compute(byte[] payload, CommandChecksumKind kind)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            switch (kind)
            {
                case CommandChecksumKind.None:
                    return 0;
                case CommandChecksumKind.Sum8:
                {
                    int sum = 0;
                    foreach (byte b in payload) sum += b;
                    return sum & 0xFF;
                }
                case CommandChecksumKind.Xor8:
                {
                    int x = 0;
                    foreach (byte b in payload) x ^= b;
                    return x & 0xFF;
                }
                case CommandChecksumKind.Crc16:
                {
                    // ONE engine: the RTU decoder's CRC.
                    var data = new int[payload.Length];
                    for (int i = 0; i < payload.Length; i++) data[i] = payload[i];
                    return Modbus.Crc16(data, data.Length);
                }
                default:
                    throw new ArgumentException("Unknown checksum kind " + (int)kind + ".");
            }
        }

        /// <summary>The formatted checksum: 2 uppercase hex digits for
        /// Sum8/Xor8, 4 for Crc16, empty for None.</summary>
        public static string ChecksumHex(byte[] payload, CommandChecksumKind kind)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            switch (kind)
            {
                case CommandChecksumKind.None:
                    return "";
                case CommandChecksumKind.Sum8:
                case CommandChecksumKind.Xor8:
                    return Compute(payload, kind).ToString("X2", CultureInfo.InvariantCulture);
                case CommandChecksumKind.Crc16:
                    return Compute(payload, kind).ToString("X4", CultureInfo.InvariantCulture);
                default:
                    throw new ArgumentException("Unknown checksum kind " + (int)kind + ".");
            }
        }

        /// <summary>The send path: text + " " + the formatted checksum
        /// (None returns the text unchanged). An empty payload has
        /// nothing to checksum — refused, never a silent append.</summary>
        public static string AppendTo(string text, byte[] data, CommandChecksumKind kind)
        {
            if (text == null) throw new ArgumentNullException("text");
            if (kind == CommandChecksumKind.None) return text;
            if (data == null) throw new ArgumentNullException("data");
            if (data.Length == 0)
                throw new ArgumentException("Nothing to checksum - the payload is empty.");
            return text + " " + ChecksumHex(data, kind);
        }
    }
}
