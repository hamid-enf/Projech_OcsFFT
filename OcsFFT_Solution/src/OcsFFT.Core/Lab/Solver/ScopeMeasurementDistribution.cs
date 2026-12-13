using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Descriptive spread of finite nonnegative measurement values.
    /// Standard deviation is population spread, not calibrated uncertainty.</summary>
    public sealed class ScopeMeasurementDistribution
    {
        public int Count { get; }
        public double? Minimum { get; }
        public double? Maximum { get; }
        public double? Mean { get; }
        public double? Median { get; }
        public double? PopulationStandardDeviation { get; }

        internal ScopeMeasurementDistribution(IList<double> values)
        {
            if(values==null) throw new ArgumentNullException(nameof(values));
            Count=values.Count;
            if(Count==0) return;
            var sorted=new double[Count];
            double scale=0;
            for(int i=0;i<Count;i++)
            {
                double value=values[i];
                if(!double.IsFinite(value)||value<0)
                    throw new ArgumentException("Measurement distribution values must be finite and nonnegative.");
                sorted[i]=value;
                scale=Math.Max(scale,value);
            }
            Array.Sort(sorted);
            Minimum=sorted[0];
            Maximum=sorted[Count-1];
            Median=Count%2==1?sorted[Count/2]:sorted[Count/2-1]/2+sorted[Count/2]/2;
            if(scale==0)
            {
                Mean=0;
                PopulationStandardDeviation=0;
                return;
            }
            double normalizedMean=0;
            foreach(double value in sorted) normalizedMean+=value/scale/Count;
            normalizedMean=Math.Clamp(normalizedMean,0,1);
            double variance=0;
            foreach(double value in sorted)
            {
                double difference=value/scale-normalizedMean;
                variance+=difference*difference/Count;
            }
            Mean=normalizedMean*scale;
            PopulationStandardDeviation=Math.Sqrt(Math.Clamp(variance,0,1))*scale;
        }
    }

    public sealed class ScopeSignalCycle
    {
        public double StartSeconds { get; }
        public double FallingMiddleSeconds { get; }
        public double EndSeconds { get; }
        public double PeriodSeconds { get { return EndSeconds-StartSeconds; } }
        public double HighSeconds { get { return FallingMiddleSeconds-StartSeconds; } }
        public double LowSeconds { get { return EndSeconds-FallingMiddleSeconds; } }
        public double HighDutyFraction { get { return Math.Clamp(HighSeconds/PeriodSeconds,0,1); } }
        public double MaximumAcceptedStepSeconds { get; }
        public double MaximumCrossingBracketSeconds { get; }
        public bool MeetsTemporalResolution { get; }

        internal ScopeSignalCycle(ScopeSignalTransition rising,ScopeSignalTransition falling,ScopeSignalTransition nextRising,
            double maximumStep,int minimumSamplesPerPeriod)
        {
            if(rising.Direction!=ScopeSignalDirection.Rising||falling.Direction!=ScopeSignalDirection.Falling
                ||nextRising.Direction!=ScopeSignalDirection.Rising||rising.MiddleSeconds>=falling.MiddleSeconds
                ||falling.MiddleSeconds>=nextRising.MiddleSeconds)
                throw new ArgumentException("A complete cycle requires chronological rising/falling/rising excursions.");
            StartSeconds=rising.MiddleSeconds;
            FallingMiddleSeconds=falling.MiddleSeconds;
            EndSeconds=nextRising.MiddleSeconds;
            MaximumAcceptedStepSeconds=maximumStep;
            MaximumCrossingBracketSeconds=Math.Max(rising.MiddleBracketEndSeconds-rising.MiddleBracketStartSeconds,
                Math.Max(falling.MiddleBracketEndSeconds-falling.MiddleBracketStartSeconds,
                    nextRising.MiddleBracketEndSeconds-nextRising.MiddleBracketStartSeconds));
            MeetsTemporalResolution=maximumStep<=PeriodSeconds/minimumSamplesPerPeriod*(1+1e-9);
        }
    }
}
