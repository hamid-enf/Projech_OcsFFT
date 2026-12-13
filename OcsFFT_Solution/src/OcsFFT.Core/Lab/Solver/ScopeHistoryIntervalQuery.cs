using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Read-only investigation of a subinterval of a captured history
    /// window. Whole intersecting buckets are retained; no moments are divided
    /// in proportion to duration because that would invent compressed data.</summary>
    public sealed class ScopeHistoryIntervalQuery
    {
        internal ScopeHistoryWindow SourceWindow { get; }
        public double RequestedStartSeconds { get; }
        public double RequestedEndSeconds { get; }
        public double? RetainedStartSeconds { get; }
        public double? RetainedEndSeconds { get; }
        public double RequestedDurationSeconds { get; }
        public double RetainedDurationSeconds { get; }
        public double OverlapDurationSeconds { get; }
        public double RequestedCoverageFraction { get; }
        public double LeadingExtraSeconds { get; }
        public double TrailingExtraSeconds { get; }
        public bool HasData { get { return BucketCount>0; } }
        public bool ExactlyMatchesRequest { get; }
        public bool RequestedStartUnavailable { get; }
        public bool RequestedEndUnavailable { get; }
        public int BucketCount { get; }
        public int CoarsenedBucketCount { get; }
        public long AcceptedIntervalCount { get; }
        public double MaximumBucketDurationSeconds { get; }
        public IReadOnlyDictionary<int,ScopeHistoryStatistics> CompleteBucketStatistics { get; }
        public IReadOnlyDictionary<int,ScopeHistoryRequestedVoltageBounds> RequestedVoltageBounds { get; }
        public IReadOnlyList<ScopeHistoryBucketIntersection> Intersections { get; }
        public string Interpretation { get; }="Moments and extrema cover entire intersecting retained buckets, not an exactly clipped requested interval. Extra boundary coverage is explicit. No cursor voltage, edge, settling time, spectrum or frequency is reconstructed. A query cannot recover discarded history or original sample order.";

        public ScopeHistoryIntervalQuery(ScopeHistoryWindow window,double startSeconds,double endSeconds)
        {
            if(window==null) throw new ArgumentNullException(nameof(window));
            SourceWindow=window;
            ScopeHistoryBand.RequireRange(startSeconds,endSeconds,"query time");
            if(!double.IsFinite(endSeconds-startSeconds)) throw new ArgumentException("Query duration is not representable.");
            RequestedStartSeconds=startSeconds;
            RequestedEndSeconds=endSeconds;
            RequestedDurationSeconds=endSeconds-startSeconds;
            var selected=new List<ScopeHistoryBucketIntersection>();
            var statistics=new Dictionary<int,ScopeHistoryStatistics>();
            var bounds=new Dictionary<int,ScopeHistoryRequestedVoltageBounds>();
            foreach(int channel in window.Statistics.Keys)
                bounds.Add(channel,new ScopeHistoryRequestedVoltageBounds(window,channel,startSeconds,endSeconds));
            RequestedVoltageBounds=new ReadOnlyDictionary<int,ScopeHistoryRequestedVoltageBounds>(bounds);
            long intervals=0;
            int coarsened=0;
            double maximumDuration=0;
            foreach(var bucket in window.Buckets)
            {
                if(bucket.EndSeconds<=startSeconds||bucket.StartSeconds>=endSeconds) continue;
                selected.Add(new ScopeHistoryBucketIntersection(bucket,startSeconds,endSeconds));
                if(!RetainedStartSeconds.HasValue) RetainedStartSeconds=bucket.StartSeconds;
                RetainedEndSeconds=bucket.EndSeconds;
                intervals=checked(intervals+bucket.IntervalCount);
                if(bucket.IntervalCount>1) coarsened++;
                maximumDuration=Math.Max(maximumDuration,bucket.EndSeconds-bucket.StartSeconds);
                foreach(var channel in bucket.Channels)
                {
                    ScopeHistoryStatistics before;
                    statistics[channel.Key]=statistics.TryGetValue(channel.Key,out before)
                        ?ScopeHistoryStatistics.Merge(before,channel.Value):channel.Value;
                }
            }
            BucketCount=selected.Count;
            CoarsenedBucketCount=coarsened;
            AcceptedIntervalCount=intervals;
            MaximumBucketDurationSeconds=maximumDuration;
            Intersections=selected.AsReadOnly();
            CompleteBucketStatistics=new ReadOnlyDictionary<int,ScopeHistoryStatistics>(statistics);
            if(HasData)
            {
                double left=RetainedStartSeconds.Value;
                double right=RetainedEndSeconds.Value;
                RetainedDurationSeconds=right-left;
                OverlapDurationSeconds=Math.Max(0,Math.Min(endSeconds,right)-Math.Max(startSeconds,left));
                RequestedCoverageFraction=Math.Clamp(OverlapDurationSeconds/RequestedDurationSeconds,0,1);
                LeadingExtraSeconds=Math.Max(0,startSeconds-left);
                TrailingExtraSeconds=Math.Max(0,right-endSeconds);
                RequestedStartUnavailable=left>startSeconds;
                RequestedEndUnavailable=right<endSeconds;
                ExactlyMatchesRequest=left==startSeconds&&right==endSeconds;
            }
            else
            {
                RequestedStartUnavailable=true;
                RequestedEndUnavailable=true;
            }
        }
    }

    /// <summary>Intersection geometry is not a license to scale a bucket's
    /// voltage moments by its time overlap. Those partial moments are unknown.</summary>
    public sealed class ScopeHistoryBucketIntersection
    {
        public double BucketStartSeconds { get; }
        public double BucketEndSeconds { get; }
        public double OverlapStartSeconds { get; }
        public double OverlapEndSeconds { get; }
        public double OverlapDurationSeconds { get { return OverlapEndSeconds-OverlapStartSeconds; } }
        public bool EntireBucketRequested { get; }
        public bool PartialBucketMomentsKnown { get { return EntireBucketRequested; } }
        public long AcceptedIntervalCount { get; }
        internal ScopeHistoryBucketIntersection(ScopeHistoryBucket bucket,double start,double end)
        {
            BucketStartSeconds=bucket.StartSeconds;
            BucketEndSeconds=bucket.EndSeconds;
            OverlapStartSeconds=Math.Max(start,bucket.StartSeconds);
            OverlapEndSeconds=Math.Min(end,bucket.EndSeconds);
            EntireBucketRequested=OverlapStartSeconds==BucketStartSeconds&&OverlapEndSeconds==BucketEndSeconds;
            AcceptedIntervalCount=bucket.IntervalCount;
        }
    }
}
