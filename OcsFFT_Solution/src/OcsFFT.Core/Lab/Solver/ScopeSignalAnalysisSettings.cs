using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Analysis is read-only postprocessing of raw receiver samples.
    /// Thresholds never change acquisition, the trigger, receiver or solver.</summary>
    public sealed class ScopeSignalAnalysisSettings
    {
        public double LowerFraction { get; }
        public double MiddleFraction { get; }
        public double UpperFraction { get; }
        public double MinimumExcursionVolts { get; }
        public int MinimumCompletePeriods { get; }
        public int MinimumSamplesPerPeriod { get; }
        public double MaximumPeriodDeviationFraction { get; }
        public double? ReferenceLowVolts { get; }
        public double? ReferenceHighVolts { get; }
        public bool UsesExplicitLevels { get { return ReferenceLowVolts.HasValue; } }
        public static ScopeSignalAnalysisSettings Default { get; }=new ScopeSignalAnalysisSettings();

        public ScopeSignalAnalysisSettings(double lowerFraction=.1,double middleFraction=.5,double upperFraction=.9,
            double minimumExcursionVolts=1e-9,int minimumCompletePeriods=2,int minimumSamplesPerPeriod=20,
            double maximumPeriodDeviationFraction=.1,double? referenceLowVolts=null,double? referenceHighVolts=null)
        {
            if(!double.IsFinite(lowerFraction)||!double.IsFinite(middleFraction)||!double.IsFinite(upperFraction)
                ||lowerFraction<=0||middleFraction<=lowerFraction||upperFraction<=middleFraction||upperFraction>=1)
                throw new ArgumentException("Analysis thresholds require 0 < low < middle < high < 1.");
            if(!double.IsFinite(minimumExcursionVolts)||minimumExcursionVolts<=0)
                throw new ArgumentException("Analysis excursion floor must be finite and positive.");
            if(minimumCompletePeriods<2||minimumCompletePeriods>10000||minimumSamplesPerPeriod<4||minimumSamplesPerPeriod>10000)
                throw new ArgumentException("Analysis requires 2..10000 complete periods and 4..10000 samples per period.");
            if(!double.IsFinite(maximumPeriodDeviationFraction)||maximumPeriodDeviationFraction<=0||maximumPeriodDeviationFraction>1)
                throw new ArgumentException("Allowed period deviation must be a finite fraction in (0,1].");
            if(referenceLowVolts.HasValue!=referenceHighVolts.HasValue)
                throw new ArgumentException("Explicit low and high references must be supplied together.");
            if(referenceLowVolts.HasValue&&(!double.IsFinite(referenceLowVolts.Value)||!double.IsFinite(referenceHighVolts.Value)
                ||referenceHighVolts.Value<=referenceLowVolts.Value))
                throw new ArgumentException("Explicit receiver reference voltages must be finite and increasing.");
            LowerFraction=lowerFraction;
            MiddleFraction=middleFraction;
            UpperFraction=upperFraction;
            MinimumExcursionVolts=minimumExcursionVolts;
            MinimumCompletePeriods=minimumCompletePeriods;
            MinimumSamplesPerPeriod=minimumSamplesPerPeriod;
            MaximumPeriodDeviationFraction=maximumPeriodDeviationFraction;
            ReferenceLowVolts=referenceLowVolts;
            ReferenceHighVolts=referenceHighVolts;
        }
    }
}
