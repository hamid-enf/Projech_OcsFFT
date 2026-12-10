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
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            var result = new short[count];
            DecodeSegmentInto(bits, count, payload, offset, length, result, 0);
            return result;
        }

        internal static void DecodeSegmentInto(int bits, int count, byte[] payload, int offset, int length,
            short[] destination, int destinationOffset)
        {
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
                throw new ArgumentOutOfRangeException("bits");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (payload == null) throw new ArgumentNullException("payload");
            if (destination == null) throw new ArgumentNullException("destination");
            if (offset < 0 || length < 0 || offset > payload.Length - length)
                throw new ArgumentOutOfRangeException("offset");
            if (destinationOffset < 0 || count > destination.Length - destinationOffset)
                throw new ArgumentOutOfRangeException("destinationOffset");
            long bitLength = (long)bits * count;
            long byteLength = (bitLength + 7) / 8;
            if (byteLength != length) throw new FormatException("count/length mismatch");
            int used = (int)(bitLength % 8);
            if (used != 0 && (payload[offset + length - 1] >> used) != 0)
                throw new FormatException("nonzero tail padding");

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
                destination[destinationOffset + i] = (short)((int)(code << (16 - bits)) - 32768);
            }
        }

        /// <summary>R287: the ENCODE half, which did not exist.
        ///
        /// The firmware has carried packed RAW since P3 — <see cref="DecodeSegmentInto"/>
        /// has read it from day one — but nothing in this solution could WRITE
        /// it. The simulated board therefore had no way to produce the 10, 12
        /// and 14 bit widths it is supposed to stand in for, and it refused
        /// them explicitly ("8 or 16"). That refusal is the reason his order
        /// "8, 10, 12, 14 or 16 bits" could not be honoured: the half of the
        /// codec that matters to the device side was missing, not the wiring.
        ///
        /// The bytes are produced by the exact inverse of the decode above, and
        /// the framing law is enforced HERE rather than trusted from the caller:
        ///
        ///   - codes are packed LSB-first into a bit accumulator;
        ///   - only the low `bits` of each code travel (the decoder sign-extends
        ///     by shifting << (16-bits), so upper bits can never be recovered);
        ///   - the tail is padded to a byte boundary with ZEROS, because
        ///     <see cref="DecodeSegmentInto"/> throws on nonzero tail padding and
        ///     a simulator that emits what its own parser rejects is worthless;
        ///   - the width is validated against the same set the decoder accepts.
        ///
        /// The round trip is asserted in the self-test for every legal width, so
        /// "packed RAW works at 12 bits" is a measurement, not a claim.
        /// </summary>
        internal static int EncodedLength(int bits, int count)
        {
            ValidateBits(bits);
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            return (int)(((long)bits * count + 7) / 8);
        }

        internal static byte[] Encode(int bits, short[] codes, int count)
        {
            if (codes == null) throw new ArgumentNullException("codes");
            if (count < 0 || count > codes.Length)
                throw new ArgumentOutOfRangeException("count");
            var payload = new byte[EncodedLength(bits, count)];
            EncodeInto(bits, codes, 0, count, payload, 0);
            return payload;
        }

        internal static void EncodeInto(int bits, short[] codes, int codesOffset, int count,
            byte[] destination, int destinationOffset)
        {
            ValidateBits(bits);
            if (codes == null) throw new ArgumentNullException("codes");
            if (destination == null) throw new ArgumentNullException("destination");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (codesOffset < 0 || count > codes.Length - codesOffset)
                throw new ArgumentOutOfRangeException("codesOffset");
            int byteLength = EncodedLength(bits, count);
            if (destinationOffset < 0 || byteLength > destination.Length - destinationOffset)
                throw new ArgumentOutOfRangeException("destinationOffset");

            uint mask = (1u << bits) - 1u;
            uint accumulator = 0;
            int have = 0, pos = destinationOffset;
            for (int i = 0; i < count; i++)
            {
                // The decode sign-extends `code << (16 - bits)`, so the inverse
                // is the offset-binary shift: a signed sample of `bits` maps to
                // a code by adding the half scale, which is exactly what the
                // decoder subtracts. Doing it here keeps the encoder's output
                // independent of how the signal model chose to represent values.
                int signed = codes[codesOffset + i];
                uint code = (uint)((signed + 32768) >> (16 - bits));
                code &= mask;
                accumulator |= code << have;
                have += bits;
                while (have >= 8)
                {
                    destination[pos++] = (byte)(accumulator & 0xFF);
                    accumulator >>= 8;
                    have -= 8;
                }
            }
            // The tail: the decoder REJECTS nonzero padding, so this is not
            // cosmetic -- it is the half of the contract that keeps the round
            // trip exact at 10 and 14 bits, where the total is not byte-aligned.
            if (have > 0) destination[pos] = (byte)(accumulator & 0xFF);
        }

        private static void ValidateBits(int bits)
        {
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
                throw new ArgumentOutOfRangeException("bits");
        }
    }
}
