using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// One contiguous interval shared by all attached receiver channels. A bucket
    /// stores moments and real extrema, never a replacement uniformly sampled
    /// waveform. It contains no circuit state and cannot feed back into a solve.
    /// </summary>
    public sealed class ScopeHistoryBucket
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public long IntervalCount { get; }
        public IReadOnlyDictionary<int,ScopeHistoryStatistics> Channels { get; }

        private ScopeHistoryBucket(Dictionary<int,ScopeHistoryStatistics> channels)
        {
            if(channels.Count==0) throw new ArgumentException("A history bucket requires an attached receiver.");
            bool first=true;
            foreach(var entry in channels)
            {
                if(first)
                {
                    StartSeconds=entry.Value.StartSeconds;
                    EndSeconds=entry.Value.EndSeconds;
                    IntervalCount=entry.Value.IntervalCount;
                    first=false;
                }
                else if(entry.Value.StartSeconds!=StartSeconds||entry.Value.EndSeconds!=EndSeconds||entry.Value.IntervalCount!=IntervalCount)
                    throw new ArgumentException("All history channels must share accepted sample intervals.");
            }
            Channels=new ReadOnlyDictionary<int,ScopeHistoryStatistics>(channels);
        }

        public static ScopeHistoryBucket Segment(double start,double end,
            IReadOnlyDictionary<int,double> previous,IReadOnlyDictionary<int,double> current)
        {
            ValidateChannels(previous);
            ValidateChannels(current);
            if(previous.Count!=current.Count) throw new ArgumentException("History channel topology changed without a new session.");
            var summaries=new Dictionary<int,ScopeHistoryStatistics>(current.Count);
            foreach(var entry in current)
            {
                double before;
                if(!previous.TryGetValue(entry.Key,out before))
                    throw new ArgumentException("History channel topology changed without a new session.");
                summaries.Add(entry.Key,ScopeHistoryStatistics.Segment(start,end,before,entry.Value));
            }
            return new ScopeHistoryBucket(summaries);
        }

        public static ScopeHistoryBucket Merge(ScopeHistoryBucket left,ScopeHistoryBucket right)
        {
            if(left==null||right==null) throw new ArgumentNullException();
            if(left.EndSeconds!=right.StartSeconds||left.Channels.Count!=right.Channels.Count)
                throw new ArgumentException("History compaction cannot bridge an unsolved time gap or channel change.");
            var channels=new Dictionary<int,ScopeHistoryStatistics>(left.Channels.Count);
            foreach(var entry in left.Channels)
            {
                ScopeHistoryStatistics following;
                if(!right.Channels.TryGetValue(entry.Key,out following))
                    throw new ArgumentException("History channel sets differ.");
                channels.Add(entry.Key,ScopeHistoryStatistics.Merge(entry.Value,following));
            }
            return new ScopeHistoryBucket(channels);
        }

        internal static void ValidateChannels(IReadOnlyDictionary<int,double> channels)
        {
            if(channels==null||channels.Count==0||channels.Count>4)
                throw new ArgumentException("History needs one to four attached receiver channels.");
            foreach(var entry in channels)
                if(entry.Key<1||entry.Key>4||!double.IsFinite(entry.Value))
                    throw new ArgumentException("History channel identity/voltage is invalid.");
        }
    }
}
