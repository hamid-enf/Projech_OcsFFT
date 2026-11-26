using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawStreamingTriggerSnapshotV2
    {
        public readonly ulong Observed, BudgetSkipped, Unavailable, ExplicitGap, Events, Overwritten;
        public readonly ulong LastEvent, LastEnd;
        public readonly bool HasEvent, HasFrame;
        internal RawStreamingTriggerSnapshotV2(ulong observed,ulong skipped,ulong unavailable,ulong gap,ulong events,ulong overwritten,ulong last,ulong end,bool hasEvent,bool hasFrame)
        {Observed=observed;BudgetSkipped=skipped;Unavailable=unavailable;ExplicitGap=gap;Events=events;Overwritten=overwritten;LastEvent=last;LastEnd=end;HasEvent=hasEvent;HasFrame=hasFrame;}
    }

    /// <summary>A bounded, single-worker edge monitor for a detached sequential
    /// consumer. Hysteresis state crosses contiguous frames but never a gap,
    /// eviction, sequence discontinuity, rate epoch or budget-skipped suffix.
    /// The fixed per-frame sample budget is not a wall-clock deadline. The
    /// event ring overwrites oldest events and reports that separately. This is
    /// not a capture trigger or proof that all source samples were observed.</summary>
    public sealed class RawStreamingTriggerV2 : IRawDetachedConsumerV2
    {
        private readonly object _gate=new object();
        private readonly FrameSessionDescriptorV2 _descriptor;
        private readonly int _level,_hysteresis,_budget,_planeIndex;
        private readonly RawTriggerDirectionV2 _direction;
        private readonly ulong _holdoff;
        private readonly ulong[] _events;
        private int _head,_count;
        private ulong _observed,_skipped,_unavailable,_gap,_eventCount,_overwritten,_lastEvent,_end,_sequence,_epoch,_candidate;
        private bool _hasEvent,_hasFrame,_armed,_pending;
        public RawStreamingTriggerV2(FrameSessionDescriptorV2 descriptor,int channel,int level,int hysteresis,RawTriggerDirectionV2 direction,int budget,int eventCapacity,ulong holdoffSamples=0)
        {
            int min=descriptor.Request.BytesPerSample==1?sbyte.MinValue:short.MinValue;
            int max=descriptor.Request.BytesPerSample==1?sbyte.MaxValue:short.MaxValue;
            if(descriptor.StreamId==0 || (descriptor.Request.BytesPerSample!=1 && descriptor.Request.BytesPerSample!=2) ||
                channel<0 || channel>=32 || (descriptor.Request.ChannelMask & (1u<<channel))==0 ||
                level<min || level>max || hysteresis<0 || hysteresis>max-min || level-hysteresis<min || level+hysteresis>max ||
                (direction!=RawTriggerDirectionV2.Rising && direction!=RawTriggerDirectionV2.Falling) ||
                budget<1 || budget>65536 || eventCapacity<1 || eventCapacity>4096)
                throw new ArgumentException("Invalid streaming trigger settings.");
            _descriptor=descriptor;_level=level;_hysteresis=hysteresis;_direction=direction;_budget=budget;_holdoff=holdoffSamples;
            uint mask=descriptor.Request.ChannelMask;int index=0;for(int i=0;i<channel;i++)if((mask & (1u<<i))!=0)index++;
            _planeIndex=index;_events=new ulong[eventCapacity];
        }
        private void ResetEdge() {_armed=false;_pending=false;}
        public void Consume(FrameV2 frame,FrameContinuityResult continuity,ulong unavailableStart,ulong unavailableCount,ReadOnlySpan<byte> payload)
        {
            lock(_gate)
            {
                if(frame.StreamId!=_descriptor.StreamId || frame.ChannelMask!=_descriptor.Request.ChannelMask || frame.BytesPerSample!=_descriptor.Request.BytesPerSample ||
                    frame.Count==0 || frame.FirstSample>ulong.MaxValue-frame.Count || payload.Length!=(int)frame.PayloadBytes ||
                    unavailableStart>ulong.MaxValue-unavailableCount || unavailableStart+unavailableCount!=frame.FirstSample ||
                    (_hasFrame && (frame.Sequence<=_sequence || frame.FirstSample<_end || unavailableStart!=_end)))
                    throw new InvalidDataException("Invalid streaming trigger frame or unavailable range.");
                if(unavailableCount!=0 || (_hasFrame && (_sequence==ulong.MaxValue || frame.Sequence!=_sequence+1 || frame.RateEpoch!=_epoch)))ResetEdge();
                _unavailable=checked(_unavailable+unavailableCount);
                _hasFrame=true;_sequence=frame.Sequence;_epoch=frame.RateEpoch;_end=frame.FirstSample+frame.Count;
                if(frame.IsGap) {_gap=checked(_gap+frame.Count);ResetEdge();return;}
                int planeBytes=checked((int)((ulong)frame.Count*frame.BytesPerSample));
                var plane=payload.Slice(checked(_planeIndex*planeBytes),planeBytes);
                int n=(int)Math.Min((ulong)_budget,(ulong)frame.Count);
                bool rising=_direction==RawTriggerDirectionV2.Rising;int low=_level-_hysteresis,high=_level+_hysteresis;
                for(int i=0;i<n;i++)
                {
                    int v=frame.BytesPerSample==1?unchecked((sbyte)plane[i]):BinaryPrimitives.ReadInt16LittleEndian(plane.Slice(i*2,2));
                    bool arm=rising?(_hysteresis==0?v<_level:v<=low):(_hysteresis==0?v>_level:v>=high);
                    if(!_armed) {if(arm)_armed=true;continue;}
                    if(!_pending && (rising?v>=_level:v<=_level)) {_candidate=frame.FirstSample+(ulong)i;_pending=true;}
                    if(_pending && (rising?v>=high:v<=low))
                    {
                        if(!_hasEvent || _candidate-_lastEvent>=_holdoff)
                        {
                            _eventCount=checked(_eventCount+1);_lastEvent=_candidate;_hasEvent=true;
                            if(_count==_events.Length) {_overwritten=checked(_overwritten+1);_events[_head]=_candidate;_head=(_head+1)%_events.Length;}
                            else {_events[(_head+_count)%_events.Length]=_candidate;_count++;}
                        }
                        ResetEdge();
                    }
                    else if(_pending && arm)_pending=false;
                }
                _observed=checked(_observed+(ulong)n);
                ulong skipped=(ulong)frame.Count-(ulong)n;_skipped=checked(_skipped+skipped);
                if(skipped!=0)ResetEdge();
            }
        }
        private RawStreamingTriggerSnapshotV2 Snapshot()
        {return new RawStreamingTriggerSnapshotV2(_observed,_skipped,_unavailable,_gap,_eventCount,_overwritten,_lastEvent,_end,_hasEvent,_hasFrame);}
        public RawStreamingTriggerSnapshotV2 GetSnapshot() {lock(_gate)return Snapshot();}
        /// <summary>Nonblocking snapshot, suitable for a UI refresh. A busy
        /// monitor leaves no partial or stale state in the result.</summary>
        public bool TryGetSnapshot(out RawStreamingTriggerSnapshotV2 snapshot)
        {
            snapshot=default(RawStreamingTriggerSnapshotV2);
            if(!Monitor.TryEnter(_gate))return false;
            try {snapshot=Snapshot();return true;}finally {Monitor.Exit(_gate);}
        }
        /// <summary>Copy the most recent events in chronological order into a
        /// caller-owned buffer. A smaller buffer receives the newest suffix.
        /// This is a snapshot, not a consuming queue.</summary>
        public int CopyRecent(ulong[] destination)
        {
            if(destination==null)throw new ArgumentNullException("destination");
            lock(_gate) {int n=Math.Min(destination.Length,_count),start=_count-n;for(int i=0;i<n;i++)destination[i]=_events[(_head+start+i)%_events.Length];return n;}
        }
    }
}
