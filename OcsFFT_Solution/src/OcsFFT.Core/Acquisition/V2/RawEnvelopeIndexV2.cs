using System;
using System.Runtime.InteropServices;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>
    /// Reusable frame-local radix-16 raw aggregate index for a single channel.
    /// Build and query under the same segment pin. The caller must pass the
    /// identical payload to each query; the index does not own/pin the memory.
    /// Single-owner, not a multi-segment retention index or display scheduler.
    /// All output and index arrays are allocated once by the caller/constructor.
    /// Query returns exact raw statistics for [first, end) within the frame.
    /// </summary>
    public sealed class RawEnvelopeIndexV2
    {
        private readonly RawBlockStatsV2[][] _levels;
        private readonly int[] _levelCounts;
        private readonly long[] _coverage;
        private readonly int _capacity;
        private FrameV2 _frame;
        private int _channel;
        private bool _valid;

        public RawEnvelopeIndexV2(int maxSamplesPerFrame)
        {
            if (maxSamplesPerFrame <= 0) throw new ArgumentOutOfRangeException("maxSamplesPerFrame");
            _capacity=maxSamplesPerFrame;
            int levels=1, n=((maxSamplesPerFrame-1)/64)+1;
            for (int c=n;c>1;c=(c+15)/16) levels++;
            _levels=new RawBlockStatsV2[levels][]; _levelCounts=new int[levels]; _coverage=new long[levels];
            long coverage=64;
            for(int i=0;i<levels;i++)
            {
                _levels[i]=new RawBlockStatsV2[n]; _coverage[i]=coverage;
                n=(n+15)/16; coverage*=16;
            }
        }
        private static RawBlockStatsV2 Join(RawBlockStatsV2 a, RawBlockStatsV2 b)
        {
            if(a.Count==0) return b;
            if(b.Count==0) return a;
            a.Count=checked(a.Count+b.Count);
            if(b.Min<a.Min)a.Min=b.Min; if(b.Max>a.Max)a.Max=b.Max;
            a.Sum=checked(a.Sum+b.Sum); a.SumSquares=checked(a.SumSquares+b.SumSquares);
            return a;
        }
        public RawReduceResultV2 Build(FrameV2 frame, ReadOnlySpan<byte> payload, int channel, bool forceScalar=false)
        {
            _valid=false;
            if(frame.Count > (uint)_capacity) return RawReduceResultV2.InsufficientOutput;
            int count;
            var result=RawBlockReducerV2.Reduce(frame,payload,channel,_levels[0],out count,forceScalar);
            if(result!=RawReduceResultV2.Reduced) return result;
            _levelCounts[0]=count;
            for(int lv=1;lv<_levels.Length;lv++)
            {
                int childCount=_levelCounts[lv-1];
                int parentCount=(childCount+15)/16;
                for(int p=0;p<parentCount;p++)
                {
                    RawBlockStatsV2 aggregate=default(RawBlockStatsV2);
                    int first=p*16, limit=Math.Min(first+16,childCount);
                    for(int i=first;i<limit;i++) aggregate=Join(aggregate,_levels[lv-1][i]);
                    _levels[lv][p]=aggregate;
                }
                _levelCounts[lv]=parentCount;
            }
            _frame=frame; _channel=channel; _valid=true;
            return RawReduceResultV2.Reduced;
        }

        /// <summary>Caller supplies the exact immutable payload used at Build.
        /// A query never invents values across a frame or a gap.</summary>
        public bool TryQuery(FrameV2 frame, ReadOnlySpan<byte> payload, ulong first, ulong end, out RawBlockStatsV2 result)
        {
            result=default(RawBlockStatsV2);
            if(!_valid || frame.StreamId!=_frame.StreamId || frame.Sequence!=_frame.Sequence ||
                frame.FirstSample!=_frame.FirstSample || frame.Count!=_frame.Count || frame.ChannelMask!=_frame.ChannelMask ||
                frame.BytesPerSample!=_frame.BytesPerSample || frame.IsGap || payload.Length!=(int)frame.PayloadBytes ||
                first < frame.FirstSample || end <= first || end > frame.FirstSample + frame.Count) return false;
            int channelIndex=0; uint lower=_channel==0 ? 0u : frame.ChannelMask & ((1u<<_channel)-1u);
            while(lower!=0) { lower&=lower-1; channelIndex++; }
            int frameSamples=checked((int)frame.Count), planeBytes=checked(frameSamples*frame.BytesPerSample);
            ReadOnlySpan<byte> plane=payload.Slice(checked(channelIndex*planeBytes),planeBytes);
            ReadOnlySpan<sbyte> i8=frame.BytesPerSample==1 ? MemoryMarshal.Cast<byte,sbyte>(plane) : default(ReadOnlySpan<sbyte>);
            ReadOnlySpan<short> i16=frame.BytesPerSample==2 ? MemoryMarshal.Cast<byte,short>(plane) : default(ReadOnlySpan<short>);
            int offset=checked((int)(first-frame.FirstSample)), limit=checked((int)(end-frame.FirstSample));
            RawBlockStatsV2 aggregate=default(RawBlockStatsV2);
            while(offset<limit)
            {
                bool used=false;
                for(int lv=_levels.Length-1;lv>=0;lv--)
                {
                    long cover=_coverage[lv];
                    if(offset % cover != 0) continue;
                    int slot=(int)(offset/cover);
                    if(slot>=_levelCounts[lv]) continue;
                    RawBlockStatsV2 block=_levels[lv][slot];
                    if(block.Count<=0 || block.Count>limit-offset) continue;
                    aggregate=Join(aggregate,block); offset+=block.Count; used=true; break;
                }
                if(used) continue;
                int n=Math.Min(64-(offset%64),limit-offset);
                RawBlockStatsV2 edge=new RawBlockStatsV2 { FirstSample=frame.FirstSample+(uint)offset,
                    Count=n, Min=short.MaxValue, Max=short.MinValue };
                for(int i=0;i<n;i++)
                {
                    short value=frame.BytesPerSample==1 ? i8[offset+i] : i16[offset+i];
                    if(value<edge.Min)edge.Min=value; if(value>edge.Max)edge.Max=value;
                    edge.Sum+=value; edge.SumSquares+=(ulong)((long)value*value);
                }
                aggregate=Join(aggregate,edge); offset+=n;
            }
            result=aggregate;
            return true;
        }
    }
}
