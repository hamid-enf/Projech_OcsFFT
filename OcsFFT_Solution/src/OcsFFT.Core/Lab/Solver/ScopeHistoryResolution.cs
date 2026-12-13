using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeHistoryReceiverValidity
    {
        Supported,
        MissingChannel,
        NoiseUndersampled,
        BandwidthUndersampled
    }

    public sealed class ScopeHistoryReceiverCheck
    {
        public int Channel { get; }
        public ScopeHistoryReceiverValidity Validity { get; }
        public double MaximumAcceptedStepSeconds { get; }
        public double? RequiredMaximumStepSeconds { get; }
        public bool IsSupported { get { return Validity==ScopeHistoryReceiverValidity.Supported; } }

        internal ScopeHistoryReceiverCheck(int channel,ScopeHistoryReceiverValidity validity,double maximumStep,double? required)
        {
            Channel=channel;
            Validity=validity;
            MaximumAcceptedStepSeconds=maximumStep;
            RequiredMaximumStepSeconds=required;
        }
    }

    /// <summary>
    /// Resolution is a property of the entire selected history, not just the
    /// recent raw ring. A previously coarse interval cannot become adequately
    /// sampled when a later solver step is reduced. No effective sample rate
    /// is assigned to these nonuniform, possibly compressed intervals.
    /// </summary>
    public sealed class ScopeHistoryResolution
    {
        public int BucketCount { get; }
        public int CoarsenedBucketCount { get; }
        public long AcceptedIntervalCount { get; }
        public long LargestBucketIntervalCount { get; }
        public long DiscardedIntervalCount { get; }
        public double MinimumBucketDurationSeconds { get; }
        public double MaximumBucketDurationSeconds { get; }
        public double MinimumAcceptedStepSeconds { get; }
        public double MaximumAcceptedStepSeconds { get; }
        public double RequestedDurationSeconds { get; }
        public double ActualDurationSeconds { get; }
        public double CoveredRequestedDurationSeconds { get; }
        public double MissingLeadingDurationSeconds { get; }
        public double MissingTrailingDurationSeconds { get; }
        public double ExtraLeadingDurationSeconds { get; }
        public double ExtraTrailingDurationSeconds { get; }
        public double RequestedCoverageFraction { get; }
        public bool IsCompressed { get { return CoarsenedBucketCount>0; } }
        public bool CoversRequestedWindow { get { return MissingLeadingDurationSeconds==0&&MissingTrailingDurationSeconds==0; } }
        public bool ExactlyMatchesRequestedWindow
        {
            get { return CoversRequestedWindow&&ExtraLeadingDurationSeconds==0&&ExtraTrailingDurationSeconds==0; }
        }

        public ScopeHistoryResolution(ScopeHistoryWindow window)
        {
            if(window==null||!window.HasData)
                throw new ArgumentException("A retained history resolution report needs a nonempty window.");
            BucketCount=window.Buckets.Count;
            DiscardedIntervalCount=window.DiscardedIntervals;
            RequestedDurationSeconds=window.RequestedEndSeconds-window.RequestedStartSeconds;
            ActualDurationSeconds=window.EndSeconds-window.StartSeconds;
            if(!double.IsFinite(RequestedDurationSeconds)||RequestedDurationSeconds<=0)
                throw new ArgumentException("Requested history duration must be representable and positive.");
            double intersectionStart=Math.Max(window.StartSeconds,window.RequestedStartSeconds);
            double intersectionEnd=Math.Min(window.EndSeconds,window.RequestedEndSeconds);
            CoveredRequestedDurationSeconds=Math.Max(0,intersectionEnd-intersectionStart);
            RequestedCoverageFraction=Math.Clamp(CoveredRequestedDurationSeconds/RequestedDurationSeconds,0,1);
            MissingLeadingDurationSeconds=Math.Max(0,Math.Min(window.RequestedEndSeconds,window.StartSeconds)-window.RequestedStartSeconds);
            MissingTrailingDurationSeconds=Math.Max(0,window.RequestedEndSeconds-Math.Max(window.RequestedStartSeconds,window.EndSeconds));
            ExtraLeadingDurationSeconds=Math.Max(0,window.RequestedStartSeconds-window.StartSeconds);
            ExtraTrailingDurationSeconds=Math.Max(0,window.EndSeconds-window.RequestedEndSeconds);
            double smallestBucket=double.PositiveInfinity;
            double largestBucket=0;
            double smallestStep=double.PositiveInfinity;
            double largestStep=0;
            long intervalCount=0;
            long largestCount=0;
            int coarsenedCount=0;
            foreach(var bucket in window.Buckets)
            {
                double duration=bucket.EndSeconds-bucket.StartSeconds;
                smallestBucket=Math.Min(smallestBucket,duration);
                largestBucket=Math.Max(largestBucket,duration);
                intervalCount=checked(intervalCount+bucket.IntervalCount);
                largestCount=Math.Max(largestCount,bucket.IntervalCount);
                if(bucket.IntervalCount>1) coarsenedCount++;
                // Channel alignment is guaranteed by ScopeHistoryBucket.
                // Every channel nevertheless carries its own accepted-step
                // extrema so exported per-channel evidence is self-contained.
                foreach(var statistics in bucket.Channels.Values)
                {
                    smallestStep=Math.Min(smallestStep,statistics.MinimumAcceptedStepSeconds);
                    largestStep=Math.Max(largestStep,statistics.MaximumAcceptedStepSeconds);
                }
            }
            MinimumBucketDurationSeconds=smallestBucket;
            MaximumBucketDurationSeconds=largestBucket;
            MinimumAcceptedStepSeconds=smallestStep;
            MaximumAcceptedStepSeconds=largestStep;
            AcceptedIntervalCount=intervalCount;
            LargestBucketIntervalCount=largestCount;
            CoarsenedBucketCount=coarsenedCount;
        }

        public static ScopeHistoryReceiverCheck CheckReceiver(ScopeHistoryWindow window,int channel,ScopeChannelSettings settings)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            if(channel<1||channel>4) throw new ArgumentOutOfRangeException(nameof(channel));
            ScopeHistoryStatistics statistics;
            if(window==null||!window.Statistics.TryGetValue(channel,out statistics))
                return new ScopeHistoryReceiverCheck(channel,ScopeHistoryReceiverValidity.MissingChannel,double.NaN,null);
            double maximumStep=statistics.MaximumAcceptedStepSeconds;
            if(settings.ReceiverNoiseRmsVolts>0)
            {
                double required=1/(20*settings.NoiseKnotRateHz);
                if(maximumStep>required*(1+1e-9))
                    return new ScopeHistoryReceiverCheck(channel,ScopeHistoryReceiverValidity.NoiseUndersampled,maximumStep,required);
            }
            if(settings.ReceiverBandwidthHz>0)
            {
                double required=1/(20*settings.ReceiverBandwidthHz);
                if(maximumStep>required*(1+1e-9))
                    return new ScopeHistoryReceiverCheck(channel,ScopeHistoryReceiverValidity.BandwidthUndersampled,maximumStep,required);
            }
            return new ScopeHistoryReceiverCheck(channel,ScopeHistoryReceiverValidity.Supported,maximumStep,null);
        }

        public static IReadOnlyList<ScopeHistoryReceiverCheck> CheckVisibleReceivers(ScopeHistoryWindow window,BenchOscilloscope scope)
        {
            if(scope==null) throw new ArgumentNullException(nameof(scope));
            var checks=new List<ScopeHistoryReceiverCheck>();
            foreach(var channel in scope.Channels)
                if(channel.Settings.Enabled&&channel.Tip.HasValue)
                    checks.Add(CheckReceiver(window,channel.Number,channel.Settings));
            return checks.AsReadOnly();
        }
    }
}
