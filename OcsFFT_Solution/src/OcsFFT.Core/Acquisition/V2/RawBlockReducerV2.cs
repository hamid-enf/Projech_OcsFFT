using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Enf.OcsFFT.Core.Acquisition;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public struct RawBlockStatsV2
    {
        public ulong FirstSample;
        public int Count;
        public short Min, Max;
        public long Sum;
        public ulong SumSquares;
    }
    public enum RawReduceResultV2 { Reduced, Gap, InvalidInput, InsufficientOutput, UnsupportedEndianness }

    /// <summary>
    /// Raw integer, frame-local blocks of up to 64 samples. Full blocks reuse
    /// the existing AVX2/bit-exact scalar kernels; partial tails are scalar.
    /// Caller owns output storage. This is a reducer primitive, not a complete
    /// multilevel pyramid, scheduler, cursor or display; per-frame blocks are
    /// not globally aligned when frame boundaries are not multiples of 64.
    /// AVX2 is the ceiling on the target i7-6820HQ (no AVX-512); the scalar
    /// path is bit-exact for verification. Hot loops are AggressiveOptimization
    /// and TieredPGO-disabled at startup for steady-state throughput.
    /// </summary>
    public static class RawBlockReducerV2
    {
        public const int BlockSize = 64;
        /// <summary>True when the AVX2 64-sample kernels will be used on this CPU.</summary>
        public static bool IsAvx2Accelerated { get { return Avx2.IsSupported && Sse41.IsSupported; } }
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static RawReduceResultV2 Reduce(FrameV2 frame, ReadOnlySpan<byte> payload,
            int channel, Span<RawBlockStatsV2> output, out int written, bool forceScalar = false)
        {
            written = 0;
            if (frame.StreamId == 0 || frame.Count == 0 || channel < 0 || channel >= 32 ||
                (frame.ChannelMask & (1u << channel)) == 0 || payload.Length != (int)frame.PayloadBytes)
                return RawReduceResultV2.InvalidInput;
            if (frame.IsGap) return RawReduceResultV2.Gap;
            if (frame.BytesPerSample == 2 && !BitConverter.IsLittleEndian) return RawReduceResultV2.UnsupportedEndianness;
            int count = checked((int)frame.Count);
            int blocks = ((count - 1) / BlockSize) + 1;
            if (output.Length < blocks) return RawReduceResultV2.InsufficientOutput;
            uint lower = channel == 0 ? 0u : frame.ChannelMask & ((1u << channel)-1u);
            int planeIndex = 0;
            while (lower != 0) { lower &= lower-1; planeIndex++; }
            int byteCount = checked(count * frame.BytesPerSample);
            ReadOnlySpan<byte> plane = payload.Slice(checked(planeIndex * byteCount), byteCount);
            bool simd8 = !forceScalar && Avx2.IsSupported && Sse41.IsSupported;
            bool simd16 = !forceScalar && Avx2.IsSupported;
            ReadOnlySpan<sbyte> i8 = frame.BytesPerSample == 1 ? MemoryMarshal.Cast<byte, sbyte>(plane) : default(ReadOnlySpan<sbyte>);
            ReadOnlySpan<short> i16 = frame.BytesPerSample == 2 ? MemoryMarshal.Cast<byte, short>(plane) : default(ReadOnlySpan<short>);
            for (int block=0; block<blocks; block++)
            {
                int offset = block * BlockSize, n = Math.Min(BlockSize, count-offset);
                short min=short.MaxValue, max=short.MinValue; long sum=0; ulong squares=0;
                if (n == BlockSize)
                {
                    if (frame.BytesPerSample == 1)
                    {
                        if (simd8) SimdEnvelopePyramid.FoldBlock64Int8Avx2(i8.Slice(offset,64),out min,out max,out sum,out squares);
                        else SimdEnvelopePyramid.FoldBlock64Int8Scalar(i8.Slice(offset,64),out min,out max,out sum,out squares);
                    }
                    else
                    {
                        if (simd16) SimdEnvelopePyramid.FoldBlock64Int16Avx2(i16.Slice(offset,64),out min,out max,out sum,out squares);
                        else SimdEnvelopePyramid.FoldBlock64Int16Scalar(i16.Slice(offset,64),out min,out max,out sum,out squares);
                    }
                }
                else
                {
                    for(int i=0;i<n;i++)
                    {
                        short value = frame.BytesPerSample == 1 ? i8[offset+i] : i16[offset+i];
                        if (value<min) min=value; if (value>max) max=value;
                        sum+=value; squares+=(ulong)((long)value*value);
                    }
                }
                output[block] = new RawBlockStatsV2 { FirstSample=frame.FirstSample+(uint)offset,
                    Count=n, Min=min, Max=max, Sum=sum, SumSquares=squares };
            }
            written=blocks;
            return RawReduceResultV2.Reduced;
        }
        /// <summary>Batch all channels of one frame into preallocated per-channel block arrays.
        /// Returns false on invalid input; caller owns output. Scalar and AVX2 remain bit-exact;
        /// the method is AggressiveOptimization and avoids per-sample allocations.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static bool TryReduceAll(FrameV2 frame, ReadOnlySpan<byte> payload, RawBlockStatsV2[][] perChannelBlocks, Span<int> writtenPerChannel, bool forceScalar = false)
        {
            if (perChannelBlocks == null || writtenPerChannel.Length == 0) return false;
            int chCount = 0; for (int c = 0; c < 32; c++) if ((frame.ChannelMask & (1u << c)) != 0) chCount++;
            if (perChannelBlocks.Length < chCount || writtenPerChannel.Length < chCount) return false;
            int idx = 0;
            for (int ch = 0; ch < 32; ch++) if ((frame.ChannelMask & (1u << ch)) != 0)
            {
                var dst = perChannelBlocks[idx];
                if (dst == null) return false;
                Span<RawBlockStatsV2> span = dst;
                int written;
                if (Reduce(frame, payload, ch, span, out written, forceScalar) != RawReduceResultV2.Reduced) return false;
                writtenPerChannel[idx] = written;
                idx++;
            }
            return true;
        }
    }
}
