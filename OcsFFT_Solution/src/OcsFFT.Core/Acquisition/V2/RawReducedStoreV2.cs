using System;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Borrowed synchronous view of synchronized raw pixel buckets.
    /// The producer of this object must not mutate it during chart handoff.</summary>
    public interface IRawDisplayFrameV2
    {
        int Count { get; }
        int[] Channels { get; }
        RawDisplayBucketV2[][] Buckets { get; }
    }

    /// <summary>Reusable, single-owner output of a RawReducedStoreV2 query.</summary>
    public sealed class RawReducedDisplayV2 : IRawDisplayFrameV2
    {
        private readonly int[] _channels;
        private readonly RawDisplayBucketV2[][] _buckets;
        internal int Used;
        public int Count { get { return Used; } }
        public int[] Channels { get { return _channels; } }
        public RawDisplayBucketV2[][] Buckets { get { return _buckets; } }
        public RawReducedDisplayV2(uint mask, int maxPixels)
        {
            if(mask==0 || maxPixels<=0)throw new ArgumentException("Invalid output configuration.");
            int n=0;for(int ch=0;ch<32;ch++)if((mask & (1u<<ch))!=0)n++;
            _channels=new int[n];_buckets=new RawDisplayBucketV2[n][];
            for(int ch=0,j=0;ch<32;ch++)if((mask & (1u<<ch))!=0){_channels[j]=ch;_buckets[j]=new RawDisplayBucketV2[maxPixels];j++;}
        }
    }
    /// <summary>Bounded retained frame-local 64x16 SIMD pyramids, built by a
    /// detached sequential consumer, never by the producer. Each slot owns a
    /// raw copy for exact sub-block edges and one reusable index per channel.
    /// A query takes a private consumer lock while reducing into its output;
    /// it never pins the ingest store, but may delay this reducer and therefore
    /// cause explicitly reported cursor unavailability if it falls behind.
    /// This is not yet a parallel scheduler or a zero-copy store pyramid.</summary>
    public sealed class RawReducedStoreV2 : IRawDetachedConsumerV2
    {
        private sealed class Slot
        {
            public readonly byte[] Payload;
            public readonly RawEnvelopeIndexV2[] Index;
            public FrameV2 Frame;
            public bool Valid;
            public Slot(int bytes,int samples,int channels)
            {
                Payload=new byte[bytes];Index=new RawEnvelopeIndexV2[channels];
                for(int i=0;i<channels;i++)Index[i]=new RawEnvelopeIndexV2(samples);
            }
        }
        private readonly object _gate=new object();
        private readonly Slot[] _slots;
        private readonly int[] _channels;
        private readonly ulong _stream,_rateNum,_rateDen,_epoch;
        private readonly uint _mask;
        private readonly byte _width;
        private readonly int _maxSamples;
        private long _frames,_evictions,_unavailable;
        private bool _hasLatest,_sequenceExhausted;
        private ulong _nextGrid,_nextSequence;
        private FrameV2 _latest;
        public long ReducedFrames { get { return Interlocked.Read(ref _frames); } }
        public long EvictedFrames { get { return Interlocked.Read(ref _evictions); } }
        public long UnavailableGridSamples { get { return Interlocked.Read(ref _unavailable); } }
        public RawReducedStoreV2(FrameSessionDescriptorV2 descriptor,int slots,int segmentBytes,int maxSamplesPerFrame)
        {
            var r=descriptor.Request;
            byte[] check=new byte[FrameNegotiationV2.ResponseSize];
            if(slots<2 || slots>65536 || segmentBytes<=0 || maxSamplesPerFrame<=0 ||
                (ulong)r.MaxFrameBytes>(ulong)segmentBytes+FrameV2.HeaderSize ||
                !FrameNegotiationV2.TryWriteResponse(check,r,descriptor.StreamId,descriptor.FirstSequence,descriptor.FirstSample,descriptor.RateEpoch))
                throw new ArgumentException("Invalid reduced store configuration.");
            _stream=descriptor.StreamId;_rateNum=r.RateNumerator;_rateDen=r.RateDenominator;_epoch=descriptor.RateEpoch;
            _mask=r.ChannelMask;_width=r.BytesPerSample;_maxSamples=maxSamplesPerFrame;
            _nextGrid=descriptor.FirstSample;_nextSequence=descriptor.FirstSequence;
            int channels=0;for(int i=0;i<32;i++)if((_mask & (1u<<i))!=0)channels++;
            _channels=new int[channels];for(int ch=0,j=0;ch<32;ch++)if((_mask&(1u<<ch))!=0)_channels[j++]=ch;
            _slots=new Slot[slots];for(int i=0;i<slots;i++)_slots[i]=new Slot(segmentBytes,maxSamplesPerFrame,channels);
        }
        public void Consume(FrameV2 frame,FrameContinuityResult continuity,ulong unavailableStart,ulong unavailableCount,ReadOnlySpan<byte> payload)
        {
            if(frame.StreamId!=_stream || frame.ChannelMask!=_mask || frame.BytesPerSample!=_width || frame.RateNumerator!=_rateNum ||
                frame.RateDenominator!=_rateDen || frame.RateEpoch!=_epoch || (!frame.IsGap && frame.Count>(uint)_maxSamples) ||
                payload.Length!=(int)frame.PayloadBytes || payload.Length>_slots[0].Payload.Length ||
                unavailableStart>ulong.MaxValue-unavailableCount || unavailableStart+unavailableCount!=frame.FirstSample || unavailableCount>(ulong)long.MaxValue)
                throw new InvalidDataException("Invalid reduced frame.");
            lock(_gate)
            {
                if(_sequenceExhausted || frame.Sequence<_nextSequence || unavailableStart!=_nextGrid)
                    throw new InvalidDataException("Regressing or unaccounted reduced frame.");
                if(_unavailable>long.MaxValue-(long)unavailableCount || _frames==long.MaxValue)throw new OverflowException();
                Slot slot=_slots[(int)(frame.Sequence%(ulong)_slots.Length)];
                if(slot.Valid) { if(_evictions==long.MaxValue)throw new OverflowException(); Interlocked.Increment(ref _evictions); }
                slot.Valid=false;payload.CopyTo(slot.Payload);
                if(!frame.IsGap)
                    for(int ch=0;ch<_channels.Length;ch++)
                        if(slot.Index[ch].Build(frame,new ReadOnlySpan<byte>(slot.Payload,0,payload.Length),_channels[ch])!=RawReduceResultV2.Reduced)
                            throw new InvalidDataException("Reducer failed.");
                slot.Frame=frame;slot.Valid=true;_latest=frame;_hasLatest=true;
                _nextGrid=frame.FirstSample+frame.Count;_sequenceExhausted=frame.Sequence==ulong.MaxValue;
                _nextSequence=_sequenceExhausted ? ulong.MaxValue : frame.Sequence+1;
                Interlocked.Add(ref _unavailable,(long)unavailableCount);Interlocked.Increment(ref _frames);
            }
        }
        public bool TryGetLatest(out FrameV2 frame)
        { lock(_gate) {frame=_latest;return _hasLatest;} }
        /// <summary>Find a bounded recent range in the reduced store. The
        /// returned positions are hints: slots can be evicted before TryBuild,
        /// in which case missing pixels stay gaps. No rate conversion or source
        /// tail witness is inferred.</summary>
        public bool TryGetLatestWindow(ulong maxSamples,out FrameV2 latest,out ulong firstSequence,out ulong first,out ulong end)
        {
            latest=default(FrameV2);firstSequence=first=end=0;
            if(maxSamples==0 || maxSamples>int.MaxValue)return false;
            lock(_gate)
            {
                if(!_hasLatest)return false;
                latest=_latest;end=latest.FirstSample+latest.Count;
                ulong earliest=latest.Sequence>=(ulong)(_slots.Length-1) ? latest.Sequence-(ulong)(_slots.Length-1) : 0;
                bool found=false;
                for(ulong sequence=earliest;;sequence++)
                {
                    Slot slot=_slots[(int)(sequence%(ulong)_slots.Length)];
                    if(slot.Valid && slot.Frame.Sequence==sequence)
                    {firstSequence=sequence;first=slot.Frame.FirstSample;found=true;break;}
                    if(sequence==latest.Sequence)break;
                }
                if(!found || first>=end)return false;
                if(end-first>maxSamples)first=end-maxSamples;
                return true;
            }
        }
        /// <summary>Query a bounded sequence range on one time grid. Missing,
        /// skipped, explicit-gap or evicted data leave missing bucket coverage.
        /// Output.Count is zero on failure. No source-tail completeness is inferred.</summary>
        public bool TryBuild(RawReducedDisplayV2 output,ulong firstSeq,ulong lastSeq,ulong first,ulong end,int pixels)
        {
            if(output==null)throw new ArgumentNullException("output");output.Used=0;
            if(lastSeq<firstSeq || lastSeq-firstSeq>=(ulong)_slots.Length || end<=first || end-first>int.MaxValue || pixels<=0 ||
                output.Channels.Length!=_channels.Length || output.Buckets.Length!=_channels.Length) return false;
            for(int ch=0;ch<_channels.Length;ch++)
                if(output.Channels[ch]!=_channels[ch] || output.Buckets[ch]==null || pixels>output.Buckets[ch].Length)return false;
            int samples=(int)(end-first);pixels=Math.Min(pixels,samples);
            lock(_gate)
            {
                for(int ch=0;ch<_channels.Length;ch++)for(int i=0;i<pixels;i++)
                    output.Buckets[ch][i]=new RawDisplayBucketV2 {First=first+(ulong)((long)samples*i/pixels),End=first+(ulong)((long)samples*(i+1)/pixels)};
                ulong prevEnd=0;bool havePrev=false;
                for(ulong seq=firstSeq;;seq++)
                {
                    Slot slot=_slots[(int)(seq%(ulong)_slots.Length)];
                    if(slot.Valid && slot.Frame.Sequence==seq)
                    {
                        FrameV2 f=slot.Frame;ulong frameEnd=f.FirstSample+f.Count;
                        if(havePrev && f.FirstSample<prevEnd)return false;
                        havePrev=true;prevEnd=frameEnd;
                        ulong lo=Math.Max(first,f.FirstSample),hi=Math.Min(end,frameEnd);
                        if(!f.IsGap && hi>lo)
                        {
                            int initial=(int)((((long)(lo-first)+1)*pixels-1)/samples);
                            var payload=new ReadOnlySpan<byte>(slot.Payload,0,(int)f.PayloadBytes);
                            for(int ch=0;ch<_channels.Length;ch++)for(int p=initial;p<pixels;p++)
                            {
                                var b=output.Buckets[ch][p];if(b.First>=hi)break;
                                ulong a=Math.Max(lo,b.First),z=Math.Min(hi,b.End);if(z<=a)continue;
                                RawBlockStatsV2 s;if(!slot.Index[ch].TryQuery(f,payload,a,z,out s))return false;
                                if(b.Count==0){b.Min=s.Min;b.Max=s.Max;}else{if(s.Min<b.Min)b.Min=s.Min;if(s.Max>b.Max)b.Max=s.Max;}
                                b.Count=checked(b.Count+s.Count);b.Sum=checked(b.Sum+s.Sum);b.SumSquares=checked(b.SumSquares+s.SumSquares);
                                if((ulong)b.Count>b.End-b.First)return false;output.Buckets[ch][p]=b;
                            }
                        }
                    }
                    if(seq==lastSeq)break;
                }
                output.Used=pixels;return true;
            }
        }
    }
}
