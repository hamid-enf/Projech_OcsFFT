using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Experimental RAW ADC codec only. No stream format is enabled
    /// by this helper; version/capability negotiation, per-chunk count and
    /// the actual parser/session accounting remain separate work. Legacy
    /// signed I8/I16 and all aggregate modes are unchanged.</summary>
    internal static class EnfPackedAdc
    {
        internal static short[] Decode(int bits, int count, byte[] payload)
        {
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
                throw new ArgumentOutOfRangeException("bits");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (payload == null) throw new ArgumentNullException("payload");
            long bitLength = (long)bits * count;
            long byteLength = (bitLength + 7) / 8;
            if (byteLength != payload.Length) throw new FormatException("count/length mismatch");
            int used = (int)(bitLength % 8);
            if (used != 0 && (payload[payload.Length - 1] >> used) != 0)
                throw new FormatException("nonzero tail padding");

            var result = new short[count];
            uint accumulator = 0, mask = (1u << bits) - 1u;
            int have = 0, pos = 0;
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
