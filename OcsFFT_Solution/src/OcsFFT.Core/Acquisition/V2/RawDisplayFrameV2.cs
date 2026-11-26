using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public struct RawDisplayBucketV2
    {
        public ulong First, End;
        public int Count;
        public short Min,Max;
        public long Sum;
        public ulong SumSquares;
        public bool HasData { get { return Count!=0; } }
        public bool HasGap { get { return (ulong)Count<End-First; } }
    }
    /// <summary>Build a synchronized raw-pixel envelope across retained frames.
    /// Uses a private reusable frame copy: the native store is pinned only for
    /// the block copy, not for index building or pixel work. All channels use
    /// identical G boundaries. Holes and unavailable slots are conservatively
    /// blanked/marked, never interpolated or misclassified. One owner thread;
    /// arrays are reused on next build. This does not imply a producer witness,
    /// a persistent parallel reducer, or a tested render-frame time budget.</summary>
    public sealed class RawDisplayFrameV2 : IRawSegmentVisitorV2, IRawDisplayFrameV2
    {
        private readonly RawSegmentStoreV2 _store;
        private readonly byte[] _scratch;
        private readonly RawEnvelopeIndexV2 _index;
        private readonly int[] _channels;
        private readonly RawDisplayBucketV2[][] _buckets;
        private readonly uint _mask;
        private readonly byte _width;
        private FrameV2 _captured;
        private int _capturedLength;
        private int _count;
        private bool _capturing;
        public int Count { get { return _count; } }
        public int[] Channels { get { return _channels; } }
        public RawDisplayBucketV2[][] Buckets { get { return _buckets; } }
        public RawDisplayFrameV2(RawSegmentStoreV2 store, uint mask, byte width, int maxSamplesPerFrame, int maxPixels)
        {
            if(store==null) throw new ArgumentNullException("store");
            if(mask==0 || (width!=1 && width!=2) || maxSamplesPerFrame<=0 || maxPixels<=0) throw new ArgumentException("Invalid display configuration.");
            _store=store; _mask=mask; _width=width; _scratch=new byte[store.SegmentCapacityBytes]; _index=new RawEnvelopeIndexV2(maxSamplesPerFrame);
            int n=0; for(int i=0;i<32;i++) if((mask & (1u<<i))!=0)n++;
            _channels=new int[n]; _buckets=new RawDisplayBucketV2[n][]; int j=0;
            for(int i=0;i<32;i++) if((mask & (1u<<i))!=0) { _channels[j]=i;_buckets[j]=new RawDisplayBucketV2[maxPixels];j++; }
        }
        /// <summary>firstSeq..lastSeq must span the requested grid. A missing or
        /// busy sequence is rendered as unavailable, not guessed. Each bucket's
        /// Count and range expose partial/missing data. Fixed-rate windows only:
        /// frames of a different rate/epoch fail, requiring a separate view.</summary>
        public bool Build(ulong firstSeq, ulong lastSeq, ulong first, ulong end, int pixels,
            ulong streamId, ulong rateNum, ulong rateDen, ulong epoch)
        {
            _count=0;
            if(_capturing) throw new InvalidOperationException("Recursive display build.");
            if(lastSeq<firstSeq || lastSeq-firstSeq>=(ulong)_store.SegmentCount || first>=end || end-first>int.MaxValue ||
                pixels<=0 || pixels>_buckets[0].Length || streamId==0 || rateNum==0 || rateDen==0) return false;
            int samples=(int)(end-first); pixels=Math.Min(pixels,samples);
            for(int ch=0;ch<_channels.Length;ch++) for(int i=0;i<pixels;i++)
                _buckets[ch][i]=new RawDisplayBucketV2 {First=first+(ulong)((long)samples*i/pixels),End=first+(ulong)((long)samples*(i+1)/pixels)};
            ulong previousEnd=0; bool havePrevious=false;
            for(ulong sequence=firstSeq;;sequence++)
            {
                _capturing=true; SegmentReadResult read;
                try { read=_store.TryVisit(sequence,this); } finally { _capturing=false; }
                if(read==SegmentReadResult.Disposed) return false;
                if(read==SegmentReadResult.Read)
                {
                    FrameV2 f=_captured;
                    if(f.StreamId!=streamId || f.ChannelMask!=_mask || f.BytesPerSample!=_width ||
                        f.RateNumerator!=rateNum || f.RateDenominator!=rateDen || f.RateEpoch!=epoch ||
                        (havePrevious && f.FirstSample<previousEnd)) return false;
                    previousEnd=f.FirstSample+f.Count; havePrevious=true;
                    ulong lo=Math.Max(first,f.FirstSample), hi=Math.Min(end,previousEnd);
                    if(!f.IsGap && hi>lo)
                    {
                        int initial=(int)((((long)(lo-first)+1)*pixels-1)/samples);
                        for(int ch=0;ch<_channels.Length;ch++)
                        {
                            var payload=new ReadOnlySpan<byte>(_scratch,0,_capturedLength);
                            if(_index.Build(f,payload,_channels[ch])!=RawReduceResultV2.Reduced) return false;
                            for(int p=initial;p<pixels;p++)
                            {
                                RawDisplayBucketV2 b=_buckets[ch][p]; if(b.First>=hi) break;
                                ulong a=Math.Max(lo,b.First),z=Math.Min(hi,b.End); if(z<=a) continue;
                                RawBlockStatsV2 s; if(!_index.TryQuery(f,payload,a,z,out s)) return false;
                                if(b.Count==0) { b.Min=s.Min;b.Max=s.Max; }
                                else { if(s.Min<b.Min)b.Min=s.Min; if(s.Max>b.Max)b.Max=s.Max; }
                                b.Count=checked(b.Count+s.Count); b.Sum=checked(b.Sum+s.Sum); b.SumSquares=checked(b.SumSquares+s.SumSquares);
                                if((ulong)b.Count>b.End-b.First) return false;
                                _buckets[ch][p]=b;
                            }
                        }
                    }
                }
                if(sequence==lastSeq) break;
            }
            _count=pixels; return true;
        }
        void IRawSegmentVisitorV2.Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> payload)
        {
            if(!_capturing) throw new InvalidOperationException("Unexpected segment visit.");
            payload.CopyTo(_scratch); _captured=frame; _capturedLength=payload.Length;
        }
    }
}
