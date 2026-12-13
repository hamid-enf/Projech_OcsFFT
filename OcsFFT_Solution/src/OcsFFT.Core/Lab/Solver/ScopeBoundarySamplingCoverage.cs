using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Time coverage of original selected sample spans. This does not
    /// infer sub-step electrical response or resample the central event gap.</summary>
    public sealed class ScopeBoundarySamplingCoverage
    {
        public double RequestedBeforeSeconds { get; }
        public double RequestedAfterSeconds { get; }
        public double LeftIntegratedDurationSeconds { get; }
        public double RightIntegratedDurationSeconds { get; }
        public double LeftIntegratedFractionOfRequestedBefore { get; }
        public double RightIntegratedFractionOfRequestedAfter { get; }
        public double? LastLeftInclusiveSampleRelativeSeconds { get; }
        public double? FirstStrictlyLaterSampleRelativeSeconds { get; }
        public double? ExcludedCentralGapSeconds { get; }
        public double? LargestSelectedRawIntervalSeconds { get; }
        public bool HasStoredExactBoundarySample { get; }
        public bool HasTwoSamplesOnEachSide { get; }
        public bool HasStoredLaterLawAcknowledgementInsideRequest { get; }
        public bool AcceptedLaterLawTimeInsideRetainedRequest { get; }
        public bool WholeRequestTimeRetained { get; }
        public string Interpretation { get; }="Fractions describe the duration between selected original samples divided by requested side duration; they are not confidence, accuracy or settling percentages. The left endpoint boundary sample, if present, belongs to left-inclusive statistics. The central gap is excluded from separate side moments. No minimum acceptable fraction or step size is invented for the circuit.";

        public ScopeBoundarySamplingCoverage(ScopeBoundaryNeighborhood report)
        {
            if(report==null) throw new ArgumentNullException(nameof(report));
            RequestedBeforeSeconds=report.Request.BeforeSeconds;
            RequestedAfterSeconds=report.Request.AfterSeconds;
            HasStoredExactBoundarySample=report.ExactBoundarySample!=null;
            HasTwoSamplesOnEachSide=report.LeftInclusiveWindowSampleCount>=2&&report.StrictlyLaterWindowSampleCount>=2;
            WholeRequestTimeRetained=report.WholeRequestedPreTimeRetained&&report.WholeRequestedPostTimeRetained;
            LeftIntegratedDurationSeconds=report.LeftInclusiveStatistics?.DurationSeconds??0;
            RightIntegratedDurationSeconds=report.StrictlyLaterStatistics?.DurationSeconds??0;
            LeftIntegratedFractionOfRequestedBefore=Fraction(LeftIntegratedDurationSeconds,RequestedBeforeSeconds);
            RightIntegratedFractionOfRequestedAfter=Fraction(RightIntegratedDurationSeconds,RequestedAfterSeconds);
            var time=report.WindowTime;
            int leftCount=report.LeftInclusiveWindowSampleCount;
            if(leftCount>0) LastLeftInclusiveSampleRelativeSeconds=time[leftCount-1];
            if(report.StrictlyLaterWindowSampleCount>0) FirstStrictlyLaterSampleRelativeSeconds=time[leftCount];
            if(LastLeftInclusiveSampleRelativeSeconds.HasValue&&FirstStrictlyLaterSampleRelativeSeconds.HasValue)
            {
                double gap=FirstStrictlyLaterSampleRelativeSeconds.Value-LastLeftInclusiveSampleRelativeSeconds.Value;
                if(double.IsFinite(gap)&&gap>0) ExcludedCentralGapSeconds=gap;
            }
            if(time.Length>1)
            {
                double largest=0;
                for(int i=1;i<time.Length;i++) largest=Math.Max(largest,time[i]-time[i-1]);
                LargestSelectedRawIntervalSeconds=largest;
            }
            if(report.AcknowledgedLaterSampleRelativeSeconds.HasValue)
            {
                double later=report.AcknowledgedLaterSampleRelativeSeconds.Value;
                var rawTime=report.CapturedFrame.TimeSpan;
                AcceptedLaterLawTimeInsideRetainedRequest=later>=report.RequestedLeftRelativeSeconds
                    &&later<=report.RequestedRightRelativeSeconds
                    &&later>=rawTime[0]&&later<=rawTime[rawTime.Length-1];
                int index=ScopeSampleKernels.LowerBound(rawTime,later);
                HasStoredLaterLawAcknowledgementInsideRequest=AcceptedLaterLawTimeInsideRetainedRequest
                    &&index<rawTime.Length&&rawTime[index]==later;
            }
        }

        public string Describe()
        {
            var text=new System.Text.StringBuilder();
            text.AppendLine("ORIGINAL-SAMPLE TIME COVERAGE · not an accuracy score");
            text.AppendLine("Requested before="+Number(RequestedBeforeSeconds)+" s; after="+Number(RequestedAfterSeconds)+" s");
            text.AppendLine("Left integrated original-sample duration="+Number(LeftIntegratedDurationSeconds)+" s");
            text.AppendLine("Right integrated original-sample duration="+Number(RightIntegratedDurationSeconds)+" s");
            text.AppendLine("Left duration/request="+Number(LeftIntegratedFractionOfRequestedBefore));
            text.AppendLine("Right duration/request="+Number(RightIntegratedFractionOfRequestedAfter));
            text.AppendLine("Last selected left-inclusive sample="+Number(LastLeftInclusiveSampleRelativeSeconds)+" rel s");
            text.AppendLine("First selected strictly later sample="+Number(FirstStrictlyLaterSampleRelativeSeconds)+" rel s");
            text.AppendLine("Excluded central gap="+Number(ExcludedCentralGapSeconds)+" s");
            text.AppendLine("Largest selected raw interval="+Number(LargestSelectedRawIntervalSeconds)+" s");
            text.AppendLine("Exact stored boundary sample="+HasStoredExactBoundarySample);
            text.AppendLine("At least two original samples on each side="+HasTwoSamplesOnEachSide);
            text.AppendLine("Later-law acknowledgement time within retained requested span="+AcceptedLaterLawTimeInsideRetainedRequest);
            text.AppendLine("Original receiver sample stored at that exact relative acknowledgement time="+HasStoredLaterLawAcknowledgementInsideRequest);
            text.AppendLine("Whole requested time retained="+WholeRequestTimeRetained);
            if(!HasTwoSamplesOnEachSide)
                text.AppendLine("At least one side cannot support physical-time moments; unavailable values are not replaced with zero voltage.");
            if(!WholeRequestTimeRetained)
                text.AppendLine("Requested time extends outside this capture; original samples beyond retained bounds cannot be recovered.");
            if(!HasStoredExactBoundarySample)
                text.AppendLine("No original sample is stored exactly at the selected boundary; no synthetic endpoint was inserted.");
            text.AppendLine(Interpretation);
            return text.ToString();
        }

        private static string Number(double? value)
        {
            return value.HasValue?value.Value.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"unavailable";
        }

        private static double Fraction(double duration,double requested)
        {
            double fraction=duration/requested;
            return double.IsFinite(fraction)?Math.Clamp(fraction,0,1):0;
        }
    }
}
