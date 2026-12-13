using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Finite, explicit event authoring. A pulse changes one existing
    /// scalar law and restores its captured baseline. It does not introduce a
    /// new source, synthesize missed solves or idealize switch on/off impedance.</summary>
    public static class TransientSchedulePattern
    {
        public static IReadOnlyList<TransientScheduledChange> Pulses(TransientScheduleTarget target,string idPrefix,
            double firstBoundarySeconds,double activeValue,double activeSeconds,double periodSeconds,int pulseCount,string description="")
        {
            if(target==null) throw new ArgumentNullException(nameof(target));
            if(!target.CanSchedule) throw new ArgumentException(target.RefusalReason);
            if(string.IsNullOrWhiteSpace(idPrefix)||idPrefix.Length>130)
                throw new ArgumentException("Pulse ID prefix must contain 1..130 characters.");
            if(!double.IsFinite(firstBoundarySeconds)||firstBoundarySeconds<0||!double.IsFinite(activeValue)
                ||!double.IsFinite(activeSeconds)||!double.IsFinite(periodSeconds)||activeSeconds<=0||periodSeconds<=activeSeconds)
                throw new ArgumentException("Pulse authoring requires a nonnegative first boundary and finite 0 < active width < period.");
            if(pulseCount<1||pulseCount>TransientSession.MaximumPendingChanges/2)
                throw new ArgumentException("Pulse count exceeds the bounded two-events-per-pulse budget.");
            if(activeValue==target.CurrentValue) throw new ArgumentException("Active pulse value equals the captured baseline law.");
            if(description!=null&&description.Length>4000) throw new ArgumentException("Pulse description exceeds its text budget.");
            var changes=new List<TransientScheduledChange>(pulseCount*2);
            double previousEnd=double.NegativeInfinity;
            for(int i=0;i<pulseCount;i++)
            {
                // Multiplication relative to the authored origin avoids
                // accumulating repeated-addition drift over a long burst.
                double start=firstBoundarySeconds+i*periodSeconds;
                double end=start+activeSeconds;
                if(!double.IsFinite(start)||!double.IsFinite(end)||start<=previousEnd||end<=start)
                    throw new ArgumentException("Pulse timing overlaps or is no longer representable at this physical origin.");
                string number=i.ToString("D4",CultureInfo.InvariantCulture);
                changes.Add(target.CreateChange(idPrefix+"-"+number+"-on",start,activeValue,(description??"")+" · pulse active"));
                changes.Add(target.CreateChange(idPrefix+"-"+number+"-restore",end,target.CurrentValue,(description??"")+" · restore captured baseline"));
                previousEnd=end;
            }
            return changes.AsReadOnly();
        }

        public static IReadOnlyList<TransientScheduledChange> Ramp(TransientScheduleTarget target,string idPrefix,
            double firstBoundarySeconds,double finalBoundarySeconds,double finalValue,int intervals,string description="")
        {
            if(target==null) throw new ArgumentNullException(nameof(target));
            if(string.IsNullOrWhiteSpace(idPrefix)||idPrefix.Length>140)
                throw new ArgumentException("Ramp ID prefix must contain 1..140 characters.");
            if(!double.IsFinite(firstBoundarySeconds)||!double.IsFinite(finalBoundarySeconds)||firstBoundarySeconds<0
                ||finalBoundarySeconds<=firstBoundarySeconds||!double.IsFinite(finalBoundarySeconds-firstBoundarySeconds)||!double.IsFinite(finalValue))
                throw new ArgumentException("Finite increasing ramp boundaries and a finite final law are required.");
            if(intervals<1||intervals>TransientSession.MaximumPendingChanges)
                throw new ArgumentException("Ramp interval count exceeds the event budget.");
            if(description!=null&&description.Length>4000) throw new ArgumentException("Ramp description exceeds its text budget.");
            var changes=new List<TransientScheduledChange>(intervals);
            double previous=firstBoundarySeconds;
            for(int i=1;i<=intervals;i++)
            {
                double fraction=(double)i/intervals;
                double at=i==intervals?finalBoundarySeconds:firstBoundarySeconds+(finalBoundarySeconds-firstBoundarySeconds)*fraction;
                double value=target.CurrentValue*(1-fraction)+finalValue*fraction;
                if(at<=previous) throw new ArgumentException("Ramp event boundaries collapse at the chosen physical time origin.");
                changes.Add(target.CreateChange(idPrefix+"-"+i.ToString("D4",CultureInfo.InvariantCulture),at,value,(description??"")+" · finite staircase ramp"));
                previous=at;
            }
            return changes.AsReadOnly();
        }
    }
}
