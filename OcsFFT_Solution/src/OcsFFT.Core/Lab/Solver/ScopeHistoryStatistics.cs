using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// Immutable time-weighted statistics for a contiguous piecewise-linear
    /// receiver record. Normalized central moments avoid both V squared overflow
    /// and subtraction of nearly equal DC-dominated second moments.
    /// </summary>
    public sealed class ScopeHistoryStatistics
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public long IntervalCount { get; }
        public double MinimumAcceptedStepSeconds { get; }
        public double MaximumAcceptedStepSeconds { get; }
        public double FirstVolts { get; }
        public double LastVolts { get; }
        public double MinimumVolts { get; }
        public double MaximumVolts { get; }
        public double MinimumAtSeconds { get; }
        public double MaximumAtSeconds { get; }
        private readonly double _scale;
        private readonly double _mean;
        private readonly double _variance;

        public double MeanVolts { get { return _mean*_scale; } }
        public double RmsVolts
        {
            get { return Math.Sqrt(Math.Min(1,Math.Max(0,_variance+_mean*_mean)))*_scale; }
        }
        public double AcRmsVolts
        {
            get { return Math.Sqrt(Math.Min(1,Math.Max(0,_variance)))*_scale; }
        }
        public double PeakToPeakVolts { get { return MaximumVolts-MinimumVolts; } }
        public double IntegralVoltSeconds
        {
            get
            {
                double value=MeanVolts*DurationSeconds;
                return double.IsFinite(value)?value:double.NaN;
            }
        }

        private ScopeHistoryStatistics(double start,double end,long intervals,
            double first,double last,double minimum,double maximum,double minimumAt,double maximumAt,
            double scale,double mean,double variance,double minimumStep,double maximumStep)
        {
            StartSeconds=start;
            EndSeconds=end;
            IntervalCount=intervals;
            MinimumAcceptedStepSeconds=minimumStep;
            MaximumAcceptedStepSeconds=maximumStep;
            FirstVolts=first;
            LastVolts=last;
            MinimumVolts=minimum;
            MaximumVolts=maximum;
            MinimumAtSeconds=minimumAt;
            MaximumAtSeconds=maximumAt;
            _scale=scale;
            _mean=Math.Clamp(mean,-1,1);
            _variance=Math.Max(0,variance);
        }

        public static ScopeHistoryStatistics Segment(double start,double end,double first,double last)
        {
            ValidateInterval(start,end);
            if(!double.IsFinite(first)||!double.IsFinite(last))
                throw new ArgumentException("History voltages must be finite.");
            double scale=Math.Max(Math.Abs(first),Math.Abs(last));
            double a=scale==0?0:first/scale;
            double b=scale==0?0:last/scale;
            double difference=b-a;
            return new ScopeHistoryStatistics(start,end,1,first,last,Math.Min(first,last),Math.Max(first,last),
                first<=last?start:end,first>=last?start:end,scale,(a+b)*.5,difference*difference/12,end-start,end-start);
        }

        public static ScopeHistoryStatistics Merge(ScopeHistoryStatistics left,ScopeHistoryStatistics right)
        {
            if(left==null||right==null) throw new ArgumentNullException();
            if(left.EndSeconds!=right.StartSeconds||left.LastVolts!=right.FirstVolts)
                throw new ArgumentException("Only contiguous history with the same shared boundary sample can merge.");
            ValidateInterval(left.StartSeconds,right.EndSeconds);
            double duration=right.EndSeconds-left.StartSeconds;
            double wl=left.DurationSeconds/duration;
            double wr=right.DurationSeconds/duration;
            double scale=Math.Max(left._scale,right._scale);
            double sl=scale==0?0:left._scale/scale;
            double sr=scale==0?0:right._scale/scale;
            double ml=left._mean*sl;
            double mr=right._mean*sr;
            double delta=mr-ml;
            double mean=ml*wl+mr*wr;
            double variance=left._variance*sl*sl*wl+right._variance*sr*sr*wr+delta*delta*wl*wr;
            bool leftMinimum=left.MinimumVolts<=right.MinimumVolts;
            bool leftMaximum=left.MaximumVolts>=right.MaximumVolts;
            return new ScopeHistoryStatistics(left.StartSeconds,right.EndSeconds,checked(left.IntervalCount+right.IntervalCount),
                left.FirstVolts,right.LastVolts,
                leftMinimum?left.MinimumVolts:right.MinimumVolts,
                leftMaximum?left.MaximumVolts:right.MaximumVolts,
                leftMinimum?left.MinimumAtSeconds:right.MinimumAtSeconds,
                leftMaximum?left.MaximumAtSeconds:right.MaximumAtSeconds,
                scale,mean,variance,
                Math.Min(left.MinimumAcceptedStepSeconds,right.MinimumAcceptedStepSeconds),
                Math.Max(left.MaximumAcceptedStepSeconds,right.MaximumAcceptedStepSeconds));
        }

        private static void ValidateInterval(double start,double end)
        {
            if(!double.IsFinite(start)||!double.IsFinite(end)||end<=start||!double.IsFinite(end-start))
                throw new ArgumentException("History needs an increasing, representable finite interval.");
        }
    }
}
