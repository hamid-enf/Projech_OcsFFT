// =====================================================================
// ENF OcsFFT — Transport / WireProtocol.cs
// ---------------------------------------------------------------------------
// Epoch 2.3 (R114): the ACQUISITION WIRE PROTOCOL v0 — how sample chunks
// ride FrameCodec frames (D5: FrameCodec is THE device link protocol; the
// STM32H7 firmware implements the far end of exactly this).
//
//   frame type 0x20  ANALOG_CHUNK
//   payload   [0]      u8   channel index (0..255; the capability list order)
//             [1..4]   u32  LE first sample index (global, per channel)
//             [5]      u8   sample count N (1..31)
//             [6..]    N x  f64 LE samples
//   payload size 6 + 8N <= 254 <= FrameCodec.MaxPayload (255)
//
// The far end (WireSource here, the H7 firmware in 2.6) fragments its
// stream into these chunks; the near end (WireDevice) reassembles and
// DETECTS GAPS by first-sample-index accounting — a dropped or corrupted
// frame is never silent: GapCount/GapSamples say exactly what was lost.
// v0 carries final engineering f64 values; raw ADC + sensor-profile
// conversion is a 2.6 extension (new frame type, additive).
// Goldens in WireSelfTest were derived in a Python mirror of the EXACT
// byte layout (payload and CRC) before this file was written.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Transport
{
    public static class WireProtocol
    {
        public const byte FrameTypeAnalogChunk = 0x20;
        public const int AnalogHeaderBytes = 6;         // ch(1) + first(4) + count(1)
        public const int MaxSamplesPerFrame = 31;       // 6 + 8*31 = 254 <= 255

        /// <summary>Encode one analog-chunk payload.</summary>
        public static byte[] EncodeAnalogChunk(int channelIndex, long firstSampleIndex,
            double[] samples, int offset, int count)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (offset < 0 || count < 1 || offset + count > samples.Length)
            {
                throw new ArgumentException("Need a sample range with at least one sample.");
            }
            if (count > MaxSamplesPerFrame)
            {
                throw new ArgumentException("At most " + MaxSamplesPerFrame
                    + " samples fit one wire frame (got " + count.ToString(CultureInfo.InvariantCulture) + ").");
            }
            if (channelIndex < 0 || channelIndex > 255)
            {
                throw new ArgumentException("Channel index must be 0..255 (got "
                    + channelIndex.ToString(CultureInfo.InvariantCulture) + ").");
            }
            if (firstSampleIndex < 0 || firstSampleIndex > uint.MaxValue)
            {
                throw new ArgumentException("First sample index must fit u32 (got "
                    + firstSampleIndex.ToString(CultureInfo.InvariantCulture) + ").");
            }
            var payload = new byte[AnalogHeaderBytes + 8 * count];
            payload[0] = (byte)channelIndex;
            payload[1] = (byte)(firstSampleIndex & 0xFF);
            payload[2] = (byte)((firstSampleIndex >> 8) & 0xFF);
            payload[3] = (byte)((firstSampleIndex >> 16) & 0xFF);
            payload[4] = (byte)((firstSampleIndex >> 24) & 0xFF);
            payload[5] = (byte)count;
            Buffer.BlockCopy(samples, offset * 8, payload, AnalogHeaderBytes, count * 8);
            return payload;
        }

        /// <summary>Decode an analog-chunk payload. False (with honest outs)
        /// when the payload is not a well-formed chunk.</summary>
        public static bool TryDecodeAnalogChunk(byte[] payload, out int channelIndex,
            out long firstSampleIndex, out double[] samples)
        {
            channelIndex = -1;
            firstSampleIndex = -1;
            samples = null;
            if (payload == null || payload.Length < AnalogHeaderBytes + 8) return false;
            int count = payload[5];
            if (count < 1 || AnalogHeaderBytes + 8 * count != payload.Length) return false;
            channelIndex = payload[0];
            firstSampleIndex = (long)payload[1]
                | ((long)payload[2] << 8)
                | ((long)payload[3] << 16)
                | ((long)payload[4] << 24);
            samples = new double[count];
            Buffer.BlockCopy(payload, AnalogHeaderBytes, samples, 0, count * 8);
            return true;
        }
    }
}
