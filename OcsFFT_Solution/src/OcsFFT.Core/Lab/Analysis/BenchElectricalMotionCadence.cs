using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BenchElectricalMotionRelation
    {
        FirstPublication,
        Interrupted,
        TargetAbsent,
        CurrentUndetermined,
        ZeroCurrent,
        CurrentDirectionChanged,
        OrientationChanged,
        MappingChanged,
        ResolvedSymbolicDisplacement,
        AmbiguousMarkerDisplacement,
        IndistinguishableMarkerSet
    }

    public sealed class BenchElectricalMotionInterval
    {
        public long Publication { get; }
        public long Segment { get; }
        public double PhysicalSeconds { get; }
        public double? DeltaSeconds { get; }
        public double? SymbolicCycles { get; }
        public double? MarkerSpacings { get; }
        public double? ApparentSignedPathFraction { get; }
        public BenchElectricalMotionRelation Relation { get; }
        public string Explanation { get; }
        internal BenchElectricalMotionInterval(BenchElectricalTargetSample before,BenchElectricalTargetSample after)
        {
            Publication=after.Publication;
            Segment=after.Segment;
            PhysicalSeconds=after.PhysicalSeconds;
            if(before==null)
            {
                Relation=BenchElectricalMotionRelation.FirstPublication;
                Explanation="First retained observation; no previous marker displacement is known.";
                return;
            }
            double delta=after.PhysicalSeconds-before.PhysicalSeconds;
            if(double.IsFinite(delta)&&delta>0) DeltaSeconds=delta;
            if(before.Segment!=after.Segment||!DeltaSeconds.HasValue)
            {
                Relation=BenchElectricalMotionRelation.Interrupted;
                Explanation="Publication gap or nonpositive/unrepresentable interval. No motion is inferred across this boundary.";
            }
            else if(!before.Present||!after.Present)
            {
                Relation=BenchElectricalMotionRelation.TargetAbsent;
                Explanation="At least one endpoint lacks this target. No current is substituted.";
            }
            else if(before.Item.Orientation!=after.Item.Orientation)
            {
                Relation=BenchElectricalMotionRelation.OrientationChanged;
                Explanation="Terminal orientation changed. Marker displacement cannot represent a comparable signed direction.";
            }
            else if(before.SymbolicPeriodSeconds!=after.SymbolicPeriodSeconds)
            {
                Relation=BenchElectricalMotionRelation.MappingChanged;
                Explanation="Visual period changed; the phase jump is a remap, not electrical progression.";
            }
            else if(!before.Item.CurrentAmps.HasValue||!after.Item.CurrentAmps.HasValue)
            {
                Relation=BenchElectricalMotionRelation.CurrentUndetermined;
                Explanation="Current undetermined at an endpoint; absence of an arrow is not zero current.";
            }
            else if(before.Item.CurrentDirection==0||after.Item.CurrentDirection==0)
            {
                Relation=BenchElectricalMotionRelation.ZeroCurrent;
                Explanation="An endpoint has exact zero current, so there is no comparable moving arrow set.";
            }
            else if(before.Item.CurrentDirection!=after.Item.CurrentDirection)
            {
                Relation=BenchElectricalMotionRelation.CurrentDirectionChanged;
                Explanation="Accepted endpoint signs differ. This is not a count or location of intervening zero crossings.";
            }
            else
            {
                double cycles=delta/after.SymbolicPeriodSeconds;
                double spacings=cycles*BenchElectricalMotionCadence.ArrowsPerTarget;
                if(double.IsFinite(cycles)) SymbolicCycles=cycles;
                if(double.IsFinite(spacings)) MarkerSpacings=spacings;
                // Identical arrows repeat every 1/N path, not just after one
                // full symbolic cycle. The shortest apparent displacement can
                // therefore be stationary or backwards with increasing time.
                double spacing=1.0/BenchElectricalMotionCadence.ArrowsPerTarget;
                double phaseDelta=(after.Phase-before.Phase)*after.Item.CurrentDirection;
                double apparent=phaseDelta%spacing;
                if(apparent>spacing/2) apparent-=spacing;
                if(apparent<-spacing/2) apparent+=spacing;
                ApparentSignedPathFraction=apparent;
                if(apparent==0)
                {
                    Relation=BenchElectricalMotionRelation.IndistinguishableMarkerSet;
                    Explanation="Different accepted times have the same symbolic arrow-set positions. This does not prove pause or zero current.";
                }
                else if(!double.IsFinite(spacings)||spacings>=.5)
                {
                    Relation=BenchElectricalMotionRelation.AmbiguousMarkerDisplacement;
                    Explanation="At least half an identical-marker spacing elapsed. Apparent motion can alias, reverse or strobe; follow arrowhead sign and numeric current, not apparent speed.";
                }
                else
                {
                    Relation=BenchElectricalMotionRelation.ResolvedSymbolicDisplacement;
                    Explanation="Less than half one marker spacing elapsed for unchanged endpoint direction and mapping. This resolves only the symbolic display displacement, not electrical signal bandwidth.";
                }
            }
        }
    }

    /// <summary>Animation-specific cadence, never an acquisition Nyquist or
    /// physics acceptance gate. Uses original publication intervals only.</summary>
    public sealed class BenchElectricalMotionCadence
    {
        public const int ArrowsPerTarget=3;
        public BenchElectricalTargetHistory History { get; }
        public IReadOnlyList<BenchElectricalMotionInterval> Intervals { get; }
        public int AmbiguousIntervals { get; }
        public int StationaryMarkerSets { get; }
        public int ComparableIntervals { get; }
        public int DirectionChanges { get; }
        public int BoundaryIntervals { get; }
        public double? MinimumPositiveIntervalSeconds { get; }
        public double? MaximumPositiveIntervalSeconds { get; }
        public string Summary { get; }
        public BenchElectricalMotionCadence(BenchElectricalTargetHistory history)
        {
            History=history??throw new ArgumentNullException(nameof(history));
            var intervals=new List<BenchElectricalMotionInterval>(history.Samples.Count);
            BenchElectricalTargetSample before=null;
            int ambiguous=0,stationary=0,comparable=0,directions=0,boundaries=0;
            double minimum=double.PositiveInfinity,maximum=0;
            foreach(var sample in history.Samples)
            {
                var interval=new BenchElectricalMotionInterval(before,sample);
                intervals.Add(interval);
                if(interval.DeltaSeconds.HasValue&&interval.Relation!=BenchElectricalMotionRelation.Interrupted)
                {
                    minimum=Math.Min(minimum,interval.DeltaSeconds.Value);
                    maximum=Math.Max(maximum,interval.DeltaSeconds.Value);
                }
                switch(interval.Relation)
                {
                    case BenchElectricalMotionRelation.AmbiguousMarkerDisplacement:
                        ambiguous++; comparable++; break;
                    case BenchElectricalMotionRelation.IndistinguishableMarkerSet:
                        stationary++; comparable++; break;
                    case BenchElectricalMotionRelation.ResolvedSymbolicDisplacement:
                        comparable++; break;
                    case BenchElectricalMotionRelation.CurrentDirectionChanged:
                        directions++; break;
                    default: boundaries++; break;
                }
                before=sample;
            }
            Intervals=intervals.AsReadOnly();
            AmbiguousIntervals=ambiguous;
            StationaryMarkerSets=stationary;
            ComparableIntervals=comparable;
            DirectionChanges=directions;
            BoundaryIntervals=boundaries;
            if(double.IsFinite(minimum)) MinimumPositiveIntervalSeconds=minimum;
            if(maximum>0) MaximumPositiveIntervalSeconds=maximum;
            Summary="Symbolic arrow cadence: comparable pairs "+comparable+", ambiguous/strobing "+ambiguous
                +", identical marker sets at different times "+stationary+", endpoint direction changes "+directions
                +", first/gap/unknown/remap pairs "+boundaries+". Not electrical frequency or scope bandwidth.";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(History.Summary());
            text.AppendLine(Summary);
            text.Append("Smallest positive within-segment publication interval: ").AppendLine(Number(MinimumPositiveIntervalSeconds)+" s");
            text.Append("Largest positive within-segment publication interval: ").AppendLine(Number(MaximumPositiveIntervalSeconds)+" s");
            text.AppendLine("Three identical arrows occupy one route at equally spaced fractions. Their set repeats every one-third symbolic cycle. Advancing by half a marker spacing or more between observed publications makes apparent travel ambiguous; arrowhead orientation and the signed numeric current still describe the accepted endpoint.");
            text.AppendLine("Increasing display publications can improve symbolic motion only if more original accepted endpoints are actually delivered. Slowing the physical-to-wall playback may help display cadence, but this report neither changes transport settings nor proposes a solver step or calibrated electrical sampling rate. Reduced-motion mode intentionally uses stationary directions.");
            text.AppendLine("Do not estimate AC frequency from arrow speed, compare source frequency with this visual period, or treat a visually smooth path as solver accuracy. Voltage history dots below/alongside are original endpoint observations, not interpolated oscillograms.");
            foreach(var interval in Intervals)
            {
                text.Append('#').Append(interval.Publication).Append(" t=").Append(interval.PhysicalSeconds.ToString("G9",CultureInfo.InvariantCulture))
                    .Append(" s · ").Append(interval.Relation).Append(" · ").AppendLine(interval.Explanation);
            }
            return text.ToString();
        }
        internal static string Number(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable";
        }
    }
}
