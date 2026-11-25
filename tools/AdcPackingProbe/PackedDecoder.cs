using System;

// EXPERIMENTAL REFERENCE ONLY — not wired into EnfStreamParser.
// Each input is one independent packet/chunk with an explicit sample count.
internal static class PackedDecoder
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
        // Deliberately bit-by-bit: independent of the firmware-side accumulator.
        for (int i = 0; i < count; i++)
        {
            uint code = 0;
            long first = (long)i * bits;
            for (int k = 0; k < bits; k++)
            {
                long p = first + k;
                uint bit = (uint)((payload[(int)(p / 8)] >> (int)(p % 8)) & 1);
                code |= bit << k;
            }
            // The proposal sends unsigned ADC codes. Restore the product's
            // signed 16-bit normalized grid without rounding or truncation.
            result[i] = (short)((int)(code << (16 - bits)) - 32768);
        }
        return result;
    }
}
