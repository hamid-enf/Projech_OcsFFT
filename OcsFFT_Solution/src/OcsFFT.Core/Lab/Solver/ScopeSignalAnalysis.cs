using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeSignalExcursionStatus
    {
        Available,
        BelowExcursionFloor,
        UnrepresentableThresholds
    }

    /// <summary>Immutable analysis product of one raw receiver record. It has
    /// no constructor accepting a compressed envelope or retained buckets.</summary>
    public sealed class ScopeSignalAnalysis
    {
        public ScopeSignalAnalysisSettings Settings { get; }
        public ScopeRawRecordStatistics Statistics { get; }
        public ScopeSignalExcursionStatus ExcursionStatus { get; }
        public double ReferenceLowVolts { get; }
        public double ReferenceHighVolts { get; }
        public double? LowerThresholdVolts { get; }
        public double? MiddleThresholdVolts { get; }
        public double? UpperThresholdVolts { get; }
        public IReadOnlyList<ScopeSignalTransition> Transitions { get; }
        public ScopeSignalPeriodAnalysis Periodic { get; }
        public string LevelBasis { get; }

        public ScopeSignalAnalysis(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,ScopeSignalAnalysisSettings settings=null)
        {
            Settings=settings??ScopeSignalAnalysisSettings.Default;
            Statistics=new ScopeRawRecordStatistics(time,voltage);
            ReferenceLowVolts=Settings.ReferenceLowVolts??Statistics.MinimumVolts;
            ReferenceHighVolts=Settings.ReferenceHighVolts??Statistics.MaximumVolts;
            LevelBasis=Settings.UsesExplicitLevels
                ?"Explicit receiver voltage references; fractions refer to the supplied low/high span."
                :"Observed raw-record extrema; thresholds are record-relative, not inferred logic rails or a settled final value.";
            double low=ReferenceLowVolts;
            double high=ReferenceHighVolts;
            double scale=Math.Max(Math.Abs(low),Math.Abs(high));
            bool enough=high>low&&scale>0&&(high/scale-low/scale)>=Settings.MinimumExcursionVolts/scale;
            IReadOnlyList<ScopeSignalTransition> transitions;
            if(!enough)
            {
                ExcursionStatus=ScopeSignalExcursionStatus.BelowExcursionFloor;
                transitions=Array.Empty<ScopeSignalTransition>();
            }
            else
            {
                double lower=Blend(low,high,Settings.LowerFraction);
                double middle=Blend(low,high,Settings.MiddleFraction);
                double upper=Blend(low,high,Settings.UpperFraction);
                if(!(lower<middle&&middle<upper))
                {
                    ExcursionStatus=ScopeSignalExcursionStatus.UnrepresentableThresholds;
                    transitions=Array.Empty<ScopeSignalTransition>();
                }
                else
                {
                    ExcursionStatus=ScopeSignalExcursionStatus.Available;
                    LowerThresholdVolts=lower;
                    MiddleThresholdVolts=middle;
                    UpperThresholdVolts=upper;
                    transitions=ScopeSignalTransitionDetector.Detect(time,voltage,lower,middle,upper);
                }
            }
            Transitions=transitions;
            Periodic=new ScopeSignalPeriodAnalysis(time,transitions,Settings);
        }

        public static ScopeSignalAnalysis FromFrame(ScopeFrame frame,int channel,ScopeSignalAnalysisSettings settings=null)
        {
            if(frame==null||!frame.Ok) throw new ArgumentException("Raw signal analysis requires a valid capture.");
            if(frame.IsHistorySummary) throw new ArgumentException("Compressed peak history cannot establish edges, periods or pulse widths. Zoom in for a raw capture.");
            foreach(var trace in frame.Traces)
                if(trace.Channel==channel)
                    return settings==null?trace.Analysis:new ScopeSignalAnalysis(frame.TimeSpan,trace.SampleSpan,settings);
            throw new ArgumentException("The requested channel is not present in the captured raw frame.");
        }

        private static double Blend(double low,double high,double fraction)
        {
            // A convex combination stays within finite endpoint bounds even
            // when subtracting the endpoints directly would overflow.
            return low*(1-fraction)+high*fraction;
        }
    }
}
