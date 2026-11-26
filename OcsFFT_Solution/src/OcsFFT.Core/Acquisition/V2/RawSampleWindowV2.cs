using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Preallocated short raw window for FFT/trigger/XY consumers.
    /// Each plane remains signed int8 or little-endian int16; conversion is
    /// deferred to the consumer. A single thread owns this object. TryRead
    /// fails closed on a hole, gap, relevant eviction, busy slot or changed epoch, and
    /// invalidates the output: no zeros or guessed samples are introduced.
    /// A sequence range may include retained frames preceding the requested G.
    /// Each native pin covers block copies only, not downstream processing.</summary>
    public sealed class RawSampleWindowV2 : IRawSegmentVisitorV2
    {
        private readonly RawSegmentStoreV2 _store;
        private readonly FrameSessionDescriptorV2 _descriptor;
        private readonly byte[] _buffer;
        private readonly int[] _channels;
        private readonly byte _width;
        private ulong _next,_end,_expectedSeq,_previousEnd;
        private int _planeBytes,_count;
        private bool _active,_valid,_hasPrevious;
        public int Count { get { return _count; } }
        public ulong First { get; private set; }
        public int ChannelCount { get { return _channels.Length; } }
        public int GetChannel(int index) { return _channels[index]; }
        public byte BytesPerSample { get { return _width; } }
        public ulong RateNumerator { get { return _descriptor.Request.RateNumerator; } }
        public ulong RateDenominator { get { return _descriptor.Request.RateDenominator; } }
        public RawSampleWindowV2(RawSegmentStoreV2 store,FrameSessionDescriptorV2 descriptor,uint selectedMask,int maxSamples)
        {
            if(store==null)throw new ArgumentNullException("store");
            var r=descriptor.Request;
            if(selectedMask==0 || (selectedMask&~r.ChannelMask)!=0 || maxSamples<=0 || descriptor.StreamId==0 ||
                (r.BytesPerSample!=1 && r.BytesPerSample!=2) || r.RateNumerator==0 || r.RateDenominator==0)
                throw new ArgumentException("Invalid raw window configuration.");
            int n=0;for(int i=0;i<32;i++)if((selectedMask&(1u<<i))!=0)n++;
            _channels=new int[n];for(int i=0,j=0;i<32;i++)if((selectedMask&(1u<<i))!=0)_channels[j++]=i;
            _buffer=new byte[checked(maxSamples*n*r.BytesPerSample)];_store=store;_descriptor=descriptor;_width=r.BytesPerSample;
        }
        public bool TryRead(ulong firstSequence,ulong lastSequence,ulong first,ulong end)
        {
            if(_active)throw new InvalidOperationException("Recursive sample window read.");
            _count=0;
            if(lastSequence<firstSequence || lastSequence-firstSequence>=(ulong)_store.SegmentCount || end<=first ||
                end-first>(ulong)(_buffer.Length/(_channels.Length*_width)))return false;
            // The caller's first sequence is a retention hint, not necessarily
            // the frame containing 'first'. Old earlier frames can have been
            // evicted without invalidating the requested interval. Start with
            // the oldest actual retained frame and let its G prove coverage.
            ulong retained;
            if(_store.TryFindOldestSequence(firstSequence,out retained)!=SegmentReadResult.Read || retained>lastSequence)return false;
            _active=true;_valid=true;_hasPrevious=false;_next=first;_end=end;_planeBytes=checked((int)(end-first)*_width);
            try
            {
                for(ulong seq=retained;;seq++)
                {
                    _expectedSeq=seq;
                    if(_store.TryVisit(seq,this)!=SegmentReadResult.Read || !_valid)return false;
                    if(_next==end)break;
                    if(seq==lastSequence)return false;
                }
                First=first;_count=checked((int)(end-first));return true;
            }
            finally {_active=false;}
        }
        public ReadOnlySpan<byte> GetPlane(int index)
        {
            if(index<0 || index>=_channels.Length)throw new ArgumentOutOfRangeException("index");
            if(_count==0)return ReadOnlySpan<byte>.Empty;
            return new ReadOnlySpan<byte>(_buffer,index*_planeBytes,_planeBytes);
        }
        void IRawSegmentVisitorV2.Visit(FrameV2 frame,FrameContinuityResult continuity,ReadOnlySpan<byte> payload)
        {
            var r=_descriptor.Request;
            if(!_active || frame.Sequence!=_expectedSeq || frame.StreamId!=_descriptor.StreamId || frame.ChannelMask!=r.ChannelMask ||
                frame.BytesPerSample!=_width || frame.RateNumerator!=r.RateNumerator || frame.RateDenominator!=r.RateDenominator ||
                frame.RateEpoch!=_descriptor.RateEpoch || payload.Length!=(int)frame.PayloadBytes)
            { _valid=false;return; }
            ulong frameEnd=frame.FirstSample+frame.Count;
            if(_hasPrevious && frame.FirstSample<_previousEnd) {_valid=false;return;}
            _previousEnd=frameEnd;_hasPrevious=true;
            if(frameEnd<=_next)return;
            if(frame.FirstSample>_next || frame.IsGap) {_valid=false;return;}
            ulong until=Math.Min(_end,frameEnd);int from=checked((int)(_next-frame.FirstSample));
            int count=checked((int)(until-_next)), destination=checked((int)(_next-FirstForRead()));
            int planeSize=checked((int)frame.Count*_width);
            for(int i=0;i<_channels.Length;i++)
            {
                uint below=_channels[i]==0 ? 0u : frame.ChannelMask&((1u<<_channels[i])-1u);int ordinal=0;
                while(below!=0){below&=below-1;ordinal++;}
                int src=checked(ordinal*planeSize+from*_width),dst=checked(i*_planeBytes+destination*_width),length=checked(count*_width);
                payload.Slice(src,length).CopyTo(_buffer.AsSpan(dst,length));
            }
            _next=until;
        }
        private ulong FirstForRead() {return _end-(ulong)(_planeBytes/_width);}
    }
}
