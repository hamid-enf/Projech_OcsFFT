using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Conservative voltage-range bounds for the overlapping portion
    /// of a request. Retained extrema outside the request provide envelope
    /// bounds, not extrema asserted to have occurred inside it. Only retained
    /// witnesses whose actual times lie inside the request tighten the bounds.</summary>
    public sealed class ScopeHistoryRequestedVoltageBounds
    {
        public int Channel { get; }
        public double RequestedStartSeconds { get; }
        public double RequestedEndSeconds { get; }
        public bool HasRetainedOverlap { get; }
        public bool CoversWholeRequest { get; }
        public double? MinimumLowerBoundVolts { get; }
        public double? MinimumUpperBoundVolts { get; }
        public double? MaximumLowerBoundVolts { get; }
        public double? MaximumUpperBoundVolts { get; }
        public bool MinimumIsExactlyWitnessed { get; }
        public bool MaximumIsExactlyWitnessed { get; }
        public double? WitnessedMinimumVolts { get; }
        public double? WitnessedMinimumAtSeconds { get; }
        public double? WitnessedMaximumVolts { get; }
        public double? WitnessedMaximumAtSeconds { get; }
        public int UniqueRetainedWitnessCount { get; }
        public int PartialBoundaryBucketCount { get; }
        public string Meaning { get; }="Bounds refer only to the retained overlap of the requested time interval and the stored accepted piecewise trajectory. They are not bounds on unsolved physical behaviour. Retained witness timestamps are real accepted times. Missing intermediate order is not reconstructed, and partial-bucket RMS/mean remain unknown.";

        public ScopeHistoryRequestedVoltageBounds(ScopeHistoryWindow window,int channel,double startSeconds,double endSeconds)
        {
            if(window==null||!window.Statistics.ContainsKey(channel)) throw new ArgumentException("A retained receiver is required for requested voltage bounds.");
            ScopeHistoryBand.RequireRange(startSeconds,endSeconds,"requested voltage bounds time");
            Channel=channel;
            RequestedStartSeconds=startSeconds;
            RequestedEndSeconds=endSeconds;
            var witnesses=new SortedDictionary<double,double>();
            double envelopeMinimum=double.PositiveInfinity;
            double envelopeMaximum=double.NegativeInfinity;
            double first=double.PositiveInfinity;
            double last=double.NegativeInfinity;
            int partialCount=0;
            foreach(var bucket in window.Buckets)
            {
                if(bucket.EndSeconds<=startSeconds||bucket.StartSeconds>=endSeconds) continue;
                HasRetainedOverlap=true;
                var summary=bucket.Channels[channel];
                first=Math.Min(first,summary.StartSeconds);
                last=Math.Max(last,summary.EndSeconds);
                envelopeMinimum=Math.Min(envelopeMinimum,summary.MinimumVolts);
                envelopeMaximum=Math.Max(envelopeMaximum,summary.MaximumVolts);
                if(summary.StartSeconds<startSeconds||summary.EndSeconds>endSeconds) partialCount++;
                Witness(witnesses,summary.StartSeconds,summary.FirstVolts,startSeconds,endSeconds);
                Witness(witnesses,summary.MinimumAtSeconds,summary.MinimumVolts,startSeconds,endSeconds);
                Witness(witnesses,summary.MaximumAtSeconds,summary.MaximumVolts,startSeconds,endSeconds);
                Witness(witnesses,summary.EndSeconds,summary.LastVolts,startSeconds,endSeconds);
            }
            PartialBoundaryBucketCount=partialCount;
            UniqueRetainedWitnessCount=witnesses.Count;
            if(!HasRetainedOverlap) return;
            CoversWholeRequest=first<=startSeconds&&last>=endSeconds;
            foreach(var witness in witnesses)
            {
                if(!WitnessedMinimumVolts.HasValue||witness.Value<WitnessedMinimumVolts.Value)
                { WitnessedMinimumVolts=witness.Value; WitnessedMinimumAtSeconds=witness.Key; }
                if(!WitnessedMaximumVolts.HasValue||witness.Value>WitnessedMaximumVolts.Value)
                { WitnessedMaximumVolts=witness.Value; WitnessedMaximumAtSeconds=witness.Key; }
            }
            MinimumLowerBoundVolts=envelopeMinimum;
            MinimumUpperBoundVolts=WitnessedMinimumVolts??envelopeMaximum;
            MaximumLowerBoundVolts=WitnessedMaximumVolts??envelopeMinimum;
            MaximumUpperBoundVolts=envelopeMaximum;
            MinimumIsExactlyWitnessed=WitnessedMinimumVolts.HasValue&&WitnessedMinimumVolts.Value==envelopeMinimum;
            MaximumIsExactlyWitnessed=WitnessedMaximumVolts.HasValue&&WitnessedMaximumVolts.Value==envelopeMaximum;
        }

        private static void Witness(SortedDictionary<double,double> values,double time,double voltage,double start,double end)
        {
            if(time<start||time>end) return;
            double before;
            if(values.TryGetValue(time,out before)&&before!=voltage)
                throw new ArgumentException("Conflicting retained witness voltages at the same accepted time.");
            values[time]=voltage;
        }
    }
}
