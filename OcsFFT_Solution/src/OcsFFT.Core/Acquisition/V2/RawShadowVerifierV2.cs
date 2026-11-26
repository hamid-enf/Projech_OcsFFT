using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum RawShadowResultV2 { Match, Mismatch, Unavailable }

    /// <summary>Result of comparing one bounded, contiguous raw window against
    /// the reduced pixel buckets. An incomplete reduced bucket is unavailable,
    /// never a match. A match is only equality of the checked statistics, not a
    /// byte-level integrity check, physical source witness, or whole-run proof.</summary>
    public readonly struct RawShadowComparisonV2
    {
        public readonly RawShadowResultV2 Result;
        public readonly int Channel, Bucket;
        public RawShadowComparisonV2(RawShadowResultV2 result,int channel=-1,int bucket=-1)
        { Result=result;Channel=channel;Bucket=bucket; }
    }

    public static class RawShadowFoldV2
    {
        /// <summary>Independently scalar-fold raw codes, without using reducer
        /// kernels. Window and display must be exclusively owned by this caller.
        /// Every bucket must have full coverage before any match is reported.</summary>
        public static RawShadowComparisonV2 Compare(RawSampleWindowV2 raw,IRawDisplayFrameV2 display)
        {
            if(raw==null || display==null || raw.Count==0 || display.Count<=0 ||
                display.Count>raw.Count || display.Channels==null || display.Buckets==null ||
                display.Channels.Length!=raw.ChannelCount || display.Buckets.Length!=raw.ChannelCount)
                return new RawShadowComparisonV2(RawShadowResultV2.Unavailable);
            int pixels=display.Count,count=raw.Count;
            for(int c=0;c<raw.ChannelCount;c++)
            {
                if(display.Channels[c]!=raw.GetChannel(c) || display.Buckets[c]==null || display.Buckets[c].Length<pixels)
                    return new RawShadowComparisonV2(RawShadowResultV2.Mismatch,raw.GetChannel(c),-1);
                for(int p=0;p<pixels;p++)
                {
                    int a=(int)((long)count*p/pixels),b=(int)((long)count*(p+1)/pixels);
                    var bucket=display.Buckets[c][p];
                    if(bucket.First!=raw.First+(ulong)a || bucket.End!=raw.First+(ulong)b)
                        return new RawShadowComparisonV2(RawShadowResultV2.Mismatch,raw.GetChannel(c),p);
                    if(bucket.Count!=b-a) return new RawShadowComparisonV2(RawShadowResultV2.Unavailable,raw.GetChannel(c),p);
                }
            }
            for(int c=0;c<raw.ChannelCount;c++)
            {
                var plane=raw.GetPlane(c);
                for(int p=0;p<pixels;p++)
                {
                    int a=(int)((long)count*p/pixels),b=(int)((long)count*(p+1)/pixels);
                    short min=short.MaxValue,max=short.MinValue;long sum=0;ulong squares=0;
                    for(int i=a;i<b;i++)
                    {
                        short v=raw.BytesPerSample==1 ? unchecked((sbyte)plane[i]) : BinaryPrimitives.ReadInt16LittleEndian(plane.Slice(i*2,2));
                        if(v<min)min=v;if(v>max)max=v;sum+=v;squares+=(ulong)((long)v*v);
                    }
                    var bucket=display.Buckets[c][p];
                    if(bucket.Min!=min || bucket.Max!=max || bucket.Sum!=sum || bucket.SumSquares!=squares)
                        return new RawShadowComparisonV2(RawShadowResultV2.Mismatch,raw.GetChannel(c),p);
                }
            }
            return new RawShadowComparisonV2(RawShadowResultV2.Match);
        }
    }

    public readonly struct RawShadowSnapshotV2
    {
        public readonly long Attempts,Matched,Mismatched,Unavailable,IdlePolls;
        public readonly ulong MatchedSamplesPerChannel;
        public readonly RawShadowResultV2 LastResult;
        public readonly ulong LastSequence,LastFirst,LastEnd;
        public readonly int LastSamples,FirstMismatchChannel,FirstMismatchBucket;
        public readonly ulong FirstMismatchSequence;
        public readonly double LastMilliseconds;
        public readonly bool HasAttempt;
        public readonly Exception Failure;
        internal RawShadowSnapshotV2(long attempts,long matched,long mismatched,long unavailable,long idle,
            ulong sequence,ulong first,ulong end,int samples,double ms,bool has,ulong badSequence,int badChannel,int badBucket,Exception failure,
            ulong matchedSamples,RawShadowResultV2 lastResult)
        {Attempts=attempts;Matched=matched;Mismatched=mismatched;Unavailable=unavailable;IdlePolls=idle;LastSequence=sequence;LastFirst=first;LastEnd=end;LastSamples=samples;LastMilliseconds=ms;HasAttempt=has;FirstMismatchSequence=badSequence;FirstMismatchChannel=badChannel;FirstMismatchBucket=badBucket;Failure=failure;MatchedSamplesPerChannel=matchedSamples;LastResult=lastResult;}
    }

    /// <summary>Optional independent low-frequency shadow worker. Each poll
    /// selects up to maxSamples at the end of the newest reduced frame, copies
    /// raw codes under a short native-store pin, then compares independently
    /// folded statistics against fine and full-window reduced queries. A first
    /// mismatch bucket of -2 identifies the full-window aggregate. Old/skipped frames
    /// are not checked. This can contend for a reduced-slot lock and does not
    /// have a hard wall-clock deadline. Stop before disposing either store.</summary>
    public sealed class RawShadowVerifierV2 : IDisposable
    {
        private readonly RawReducedStoreV2 _reduced;
        private readonly RawSampleWindowV2 _raw;
        private readonly RawReducedDisplayV2 _display,_aggregate;
        private readonly int _maxSamples,_pixels,_periodMilliseconds;
        private readonly object _gate=new object();
        private readonly ManualResetEvent _stop=new ManualResetEvent(false);
        private readonly Thread _thread;
        private long _attempts,_matched,_mismatched,_unavailable,_idle;
        private ulong _sequence,_first,_end,_badSequence,_matchedSamples;
        private RawShadowResultV2 _lastResult;
        private int _samples,_badChannel=-1,_badBucket=-1;
        private double _milliseconds;
        private bool _hasAttempt,_disposed;
        private Exception _failure;
        public RawShadowVerifierV2(RawSegmentStoreV2 store,RawReducedStoreV2 reduced,FrameSessionDescriptorV2 descriptor,
            int maxSamples=4096,int pixels=64,int periodMilliseconds=1000)
        {
            if(store==null)throw new ArgumentNullException("store");
            if(reduced==null)throw new ArgumentNullException("reduced");
            if(maxSamples<1 || maxSamples>65536 || pixels<1 || pixels>maxSamples || periodMilliseconds<1)
                throw new ArgumentException("Invalid shadow verification budget.");
            _reduced=reduced;_maxSamples=maxSamples;_pixels=pixels;_periodMilliseconds=periodMilliseconds;
            _raw=new RawSampleWindowV2(store,descriptor,descriptor.Request.ChannelMask,maxSamples);
            _display=new RawReducedDisplayV2(descriptor.Request.ChannelMask,pixels);
            _aggregate=new RawReducedDisplayV2(descriptor.Request.ChannelMask,1);
            _thread=new Thread(Run) {IsBackground=true,Name="ENF2 shadow verifier",Priority=ThreadPriority.BelowNormal};
            try {_thread.Start();}catch {_stop.Dispose();throw;}
        }
        private void Run()
        {
            try
            {
                bool hasPrevious=false;ulong previous=0;
                while(!_stop.WaitOne(_periodMilliseconds))
                {
                    FrameV2 f;
                    if(!_reduced.TryGetLatest(out f) || (hasPrevious && f.Sequence==previous))
                    {lock(_gate) {_idle=checked(_idle+1);}continue;}
                    previous=f.Sequence;hasPrevious=true;
                    long start=Stopwatch.GetTimestamp();int count=(int)Math.Min((ulong)_maxSamples,(ulong)f.Count);
                    ulong end=f.FirstSample+f.Count,first=end-(ulong)count;
                    var result=new RawShadowComparisonV2(RawShadowResultV2.Unavailable);
                    if(!f.IsGap && _raw.TryRead(f.Sequence,f.Sequence,first,end) &&
                        _reduced.TryBuild(_display,f.Sequence,f.Sequence,first,end,Math.Min(_pixels,count)))
                    {
                        result=RawShadowFoldV2.Compare(_raw,_display);
                        if(result.Result==RawShadowResultV2.Match)
                        {
                            // A single wider bucket exercises higher pyramid
                            // levels in addition to the fine pixel buckets.
                            if(!_reduced.TryBuild(_aggregate,f.Sequence,f.Sequence,first,end,1))
                                result=new RawShadowComparisonV2(RawShadowResultV2.Unavailable);
                            else {
                                result=RawShadowFoldV2.Compare(_raw,_aggregate);
                                if(result.Result==RawShadowResultV2.Mismatch)
                                    result=new RawShadowComparisonV2(result.Result,result.Channel,-2);
                            }
                        }
                    }
                    double elapsed=1000.0*(Stopwatch.GetTimestamp()-start)/Stopwatch.Frequency;
                    lock(_gate)
                    {
                        _attempts=checked(_attempts+1);
                        if(result.Result==RawShadowResultV2.Match)_matched=checked(_matched+1);
                        else if(result.Result==RawShadowResultV2.Unavailable)_unavailable=checked(_unavailable+1);
                        else {
                            if(_mismatched==0) {_badSequence=f.Sequence;_badChannel=result.Channel;_badBucket=result.Bucket;}
                            _mismatched=checked(_mismatched+1);
                        }
                        if(result.Result==RawShadowResultV2.Match)_matchedSamples=checked(_matchedSamples+(ulong)count);
                        _lastResult=result.Result;_sequence=f.Sequence;_first=first;_end=end;_samples=count;_milliseconds=elapsed;_hasAttempt=true;
                    }
                }
            }
            catch(Exception ex) {lock(_gate) {_failure=ex;}}
        }
        public RawShadowSnapshotV2 GetSnapshot()
        {
            lock(_gate) return new RawShadowSnapshotV2(_attempts,_matched,_mismatched,_unavailable,_idle,
                _sequence,_first,_end,_samples,_milliseconds,_hasAttempt,_badSequence,_badChannel,_badBucket,_failure,_matchedSamples,_lastResult);
        }
        /// <summary>False means a query is still active: keep both stores alive
        /// and retry. This cannot interrupt another thread holding a slot lock.</summary>
        public bool Stop(int timeoutMilliseconds)
        {
            if(timeoutMilliseconds< -1)throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            if(Thread.CurrentThread==_thread)throw new InvalidOperationException("Worker cannot join itself.");
            if(_disposed)return true;
            _stop.Set();return _thread.Join(timeoutMilliseconds);
        }
        public void Dispose()
        {
            if(_disposed)return;
            Stop(-1);_disposed=true;_stop.Dispose();
        }
    }
}
