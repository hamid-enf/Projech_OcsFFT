using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>UI-thread-only accounting for accepted raw chart handoffs and
    /// subsequent plot callback completion. A callback is not evidence of
    /// compositor/GPU presentation, source completeness or photon latency.
    /// An accepted handoff may be superseded or explicitly cancelled before a
    /// callback. The caller supplies monotonic clock ticks and frequency.</summary>
    public sealed class RawRenderTimingV2
    {
        private readonly long _frequency;
        private bool _pending;
        private long _acceptedAt,_accepted,_callbacks,_superseded,_cancelled,_clockErrors,_maxTicks;
        private double _totalTicks;

        public RawRenderTimingV2(long frequency)
        {
            if(frequency<=0)throw new ArgumentOutOfRangeException("frequency");
            _frequency=frequency;
        }
        public void Reset()
        {
            _pending=false;_acceptedAt=_accepted=_callbacks=_superseded=_cancelled=_clockErrors=_maxTicks=0;_totalTicks=0;
        }
        public void Handoff(long timestamp)
        {
            if(_pending)_superseded++;
            _pending=true;_acceptedAt=timestamp;_accepted++;
        }
        public void Cancel()
        {
            if(_pending){_pending=false;_cancelled++;}
        }
        /// <summary>Call only after a complete plot callback. Other chart
        /// changes may have occurred since the latest accepted handoff.</summary>
        public void PlotCompleted(long timestamp)
        {
            if(!_pending)return;
            _pending=false;_callbacks++;
            if(timestamp<_acceptedAt || _acceptedAt<0) {_clockErrors++;return;}
            long ticks=timestamp-_acceptedAt;_totalTicks+=ticks;if(ticks>_maxTicks)_maxTicks=ticks;
        }
        public RawRenderTimingSnapshotV2 Snapshot()
        {
            long timed=_callbacks-_clockErrors;
            return new RawRenderTimingSnapshotV2(_accepted,_callbacks,_superseded,_cancelled,_clockErrors,_pending,
                timed==0?0:1000.0*_totalTicks/_frequency/timed,1000.0*_maxTicks/_frequency);
        }
    }
    public readonly struct RawRenderTimingSnapshotV2
    {
        public readonly long Accepted,Callbacks,Superseded,Cancelled,ClockErrors;
        public readonly bool Pending;
        public readonly double MeanMs,MaxMs;
        public RawRenderTimingSnapshotV2(long accepted,long callbacks,long superseded,long cancelled,long clockErrors,bool pending,double meanMs,double maxMs)
        {Accepted=accepted;Callbacks=callbacks;Superseded=superseded;Cancelled=cancelled;ClockErrors=clockErrors;Pending=pending;MeanMs=meanMs;MaxMs=maxMs;}
        public bool Conserved {get{return Accepted==Callbacks+Superseded+Cancelled+(Pending?1:0);}}
    }
}
