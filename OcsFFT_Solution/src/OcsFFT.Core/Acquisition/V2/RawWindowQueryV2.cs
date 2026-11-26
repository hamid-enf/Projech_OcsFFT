using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Exact raw statistics across a bounded sequence of retained
    /// segments. One query owner, bound to one store. Cache entries rebuild on
    /// sequence/channel change and are queried only while that segment is pinned.
    /// An unavailable, busy, missing or explicit-gap segment fails the whole
    /// query; this never interpolates missing samples. An overwrite between pins
    /// can make a query fail, but cannot mix two generations of a segment.
    /// This is an on-demand per-consumer cache, not a background reducer pool.</summary>
    public sealed class RawWindowQueryV2 : IRawSegmentVisitorV2
    {
        private sealed class Entry
        {
            public readonly RawEnvelopeIndexV2 Index;
            public ulong Sequence;
            public int Channel;
            public bool Valid;
            public Entry(int capacity) { Index=new RawEnvelopeIndexV2(capacity); }
        }
        private readonly RawSegmentStoreV2 _store;
        private readonly Entry[] _entries;
        private ulong _next, _end, _sequence;
        private int _channel;
        private bool _active, _valid;
        private RawBlockStatsV2 _aggregate;
        public RawWindowQueryV2(RawSegmentStoreV2 store, int maxSamplesPerFrame)
        {
            if(store==null) throw new ArgumentNullException("store");
            if(maxSamplesPerFrame<=0) throw new ArgumentOutOfRangeException("maxSamplesPerFrame");
            _store=store; _entries=new Entry[store.SegmentCount];
            for(int i=0;i<_entries.Length;i++) _entries[i]=new Entry(maxSamplesPerFrame);
        }
        /// <summary>All sequences [firstSequence,lastSequence] are visited in
        /// order; caller supplies a bounded list spanning the requested window.
        /// Returns false with an empty result if any interval is not available.
        /// No snapshot is reserved across visits; callers requiring archival
        /// consistency must use a different retention/pinning policy.</summary>
        public bool TryQuery(ulong firstSequence, ulong lastSequence, ulong first, ulong end,
            int channel, out RawBlockStatsV2 stats)
        {
            stats=default(RawBlockStatsV2);
            if(_active) throw new InvalidOperationException("Recursive query.");
            if(channel<0 || channel>=32 || lastSequence<firstSequence || lastSequence-firstSequence>=(ulong)_entries.Length ||
                end<=first || end-first>int.MaxValue) return false;
            _active=true; _valid=true; _next=first; _end=end; _channel=channel; _aggregate=default(RawBlockStatsV2);
            try
            {
                for(ulong seq=firstSequence;;seq++)
                {
                    _sequence=seq;
                    if(_store.TryVisit(seq,this)!=SegmentReadResult.Read || !_valid) return false;
                    if(seq==lastSequence) break;
                }
                if(_next!=end || _aggregate.Count!=(int)(end-first)) return false;
                stats=_aggregate; return true;
            }
            finally { _active=false; }
        }
        void IRawSegmentVisitorV2.Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> payload)
        {
            if(!_active || frame.Sequence!=_sequence || frame.IsGap || frame.FirstSample>_next ||
                frame.FirstSample>ulong.MaxValue-frame.Count || frame.FirstSample+frame.Count<=_next || _next>=_end)
            { _valid=false; return; }
            ulong until=Math.Min(_end,frame.FirstSample+frame.Count);
            Entry entry=_entries[(int)(_sequence%(ulong)_entries.Length)];
            if(!entry.Valid || entry.Sequence!=_sequence || entry.Channel!=_channel)
            {
                entry.Valid=false;
                if(entry.Index.Build(frame,payload,_channel)!=RawReduceResultV2.Reduced) { _valid=false; return; }
                entry.Sequence=_sequence; entry.Channel=_channel; entry.Valid=true;
            }
            RawBlockStatsV2 block;
            if(!entry.Index.TryQuery(frame,payload,_next,until,out block)) { _valid=false; return; }
            if(_aggregate.Count==0) _aggregate=block;
            else
            {
                _aggregate.Count=checked(_aggregate.Count+block.Count);
                if(block.Min<_aggregate.Min) _aggregate.Min=block.Min;
                if(block.Max>_aggregate.Max) _aggregate.Max=block.Max;
                _aggregate.Sum=checked(_aggregate.Sum+block.Sum);
                _aggregate.SumSquares=checked(_aggregate.SumSquares+block.SumSquares);
            }
            _next=until;
        }
    }
}
