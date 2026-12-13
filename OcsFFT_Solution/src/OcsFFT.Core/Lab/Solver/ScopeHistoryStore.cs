using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// Single-owner bounded receiver history. Recent intervals remain fine;
    /// pairs of older intervals are promoted to coarser immutable buckets.
    /// Storage grows logarithmically in represented interval count, never with
    /// wall time. Exhausting the top level evicts the oldest represented data.
    /// </summary>
    public sealed class ScopeHistoryStore
    {
        private readonly int _bucketsPerLevel;
        private readonly Queue<ScopeHistoryBucket>[] _levels;
        private Dictionary<int,double> _previous;
        private double _previousTime;
        private long _acceptedPoints;
        private long _discardedIntervals;
        public int MaximumBucketCount { get { return _levels.Length*_bucketsPerLevel; } }
        public long AcceptedPoints { get { return _acceptedPoints; } }
        public long DiscardedIntervals { get { return _discardedIntervals; } }

        public ScopeHistoryStore(int bucketsPerLevel=64,int levelCount=20)
        {
            if(bucketsPerLevel<4||bucketsPerLevel>256||levelCount<2||levelCount>32)
                throw new ArgumentException("History requires 4..256 buckets per level and 2..32 levels.");
            _bucketsPerLevel=bucketsPerLevel;
            _levels=new Queue<ScopeHistoryBucket>[levelCount];
            for(int i=0;i<levelCount;i++) _levels[i]=new Queue<ScopeHistoryBucket>(bucketsPerLevel+1);
        }

        public void Append(double acceptedSeconds,IReadOnlyDictionary<int,double> receiverValues)
        {
            if(!double.IsFinite(acceptedSeconds)||acceptedSeconds<0)
                throw new ArgumentException("History time must be finite nonnegative physical seconds.");
            ScopeHistoryBucket.ValidateChannels(receiverValues);
            var current=new Dictionary<int,double>(receiverValues.Count);
            foreach(var value in receiverValues) current.Add(value.Key,value.Value);
            if(_previous==null)
            {
                _previous=current;
                _previousTime=acceptedSeconds;
                _acceptedPoints=1;
                return;
            }
            // Construct and validate before any retention or clock mutation.
            var bucket=ScopeHistoryBucket.Segment(_previousTime,acceptedSeconds,_previous,current);
            if(_acceptedPoints==long.MaxValue) throw new InvalidOperationException("History sample counter exhausted.");
            Promote(0,bucket);
            _previous=current;
            _previousTime=acceptedSeconds;
            _acceptedPoints++;
        }

        private void Promote(int level,ScopeHistoryBucket bucket)
        {
            var queue=_levels[level];
            queue.Enqueue(bucket);
            if(queue.Count<=_bucketsPerLevel) return;
            var first=queue.Dequeue();
            var second=queue.Dequeue();
            if(level+1==_levels.Length)
            {
                _discardedIntervals=checked(_discardedIntervals+first.IntervalCount+second.IntervalCount);
                return;
            }
            Promote(level+1,ScopeHistoryBucket.Merge(first,second));
        }

        public ScopeHistorySnapshot Snapshot()
        {
            var buckets=new List<ScopeHistoryBucket>(MaximumBucketCount);
            foreach(var level in _levels) foreach(var bucket in level) buckets.Add(bucket);
            buckets.Sort((a,b)=>a.StartSeconds.CompareTo(b.StartSeconds));
            return new ScopeHistorySnapshot(buckets,_acceptedPoints,_discardedIntervals,MaximumBucketCount);
        }
    }
}
