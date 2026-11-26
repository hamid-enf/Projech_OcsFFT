using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>
    /// Experimental ENF2 framing, not the legacy ENFS protocol. All integers
    /// are little-endian. A frame contains one common grid and planar signed
    /// raw codes only. See docs/FRAME_V2_CONTRACT.md before implementing a peer.
    /// Validation is allocation-free and never infers G from timestamps.
    /// </summary>
    public readonly struct FrameV2
    {
        public const int HeaderSize = 72;
        public const byte Version = 2;
        public const byte GapFlag = 1;
        public readonly byte Flags, BytesPerSample;
        public readonly ulong StreamId, Sequence, FirstSample, RateNumerator, RateDenominator, RateEpoch;
        public readonly uint Count, ChannelMask, PayloadBytes;
        public bool IsGap { get { return Flags == GapFlag; } }
        public int FrameBytes { get { return HeaderSize + (int)PayloadBytes; } }

        private FrameV2(byte flags, byte sampleBytes, ulong stream, ulong sequence, ulong first,
            uint count, uint channels, ulong num, ulong den, ulong epoch, uint payload)
        {
            Flags = flags; BytesPerSample = sampleBytes; StreamId = stream; Sequence = sequence;
            FirstSample = first; Count = count; ChannelMask = channels; RateNumerator = num;
            RateDenominator = den; RateEpoch = epoch; PayloadBytes = payload;
        }

        private static int PopCount(uint x)
        {
            x -= (x >> 1) & 0x55555555u;
            x = (x & 0x33333333u) + ((x >> 2) & 0x33333333u);
            return (int)((((x + (x >> 4)) & 0x0f0f0f0fu) * 0x01010101u) >> 24);
        }

        /// <summary>Validate just the fixed header, before allocating/reading a payload.
        /// A caller must then read exactly FrameBytes and use TryParseFrame.</summary>
        public static bool TryReadHeader(ReadOnlySpan<byte> data, int maxFrameBytes, out FrameV2 frame)
        {
            frame = default(FrameV2);
            if (data.Length < HeaderSize || maxFrameBytes < HeaderSize ||
                data[0] != (byte)'E' || data[1] != (byte)'N' || data[2] != (byte)'F' || data[3] != (byte)'2' ||
                data[4] != Version || data[7] != HeaderSize) return false;
            byte flags = data[5], bytes = data[6];
            if ((flags != 0 && flags != GapFlag) || (bytes != 1 && bytes != 2)) return false;
            ulong stream = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(8, 8));
            ulong seq = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(16, 8));
            ulong first = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(24, 8));
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(32, 4));
            uint mask = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(36, 4));
            ulong num = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(40, 8));
            ulong den = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(48, 8));
            ulong epoch = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(56, 8));
            uint payload = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(64, 4));
            if (BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(68, 4)) != 0 ||
                stream == 0 || count == 0 || mask == 0 || num == 0 || den == 0 ||
                first > ulong.MaxValue - count) return false;
            ulong expected = flags == GapFlag ? 0UL : (ulong)count * (uint)PopCount(mask) * bytes;
            if (expected != payload || payload > (uint)(maxFrameBytes - HeaderSize)) return false;
            frame = new FrameV2(flags, bytes, stream, seq, first, count, mask, num, den, epoch, payload);
            return true;
        }

        /// <summary>Validate a complete frame, requiring exactly one frame per buffer.</summary>
        public static bool TryParseFrame(ReadOnlyMemory<byte> data, int maxFrameBytes,
            out FrameV2 frame, out ReadOnlyMemory<byte> payload)
        {
            payload = default(ReadOnlyMemory<byte>);
            if (!TryReadHeader(data.Span, maxFrameBytes, out frame) || data.Length != frame.FrameBytes)
            { frame = default(FrameV2); return false; }
            payload = data.Slice(HeaderSize, (int)frame.PayloadBytes);
            return true;
        }

        /// <summary>Write the exact validated wire header to caller-owned memory.
        /// The default (uninitialized) value is rejected.</summary>
        public bool TryWriteHeader(Span<byte> target)
        {
            if(target.Length < HeaderSize || StreamId == 0 || Count == 0 || ChannelMask == 0 ||
                RateNumerator == 0 || RateDenominator == 0 || (BytesPerSample != 1 && BytesPerSample != 2)) return false;
            target[0]=(byte)'E'; target[1]=(byte)'N'; target[2]=(byte)'F'; target[3]=(byte)'2';
            target[4]=Version; target[5]=Flags; target[6]=BytesPerSample; target[7]=HeaderSize;
            BinaryPrimitives.WriteUInt64LittleEndian(target.Slice(8,8),StreamId);
            BinaryPrimitives.WriteUInt64LittleEndian(target.Slice(16,8),Sequence);
            BinaryPrimitives.WriteUInt64LittleEndian(target.Slice(24,8),FirstSample);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(32,4),Count);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(36,4),ChannelMask);
            BinaryPrimitives.WriteUInt64LittleEndian(target.Slice(40,8),RateNumerator);
            BinaryPrimitives.WriteUInt64LittleEndian(target.Slice(48,8),RateDenominator);
            BinaryPrimitives.WriteUInt64LittleEndian(target.Slice(56,8),RateEpoch);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(64,4),PayloadBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(68,4),0);
            return true;
        }

        /// <summary>Plane order is ascending channel-mask bit. The returned slice
        /// borrows the frame buffer and must not outlive its owner.</summary>
        public bool TryGetPlane(ReadOnlyMemory<byte> payload, int channel, out ReadOnlyMemory<byte> plane)
        {
            plane = default(ReadOnlyMemory<byte>);
            if (IsGap || channel < 0 || channel >= 32 || (ChannelMask & (1u << channel)) == 0 ||
                payload.Length != (int)PayloadBytes) return false;
            uint lowerMask = channel == 0 ? 0u : ChannelMask & ((1u << channel) - 1u);
            int planeBytes = checked((int)((ulong)Count * BytesPerSample));
            plane = payload.Slice(checked(PopCount(lowerMask) * planeBytes), planeBytes);
            return true;
        }
    }
}
