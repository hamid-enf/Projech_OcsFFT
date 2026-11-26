using System;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawConsumerSkipRangeV2
    {
        public readonly ulong Ordinal,First,End;
        public RawConsumerSkipRangeV2(ulong ordinal,ulong first,ulong end) {Ordinal=ordinal;First=first;End=end;}
    }
    public readonly struct RawConsumerProgressSnapshotV2
    {
        public readonly ulong First,Next,Data,ExplicitGap,Unavailable,Frames,SkipRanges,LastSequence;
        public readonly bool HasFrame;
        public readonly RawConsumerSkipRangeV2 LastSkip;
        public RawConsumerProgressSnapshotV2(ulong first,ulong next,ulong data,ulong explicitGap,ulong unavailable,
            ulong frames,ulong skipRanges,bool hasFrame,ulong lastSequence,RawConsumerSkipRangeV2 lastSkip)
        {First=first;Next=next;Data=data;ExplicitGap=explicitGap;Unavailable=unavailable;Frames=frames;SkipRanges=skipRanges;HasFrame=hasFrame;LastSequence=lastSequence;LastSkip=lastSkip;}
        public bool GridConserved
        {
            get {
                if(Next<First || Data>ulong.MaxValue-ExplicitGap || Data+ExplicitGap>ulong.MaxValue-Unavailable)return false;
                return Data+ExplicitGap+Unavailable==Next-First;
            }
        }
    }
    /// <summary>Single consumer-worker writer, allocation-free bounded
    /// snapshots for readers. Publishes only after the consumer callback has
    /// returned successfully. Unavailable ranges may include upstream gaps,
    /// skipped frames or eviction; they are NOT classified as display loss.
    /// The fixed journal holds the most recent ranges and reports how many
    /// older range records were overwritten. It does not witness source tail,
    /// guarantee recording durability, or account work still in progress.</summary>
    public sealed class RawConsumerProgressV2
    {
        private sealed class RangeSlot {public ulong Ordinal,First,End;}
        private readonly RangeSlot[] _ranges;
        private readonly ulong _first;
        private long _version;
        private ulong _next,_data,_gap,_unavailable,_frames,_skipCount,_lastSeq,_nextSeq;
        private bool _hasFrame,_exhausted;
        public int RangeCapacity {get {return _ranges.Length;}}
        public RawConsumerProgressV2(ulong firstSequence,ulong firstSample,int rangeCapacity=64)
        {
            if(rangeCapacity<1 || rangeCapacity>4096)throw new ArgumentOutOfRangeException("rangeCapacity");
            _first=firstSample;_next=firstSample;_nextSeq=firstSequence;
            _ranges=new RangeSlot[rangeCapacity];for(int i=0;i<_ranges.Length;i++)_ranges[i]=new RangeSlot();
        }
        internal void Publish(FrameV2 frame,ulong unavailableStart,ulong unavailableCount)
        {
            if(_exhausted || frame.Sequence<_nextSeq || frame.Count==0 || unavailableStart!=_next ||
                unavailableStart>ulong.MaxValue-unavailableCount || unavailableStart+unavailableCount!=frame.FirstSample ||
                frame.FirstSample>ulong.MaxValue-frame.Count || _unavailable>ulong.MaxValue-unavailableCount ||
                _frames==ulong.MaxValue || (unavailableCount!=0 && _skipCount==ulong.MaxValue) ||
                (frame.IsGap ? _gap>ulong.MaxValue-frame.Count : _data>ulong.MaxValue-frame.Count))
                throw new InvalidDataException("Invalid consumer progress publication.");
            Interlocked.Increment(ref _version);
            if(unavailableCount!=0)
            {
                ulong ordinal=_skipCount+1;RangeSlot slot=_ranges[(int)((ordinal-1)%(ulong)_ranges.Length)];
                Volatile.Write(ref slot.Ordinal,ordinal);Volatile.Write(ref slot.First,unavailableStart);Volatile.Write(ref slot.End,frame.FirstSample);
                Volatile.Write(ref _skipCount,ordinal);Volatile.Write(ref _unavailable,_unavailable+unavailableCount);
            }
            if(frame.IsGap)Volatile.Write(ref _gap,_gap+frame.Count);else Volatile.Write(ref _data,_data+frame.Count);
            Volatile.Write(ref _next,frame.FirstSample+frame.Count);Volatile.Write(ref _lastSeq,frame.Sequence);
            Volatile.Write(ref _hasFrame,true);Volatile.Write(ref _frames,_frames+1);
            _exhausted=frame.Sequence==ulong.MaxValue;_nextSeq=_exhausted?ulong.MaxValue:frame.Sequence+1;
            Interlocked.Increment(ref _version);
        }
        public bool TryRead(out RawConsumerProgressSnapshotV2 value)
        {
            value=default(RawConsumerProgressSnapshotV2);
            for(int attempt=0;attempt<32;attempt++)
            {
                long before=Volatile.Read(ref _version);if((before&1)!=0)continue;
                ulong count=Volatile.Read(ref _skipCount);RawConsumerSkipRangeV2 last=default(RawConsumerSkipRangeV2);
                if(count!=0) {RangeSlot s=_ranges[(int)((count-1)%(ulong)_ranges.Length)];last=new RawConsumerSkipRangeV2(Volatile.Read(ref s.Ordinal),Volatile.Read(ref s.First),Volatile.Read(ref s.End));}
                var copy=new RawConsumerProgressSnapshotV2(_first,Volatile.Read(ref _next),Volatile.Read(ref _data),Volatile.Read(ref _gap),
                    Volatile.Read(ref _unavailable),Volatile.Read(ref _frames),count,Volatile.Read(ref _hasFrame),Volatile.Read(ref _lastSeq),last);
                if(before==Volatile.Read(ref _version)){value=copy;return true;}
            }
            return false;
        }
        /// <summary>Copy range records with ordinal greater than afterOrdinal.
        /// The caller owns destination. On success, total is the writer's range
        /// count at this snapshot and overwritten is the number of requested
        /// records older than the fixed journal. An undersized destination is
        /// not an overwrite: resume after the last copied ordinal. False means
        /// contention or an afterOrdinal beyond the current total; ignore all
        /// outputs and destination contents. No cursor is advanced implicitly.</summary>
        public bool TryCopyRanges(ulong afterOrdinal,RawConsumerSkipRangeV2[] destination,out int written,out ulong overwritten,out ulong total)
        {
            if(destination==null)throw new ArgumentNullException("destination");
            written=0;overwritten=total=0;
            for(int attempt=0;attempt<32;attempt++)
            {
                long before=Volatile.Read(ref _version);if((before&1)!=0)continue;
                ulong current=Volatile.Read(ref _skipCount);
                if(afterOrdinal>current) {if(before==Volatile.Read(ref _version))return false;continue;}
                ulong oldest=current>(ulong)_ranges.Length ? current-(ulong)_ranges.Length+1 : 1;
                ulong start=afterOrdinal==current ? 0 : afterOrdinal+1;
                ulong lost=start!=0 && start<oldest ? oldest-start : 0;
                if(lost!=0)start=oldest;
                int n=0;
                if(start!=0)for(ulong ordinal=start;ordinal<=current && n<destination.Length;ordinal++)
                {
                    RangeSlot s=_ranges[(int)((ordinal-1)%(ulong)_ranges.Length)];
                    destination[n++]=new RawConsumerSkipRangeV2(Volatile.Read(ref s.Ordinal),Volatile.Read(ref s.First),Volatile.Read(ref s.End));
                    if(ordinal==ulong.MaxValue)break;
                }
                if(before==Volatile.Read(ref _version)) {written=n;overwritten=lost;total=current;return true;}
            }
            return false;
        }
    }
}
