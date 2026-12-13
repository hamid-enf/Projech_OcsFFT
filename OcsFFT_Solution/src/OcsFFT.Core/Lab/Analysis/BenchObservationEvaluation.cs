using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BenchObservationPointState
    {
        WithinLimits,
        BelowLimit,
        AboveLimit,
        TargetAbsent,
        QuantityUnknown,
        OrientationMismatch
    }

    public enum BenchObservationOutcome
    {
        Inconclusive,
        ObservedViolation,
        RetainedPointsWithinLimits
    }

    public sealed class BenchObservationPoint
    {
        public BenchElectricalTargetSample Sample { get; }
        public BenchObservationPointState State { get; }
        public double? Value { get; }
        public double? LowerMargin { get; }
        public double? UpperMargin { get; }
        public bool Comparable { get; }
        public bool Violates { get; }
        public long Publication { get { return Sample.Publication; } }
        public double AcceptedSeconds { get { return Sample.PhysicalSeconds; } }

        internal BenchObservationPoint(BenchElectricalTargetSample sample,BenchObservationRule rule)
        {
            Sample=sample;
            if(!sample.Present)
            {
                State=BenchObservationPointState.TargetAbsent;
                return;
            }
            Value=rule.Quantity==BenchObservedQuantity.Voltage?sample.Item.VoltageVolts:sample.Item.CurrentAmps;
            if(sample.Item.Orientation!=rule.Orientation)
            {
                State=BenchObservationPointState.OrientationMismatch;
                return;
            }
            if(!Value.HasValue)
            {
                State=BenchObservationPointState.QuantityUnknown;
                return;
            }
            Comparable=true;
            LowerMargin=Difference(Value.Value,rule.LowerLimit);
            UpperMargin=Difference(rule.UpperLimit,Value.Value);
            if(Value.Value<rule.LowerLimit)
            {
                State=BenchObservationPointState.BelowLimit;
                Violates=true;
            }
            else if(Value.Value>rule.UpperLimit)
            {
                State=BenchObservationPointState.AboveLimit;
                Violates=true;
            }
            else
            {
                State=BenchObservationPointState.WithinLimits;
            }
        }

        private static double? Difference(double left,double right)
        {
            double value=left-right;
            return double.IsFinite(value)?value:null;
        }
    }

    /// <summary>Immutable check of a pinned bounded UI history. Coverage gates
    /// are deliberately not evidence of continuous-time behavior or bandwidth.</summary>
    public sealed partial class BenchObservationEvaluation
    {
        public BenchObservationRule Rule { get; }
        public BenchElectricalTargetHistory History { get; }
        public string TrajectoryLabel { get; }
        public IReadOnlyList<BenchObservationPoint> Points { get; }
        public IReadOnlyList<string> CoverageIssues { get; }
        public BenchObservationOutcome Outcome { get; }
        public int OutsideInterval { get; }
        public int KnownPoints { get; }
        public int WithinPoints { get; }
        public int ViolatingPoints { get; }
        public int AbsentPoints { get; }
        public int UnknownPoints { get; }
        public int OrientationMismatches { get; }
        public int FaultMarkedPoints { get; }
        public int DisplaySegmentChanges { get; }
        public int ExcessivePublicationGaps { get; }
        public double? LargestPublicationGapSeconds { get; }
        public bool StartObservedExactly { get; }
        public bool EndObservedExactly { get; }
        public BenchObservationPoint FirstViolation { get; }
        public BenchObservationPoint MinimumPoint { get; }
        public BenchObservationPoint MaximumPoint { get; }
        public string Summary { get; }

        public BenchObservationEvaluation(BenchObservationRule rule,BenchElectricalTargetHistory history,string trajectoryLabel)
        {
            Rule=rule??throw new ArgumentNullException(nameof(rule));
            History=history??throw new ArgumentNullException(nameof(history));
            rule.RequireTarget(history);
            if(string.IsNullOrWhiteSpace(trajectoryLabel)||trajectoryLabel.Length>200)
                throw new ArgumentException("An explicit bounded local trajectory label is required; it is not a durable project fingerprint.");
            foreach(char c in trajectoryLabel)
            {
                if(char.IsControl(c))
                    throw new ArgumentException("Trajectory label must not contain control characters.");
            }
            TrajectoryLabel=trajectoryLabel;
            var points=new List<BenchObservationPoint>();
            var issues=new List<string>();
            int outside=0,known=0,within=0,violations=0,absent=0,unknown=0,orientation=0,fault=0,segments=0,gaps=0;
            BenchElectricalTargetSample previous=null;
            BenchObservationPoint minimum=null,maximum=null,firstViolation=null;
            double? largest=null;
            bool start=false,end=false;
            long? previousPublication=null;
            double? previousTime=null;
            foreach(var sample in history.Samples)
            {
                if(previousPublication.HasValue&&sample.Publication<=previousPublication.Value)
                    throw new ArgumentException("Pinned history publication IDs must be strictly increasing.");
                if(previousTime.HasValue&&sample.PhysicalSeconds<=previousTime.Value)
                    throw new ArgumentException("Pinned history accepted timestamps must be strictly increasing.");
                if(!double.IsFinite(sample.PhysicalSeconds)||sample.PhysicalSeconds<0)
                    throw new ArgumentException("Pinned history contains an invalid accepted timestamp.");
                previousPublication=sample.Publication;
                previousTime=sample.PhysicalSeconds;
                if(sample.PhysicalSeconds<rule.StartSeconds||sample.PhysicalSeconds>rule.EndSeconds)
                {
                    outside++;
                    continue;
                }
                if(sample.PhysicalSeconds==rule.StartSeconds) start=true;
                if(sample.PhysicalSeconds==rule.EndSeconds) end=true;
                if(previous!=null)
                {
                    double gap=sample.PhysicalSeconds-previous.PhysicalSeconds;
                    if(!largest.HasValue||gap>largest.Value) largest=gap;
                    if(gap>rule.MaximumPublicationGapSeconds) gaps++;
                    if(previous.Segment!=sample.Segment) segments++;
                }
                previous=sample;
                if(sample.LastAcceptedBeforeFault) fault++;
                var point=new BenchObservationPoint(sample,rule);
                points.Add(point);
                switch(point.State)
                {
                    case BenchObservationPointState.TargetAbsent:
                        absent++;
                        break;
                    case BenchObservationPointState.QuantityUnknown:
                        unknown++;
                        break;
                    case BenchObservationPointState.OrientationMismatch:
                        orientation++;
                        break;
                    case BenchObservationPointState.WithinLimits:
                        known++;
                        within++;
                        break;
                    default:
                        known++;
                        violations++;
                        if(firstViolation==null) firstViolation=point;
                        break;
                }
                if(point.Comparable)
                {
                    if(minimum==null||point.Value.Value<minimum.Value.Value) minimum=point;
                    if(maximum==null||point.Value.Value>maximum.Value.Value) maximum=point;
                }
            }
            if(points.Count==0) issues.Add("No retained original publications in the inclusive requested interval.");
            if(!start) issues.Add("Requested start is not an exact retained publication; no interpolation or nearest-point substitution.");
            if(!end) issues.Add("Requested end is not an exact retained publication; no hold-last-value or endpoint synthesis.");
            if(known<rule.MinimumKnownSamples) issues.Add("Fewer comparable known original points than explicitly required.");
            if(absent>0) issues.Add("Target absent at one or more requested-interval publications; absence is not zero.");
            if(unknown>0) issues.Add("Requested quantity is unknown at one or more publications; unknown is not zero.");
            if(orientation>0) issues.Add("Terminal orientation differs from the rule; those values are not sign-flipped or compared.");
            if(segments>0) issues.Add("Requested interval crosses an interrupted display segment.");
            if(gaps>0) issues.Add("Adjacent retained publications exceed the explicit maximum publication separation.");
            if(fault>0) issues.Add("Interval contains a last-accepted-before-fault marker; accepted values do not establish a successful run.");
            if(history.AwaitingPublication) issues.Add("Pinned history is awaiting publication after interruption; no current live-success state is inferred.");
            if(history.EvictedPublications>0) issues.Add("Earlier publications were evicted from this bounded history; full-run coverage is unavailable.");
            OutsideInterval=outside;
            KnownPoints=known;
            WithinPoints=within;
            ViolatingPoints=violations;
            AbsentPoints=absent;
            UnknownPoints=unknown;
            OrientationMismatches=orientation;
            FaultMarkedPoints=fault;
            DisplaySegmentChanges=segments;
            ExcessivePublicationGaps=gaps;
            LargestPublicationGapSeconds=largest;
            StartObservedExactly=start;
            EndObservedExactly=end;
            FirstViolation=firstViolation;
            MinimumPoint=minimum;
            MaximumPoint=maximum;
            Points=points.AsReadOnly();
            CoverageIssues=issues.AsReadOnly();
            Outcome=violations>0?BenchObservationOutcome.ObservedViolation:
                issues.Count>0?BenchObservationOutcome.Inconclusive:BenchObservationOutcome.RetainedPointsWithinLimits;
            Summary=Outcome+" · "+rule.TargetKind+" "+rule.TargetId+" · "+rule.Quantity
                +" · within "+within+" / known "+known+" · observed violations "+violations+" · coverage issues "+issues.Count
                +". Original display publications only; not continuous-time or whole-lab acceptance.";
        }
    }
}
