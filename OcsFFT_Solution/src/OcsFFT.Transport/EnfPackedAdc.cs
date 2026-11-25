using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>RAW ADC offset-binary codec. Its v1 stream parser is guarded
    /// by a per-session opt-in; legacy signed I8/I16 and aggregate modes are
    /// distinct and unchanged.</summary>
    internal static class EnfPackedAdc
    {
        internal static short[] Decode(int bits, int count, byte[] payload)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            return DecodeSegment(bits, count, payload, 0, payload.Length);
        }

        // Parse a bounded datagram segment without copying its packed bytes.
        // Validate count, exact length and padding before allocating output.
        internal static short[] DecodeSegment(int bits, int count, byte[] payload, int offset, int length)
        {
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
                throw new ArgumentOutOfRangeException("bits");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (payload == null) throw new ArgumentNullException("payload");
            if (offset < 0 || length < 0 || offset > payload.Length - length)
                throw new ArgumentOutOfRangeException("offset");
            long bitLength = (long)bits * count;
            long byteLength = (bitLength + 7) / 8;
            if (byteLength != length) throw new FormatException("count/length mismatch");
            int used = (int)(bitLength % 8);
            if (used != 0 && (payload[offset + length - 1] >> used) != 0)
                throw new FormatException("nonzero tail padding");

            var result = new short[count];
            uint accumulator = 0, mask = (1u << bits) - 1u;
            int have = 0, pos = offset;
            for (int i = 0; i < count; i++)
            {
                // Before refilling have < bits <= 16; after adding one byte
                // it is at most 23, so the uint accumulator cannot overflow.
                while (have < bits)
                {
                    accumulator |= (uint)payload[pos++] << have;
                    have += 8;
                }
                uint code = accumulator & mask;
                accumulator >>= bits;
                have -= bits;
                result[i] = (short)((int)(code << (16 - bits)) - 32768);
            }
            return result;
        }
    }
}
