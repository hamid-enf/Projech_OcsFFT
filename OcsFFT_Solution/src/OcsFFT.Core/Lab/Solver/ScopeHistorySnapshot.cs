using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeHistorySnapshot
    {
        public IReadOnlyList<ScopeHistoryBucket> Buckets { get; }
        public long AcceptedPoints { get; }
        public long DiscardedIntervals { get; }
        public int MaximumBucketCount { get; }
        public bool HasIntervals { get { return Buckets.Count>0; } }
        public double StartSeconds { get { return HasIntervals?Buckets[0].StartSeconds:double.NaN; } }
        public double EndSeconds { get { return HasIntervals?Buckets[Buckets.Count-1].EndSeconds:double.NaN; } }

        internal ScopeHistorySnapshot(IList<ScopeHistoryBucket> buckets,long points,long discarded,int maximumBuckets)
        {
            if(buckets==null||buckets.Count>maximumBuckets) throw new ArgumentException("Invalid bounded history snapshot.");
            var copy=new List<ScopeHistoryBucket>(buckets.Count);
            ScopeHistoryBucket previous=null;
            foreach(var bucket in buckets)
            {
                if(bucket==null||(previous!=null&&previous.EndSeconds!=bucket.StartSeconds))
                    throw new ArgumentException("History snapshot contains a missing, overlapping or unsolved interval.");
                copy.Add(bucket);
                previous=bucket;
            }
            Buckets=copy.AsReadOnly();
            AcceptedPoints=points;
            DiscardedIntervals=discarded;
            MaximumBucketCount=maximumBuckets;
        }

        /// <summary>
        /// Select complete buckets intersecting the requested interval. Edge
        /// buckets are never fabricated by interpolating compressed extrema.
        /// Actual coverage can be wider than the requested window and is exposed.
        /// </summary>
        public ScopeHistoryWindow Select(double leftSeconds,double rightSeconds,int maximumBuckets=384)
        {
            if(!double.IsFinite(leftSeconds)||!double.IsFinite(rightSeconds)||rightSeconds<=leftSeconds||!double.IsFinite(rightSeconds-leftSeconds))
                throw new ArgumentException("History selection requires finite increasing physical seconds.");
            if(maximumBuckets<2||maximumBuckets>2048) throw new ArgumentException("History display bucket budget must be 2..2048.");
            var selected=new List<ScopeHistoryBucket>();
            foreach(var bucket in Buckets)
                if(bucket.EndSeconds>leftSeconds&&bucket.StartSeconds<rightSeconds) selected.Add(bucket);
            while(selected.Count>maximumBuckets)
            {
                var reduced=new List<ScopeHistoryBucket>((selected.Count+1)/2);
                for(int i=0;i<selected.Count;i+=2)
                    reduced.Add(i+1<selected.Count?ScopeHistoryBucket.Merge(selected[i],selected[i+1]):selected[i]);
                selected=reduced;
            }
            return new ScopeHistoryWindow(leftSeconds,rightSeconds,selected,DiscardedIntervals);
        }
    }

    public sealed class ScopeHistoryWindow
    {
        public double RequestedStartSeconds { get; }
        public double RequestedEndSeconds { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public bool HasData { get { return Buckets.Count>0; } }
        public IReadOnlyList<ScopeHistoryBucket> Buckets { get; }
        public IReadOnlyDictionary<int,ScopeHistoryStatistics> Statistics { get; }
        public long DiscardedIntervals { get; }
        public bool HasCoarsenedIntervals { get; }
        public ScopeHistoryResolution Resolution { get; }
        public bool StartsBeforeRequestedWindow { get { return HasData&&StartSeconds<RequestedStartSeconds; } }
        public bool MissingRequestedStart { get { return HasData&&StartSeconds>RequestedStartSeconds; } }
        public bool EndsAfterRequestedWindow { get { return HasData&&EndSeconds>RequestedEndSeconds; } }

        internal ScopeHistoryWindow(double requestedStart,double requestedEnd,IList<ScopeHistoryBucket> buckets,long discarded)
        {
            RequestedStartSeconds=requestedStart;
            RequestedEndSeconds=requestedEnd;
            Buckets=new List<ScopeHistoryBucket>(buckets).AsReadOnly();
            DiscardedIntervals=discarded;
            StartSeconds=buckets.Count==0?double.NaN:buckets[0].StartSeconds;
            EndSeconds=buckets.Count==0?double.NaN:buckets[buckets.Count-1].EndSeconds;
            var summaries=new Dictionary<int,ScopeHistoryStatistics>();
            foreach(var bucket in buckets)
            {
                if(bucket.IntervalCount>1) HasCoarsenedIntervals=true;
                foreach(var entry in bucket.Channels)
                {
                    ScopeHistoryStatistics preceding;
                    summaries[entry.Key]=summaries.TryGetValue(entry.Key,out preceding)
                        ?ScopeHistoryStatistics.Merge(preceding,entry.Value):entry.Value;
                }
            }
            Statistics=new ReadOnlyDictionary<int,ScopeHistoryStatistics>(summaries);
            if(HasData) Resolution=new ScopeHistoryResolution(this);
        }

        public ScopeHistoryBands RangeBands(int channel)
        {
            return new ScopeHistoryBands(this,channel);
        }
    }
}
