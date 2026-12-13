using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeSignalPeriodStatus
    {
        Accepted,
        InsufficientCompleteCycles,
        UnderresolvedCycles,
        NonstationaryPeriods,
        UnrepresentableFrequency
    }

    /// <summary>Period and pulse analysis of complete hysteretic excursions.
    /// The observed period spread is not receiver jitter calibration. These
    /// measurements cannot detect hidden aliasing in the original raw record.</summary>
    public sealed class ScopeSignalPeriodAnalysis
    {
        public ScopeSignalPeriodStatus Status { get; }
        public string Detail { get; }
        public IReadOnlyList<ScopeSignalCycle> Cycles { get; }
        public ScopeMeasurementDistribution PeriodsSeconds { get; }
        public ScopeMeasurementDistribution HighWidthsSeconds { get; }
        public ScopeMeasurementDistribution LowWidthsSeconds { get; }
        public ScopeMeasurementDistribution HighDutyFractions { get; }
        public ScopeMeasurementDistribution RiseTimesSeconds { get; }
        public ScopeMeasurementDistribution FallTimesSeconds { get; }
        public int UnderresolvedCycleCount { get; }
        public int UnderresolvedTransitionCount { get; }
        public double? FrequencyHz { get; }
        public double? MaximumRelativePeriodDeviation { get; }
        public bool HasAcceptedFrequency { get { return Status==ScopeSignalPeriodStatus.Accepted; } }

        internal ScopeSignalPeriodAnalysis(ReadOnlySpan<double> time,IReadOnlyList<ScopeSignalTransition> transitions,
            ScopeSignalAnalysisSettings settings)
        {
            var cycles=new List<ScopeSignalCycle>();
            var periods=new List<double>();
            var highWidths=new List<double>();
            var lowWidths=new List<double>();
            var duties=new List<double>();
            var riseTimes=new List<double>();
            var fallTimes=new List<double>();
            int underresolvedTransitions=0;
            int underresolvedCycles=0;
            foreach(var transition in transitions)
            {
                if(transition.HasResolvedDuration)
                {
                    if(transition.Direction==ScopeSignalDirection.Rising) riseTimes.Add(transition.DurationSeconds);
                    else fallTimes.Add(transition.DurationSeconds);
                }
                else underresolvedTransitions++;
            }
            for(int i=0;i+2<transitions.Count;i++)
            {
                var a=transitions[i];
                var b=transitions[i+1];
                var c=transitions[i+2];
                if(a.Direction!=ScopeSignalDirection.Rising||b.Direction!=ScopeSignalDirection.Falling||c.Direction!=ScopeSignalDirection.Rising)
                    continue;
                if(a.MiddleSeconds>=b.MiddleSeconds||b.MiddleSeconds>=c.MiddleSeconds) continue;
                double maximumStep=0;
                // The bracket interval is inspected, not an average record
                // rate; adaptive steps may be coarse only near one edge.
                int first=Math.Max(1,a.FirstSampleIndex+1);
                int last=Math.Min(time.Length-1,c.LastSampleIndex);
                for(int j=first;j<=last;j++) maximumStep=Math.Max(maximumStep,time[j]-time[j-1]);
                var cycle=new ScopeSignalCycle(a,b,c,maximumStep,settings.MinimumSamplesPerPeriod);
                cycles.Add(cycle);
                periods.Add(cycle.PeriodSeconds);
                highWidths.Add(cycle.HighSeconds);
                lowWidths.Add(cycle.LowSeconds);
                duties.Add(cycle.HighDutyFraction);
                if(!cycle.MeetsTemporalResolution) underresolvedCycles++;
            }
            Cycles=cycles.AsReadOnly();
            UnderresolvedTransitionCount=underresolvedTransitions;
            UnderresolvedCycleCount=underresolvedCycles;
            PeriodsSeconds=new ScopeMeasurementDistribution(periods);
            HighWidthsSeconds=new ScopeMeasurementDistribution(highWidths);
            LowWidthsSeconds=new ScopeMeasurementDistribution(lowWidths);
            HighDutyFractions=new ScopeMeasurementDistribution(duties);
            RiseTimesSeconds=new ScopeMeasurementDistribution(riseTimes);
            FallTimesSeconds=new ScopeMeasurementDistribution(fallTimes);
            if(cycles.Count<settings.MinimumCompletePeriods)
            {
                Status=ScopeSignalPeriodStatus.InsufficientCompleteCycles;
                Detail="Need at least "+settings.MinimumCompletePeriods+" complete rising/falling/rising cycles; incomplete boundary pulses are excluded.";
                return;
            }
            if(UnderresolvedCycleCount>0)
            {
                Status=ScopeSignalPeriodStatus.UnderresolvedCycles;
                Detail="At least one complete cycle has an accepted integration gap larger than period / "+settings.MinimumSamplesPerPeriod+". A frequency value is withheld.";
                return;
            }
            double median=PeriodsSeconds.Median.Value;
            double deviation=0;
            foreach(double period in periods) deviation=Math.Max(deviation,Math.Abs(period/median-1));
            MaximumRelativePeriodDeviation=deviation;
            if(deviation>settings.MaximumPeriodDeviationFraction)
            {
                Status=ScopeSignalPeriodStatus.NonstationaryPeriods;
                Detail="Complete periods are not stationary within the selected deviation limit. Inspect widths/periods instead of treating this as one frequency.";
                return;
            }
            double frequency=1/median;
            if(!double.IsFinite(frequency)||frequency<=0)
            {
                Status=ScopeSignalPeriodStatus.UnrepresentableFrequency;
                Detail="Observed median period cannot be represented as a finite positive frequency.";
                return;
            }
            FrequencyHz=frequency;
            Status=ScopeSignalPeriodStatus.Accepted;
            Detail="Median of resolved complete hysteretic cycles; not a calibrated frequency or proof of analogue bandwidth. Pulse widths are measured at the middle threshold.";
        }
    }
}
