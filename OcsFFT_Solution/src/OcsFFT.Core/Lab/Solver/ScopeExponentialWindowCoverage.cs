using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Separates retained/request intersection from actual selected
    /// original sample span. Time coverage is not an accuracy percentage.</summary>
    public sealed class ScopeExponentialWindowCoverage
    {
        public double RequestedDurationSeconds { get; }
        public double RetainedRequestOverlapSeconds { get; }
        public double MissingRequestedLeadingSeconds { get; }
        public double MissingRequestedTrailingSeconds { get; }
        public double? FirstSelectedSampleAfterRequestedStartSeconds { get; }
        public double? RequestedEndAfterLastSelectedSampleSeconds { get; }
        public double ActualSelectedSampleSpanSeconds { get; }
        public double ActualSelectedSpanFractionOfRequest { get; }
        public int OriginalSamplesBeforeRequest { get; }
        public int OriginalSamplesAfterRequest { get; }
        public int OriginalSamplesInsideRequest { get; }
        public bool HasOriginalSampleAtRequestedStart { get; }
        public bool HasOriginalSampleAtRequestedEnd { get; }
        public bool AnyRequestedTimeRetained { get; }
        public string Interpretation { get; }="Retained time overlap does not imply an original sample at either request edge. Only original samples whose timestamps lie inside the closed requested window enter the primary fit. Missing time and unsampled boundary gaps are reported separately; they are never filled by synthetic endpoints. Selected-span/request is geometric coverage, not accuracy or confidence. Samples outside the primary window remain excluded even if a neighboring fit would look better.";

        internal ScopeExponentialWindowCoverage(ReadOnlySpan<double> time,ScopeExponentialFit fit)
        {
            var request=fit.Request;
            RequestedDurationSeconds=request.DurationSeconds;
            double first=time[0],last=time[time.Length-1];
            double overlapLeft=Math.Max(first,request.StartSeconds);
            double overlapRight=Math.Min(last,request.EndSeconds);
            RetainedRequestOverlapSeconds=Math.Max(0,overlapRight-overlapLeft);
            AnyRequestedTimeRetained=overlapRight>overlapLeft;
            MissingRequestedLeadingSeconds=ClipMissing(first,request.StartSeconds,request.EndSeconds);
            MissingRequestedTrailingSeconds=ClipMissing(-last,-request.EndSeconds,-request.StartSeconds);
            int start=ScopeSampleKernels.LowerBound(time,request.StartSeconds);
            int end=ScopeSampleKernels.UpperBound(time,request.EndSeconds);
            OriginalSamplesBeforeRequest=start;
            OriginalSamplesAfterRequest=time.Length-end;
            OriginalSamplesInsideRequest=Math.Max(0,end-start);
            HasOriginalSampleAtRequestedStart=start<time.Length&&time[start]==request.StartSeconds;
            HasOriginalSampleAtRequestedEnd=end>0&&time[end-1]==request.EndSeconds;
            if(OriginalSamplesInsideRequest>0)
            {
                FirstSelectedSampleAfterRequestedStartSeconds=time[start]-request.StartSeconds;
                RequestedEndAfterLastSelectedSampleSeconds=request.EndSeconds-time[end-1];
                double selected=time[end-1]-time[start];
                ActualSelectedSampleSpanSeconds=selected;
                double fraction=selected/request.DurationSeconds;
                ActualSelectedSpanFractionOfRequest=double.IsFinite(fraction)?Math.Clamp(fraction,0,1):0;
            }
        }

        private static double ClipMissing(double retainedBoundary,double requestStart,double requestEnd)
        {
            if(retainedBoundary<=requestStart) return 0;
            if(retainedBoundary>=requestEnd) return requestEnd-requestStart;
            return retainedBoundary-requestStart;
        }
    }
}
