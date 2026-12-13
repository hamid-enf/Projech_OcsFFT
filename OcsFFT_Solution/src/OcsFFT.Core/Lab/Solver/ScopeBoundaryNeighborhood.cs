using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeBoundaryReferenceKind { OrdinaryLaw, FiniteGenerator }
    public enum ScopeBoundaryNeighborhoodStatus { NoWindowSamples, LeftSideOnly, RightSideOnly, BothSidesRetained }

    public sealed class ScopeBoundaryNeighborhoodRequest
    {
        public string EventId { get; }
        public ScopeBoundaryReferenceKind Kind { get; }
        public int Channel { get; }
        public double BeforeSeconds { get; }
        public double AfterSeconds { get; }
        public ScopeBoundaryNeighborhoodRequest(string eventId,ScopeBoundaryReferenceKind kind,int channel,double beforeSeconds,double afterSeconds)
        {
            if(string.IsNullOrWhiteSpace(eventId)||!Enum.IsDefined(typeof(ScopeBoundaryReferenceKind),kind)||channel<1||channel>4)
                throw new ArgumentException("Neighborhood inspection needs a captured receipt identity, kind and receiver channel.");
            if(!double.IsFinite(beforeSeconds)||!double.IsFinite(afterSeconds)||beforeSeconds<=0||afterSeconds<=0)
                throw new ArgumentException("Neighborhood durations must be finite positive physical seconds.");
            EventId=eventId; Kind=kind; Channel=channel; BeforeSeconds=beforeSeconds; AfterSeconds=afterSeconds;
        }
    }

    public sealed class ScopeBoundaryRawWitness
    {
        public double CapturedRelativeSeconds { get; }
        public double ReceiverVolts { get; }
        public bool InsideRequestedWindow { get; }
        internal ScopeBoundaryRawWitness(double time,double volts,double left,double right)
        {
            CapturedRelativeSeconds=time;
            ReceiverVolts=volts;
            InsideRequestedWindow=time>=left&&time<=right;
        }
    }

    /// <summary>Uninterpolated raw receiver evidence around an acknowledged
    /// boundary. A known source-law time does not establish connectivity or a
    /// receiver transition. All summaries use selected original raw samples.</summary>
    public sealed class ScopeBoundaryNeighborhood
    {
        private readonly ScopeTrace _trace;
        private readonly int _first;
        internal ScopeFrame CapturedFrame { get; }
        internal ReadOnlySpan<double> WindowTime { get { return CapturedFrame.TimeSpan.Slice(_first,WindowSampleCount); } }
        internal ReadOnlySpan<double> WindowVolts { get { return _trace.SampleSpan.Slice(_first,WindowSampleCount); } }
        public ScopeBoundaryNeighborhoodRequest Request { get; }
        public ScopeBoundaryNeighborhoodStatus Status { get; }
        public double BoundaryAbsoluteSeconds { get; }
        public double BoundaryRelativeSeconds { get; }
        public double? AcknowledgedLaterSampleAbsoluteSeconds { get; }
        public double? AcknowledgedLaterSampleRelativeSeconds { get; }
        public string AcknowledgementState { get; }
        public double RequestedLeftRelativeSeconds { get; }
        public double RequestedRightRelativeSeconds { get; }
        public double? ActualFirstRelativeSeconds { get; }
        public double? ActualLastRelativeSeconds { get; }
        public bool WholeRequestedPreTimeRetained { get; }
        public bool WholeRequestedPostTimeRetained { get; }
        public int WindowSampleCount { get; }
        public int LeftInclusiveWindowSampleCount { get; }
        public int StrictlyLaterWindowSampleCount { get; }
        public ScopeBoundaryRawWitness NearestStrictBeforeInRecord { get; }
        public ScopeBoundaryRawWitness ExactBoundarySample { get; }
        public ScopeBoundaryRawWitness NearestStrictAfterInRecord { get; }
        public double? NearestPreSampleLeadSeconds { get; }
        public double? NearestPostSampleDelaySeconds { get; }
        public double? StraddlingSampleGapSeconds { get; }
        public ScopeRawRecordStatistics LeftInclusiveStatistics { get; }
        public ScopeRawRecordStatistics StrictlyLaterStatistics { get; }
        public string Interpretation { get; }="Original raw receiver samples only; no cursor interpolation, fitted response, initial/target voltage inference, topology causality or future settling claim. Left-side statistics include an exact boundary sample if present. Right-side statistics start at the first strictly later selected sample, so their central boundary gap is not integrated. Each side needs at least two selected samples for moments. Nearest-in-record witnesses can be outside the requested window and are labelled. A stored boundary-time sample is not a hardware transition-resolution certificate.";

        public static ScopeBoundaryNeighborhood FromFrame(ScopeFrame frame,ScopeBoundaryNeighborhoodRequest request)
        {
            if(request==null) throw new ArgumentNullException(nameof(request));
            var coverage=new ScopeCapturedEventTimeline(frame,1);
            if(!coverage.IsRawTransient) throw new ArgumentException("Neighborhood inspection needs raw transient samples and an absolute physical anchor, not static or compressed history.");
            if(request.Kind==ScopeBoundaryReferenceKind.OrdinaryLaw)
            {
                var timeline=new ScopeCapturedEventTimeline(frame);
                foreach(var entry in timeline.Events) if(entry.Id==request.EventId)
                    return new ScopeBoundaryNeighborhood(frame,request,entry.BoundaryAbsoluteSeconds,entry.FirstNewLawAbsoluteSeconds,"Ordinary law acknowledged at its first later accepted sample");
            }
            else
            {
                var timeline=new ScopeCapturedGeneratorBoundaries(frame);
                foreach(var entry in timeline.Events) if(entry.Id==request.EventId)
                    return new ScopeBoundaryNeighborhood(frame,request,entry.BoundaryAbsoluteSeconds,entry.FirstLaterAbsoluteSeconds,entry.ReceiptState.ToString());
            }
            throw new ArgumentException("Selected receipt is no longer in this capture's bounded event selector; list captured events again.");
        }

        private ScopeBoundaryNeighborhood(ScopeFrame frame,ScopeBoundaryNeighborhoodRequest request,double boundary,double? later,string state)
        {
            CapturedFrame=frame;
            Request=request;
            BoundaryAbsoluteSeconds=boundary;
            BoundaryRelativeSeconds=boundary-frame.TriggerAbsoluteSeconds.Value;
            AcknowledgedLaterSampleAbsoluteSeconds=later;
            AcknowledgementState=state;
            if(later.HasValue)
            {
                double relative=later.Value-frame.TriggerAbsoluteSeconds.Value;
                if(double.IsFinite(relative)) AcknowledgedLaterSampleRelativeSeconds=relative;
            }
            double reference=BoundaryRelativeSeconds;
            double left=reference-request.BeforeSeconds,right=reference+request.AfterSeconds;
            if(!double.IsFinite(reference)||!double.IsFinite(left)||!double.IsFinite(right)||left>=reference||right<=reference)
                throw new ArgumentException("Requested boundary neighborhood cannot be represented on this captured physical axis.");
            var time=frame.TimeSpan;
            double requestedDuration=right-left;
            if(!double.IsFinite(requestedDuration)||requestedDuration<=0)
                throw new ArgumentException("Requested neighborhood duration exceeds finite physical-time representation.");
            if(later.HasValue&&(!double.IsFinite(later.Value)||later.Value<=boundary))
                throw new ArgumentException("Captured acknowledgement must be finite and strictly later than its law boundary.");
            if(reference<time[0]||reference>time[time.Length-1]) throw new ArgumentException("Boundary is outside the retained raw record; no local receiver neighborhood can be recovered.");
            foreach(var trace in frame.Traces) if(trace.Channel==request.Channel) { _trace=trace; break; }
            if(_trace==null) throw new ArgumentException("Requested receiver channel is absent from the captured raw record.");
            var volts=_trace.SampleSpan;
            RequestedLeftRelativeSeconds=left;
            RequestedRightRelativeSeconds=right;
            WholeRequestedPreTimeRetained=left>=time[0];
            WholeRequestedPostTimeRetained=right<=time[time.Length-1];
            int insertion=ScopeSampleKernels.LowerBound(time,reference);
            bool exact=insertion<time.Length&&time[insertion]==reference;
            if(insertion>0)
            {
                int index=insertion-1;
                NearestStrictBeforeInRecord=new ScopeBoundaryRawWitness(time[index],volts[index],left,right);
                NearestPreSampleLeadSeconds=reference-time[index];
            }
            if(exact) ExactBoundarySample=new ScopeBoundaryRawWitness(time[insertion],volts[insertion],left,right);
            int after=exact?insertion+1:insertion;
            if(after<time.Length)
            {
                NearestStrictAfterInRecord=new ScopeBoundaryRawWitness(time[after],volts[after],left,right);
                NearestPostSampleDelaySeconds=time[after]-reference;
            }
            if(NearestStrictBeforeInRecord!=null&&NearestStrictAfterInRecord!=null)
            {
                double gap=NearestStrictAfterInRecord.CapturedRelativeSeconds-NearestStrictBeforeInRecord.CapturedRelativeSeconds;
                if(double.IsFinite(gap)) StraddlingSampleGapSeconds=gap;
            }
            _first=ScopeSampleKernels.LowerBound(time,left);
            int end=ScopeSampleKernels.UpperBound(time,right);
            WindowSampleCount=Math.Max(0,end-_first);
            int split=Math.Clamp(ScopeSampleKernels.UpperBound(time,reference),_first,end);
            LeftInclusiveWindowSampleCount=split-_first;
            StrictlyLaterWindowSampleCount=end-split;
            if(WindowSampleCount>0)
            { ActualFirstRelativeSeconds=time[_first]; ActualLastRelativeSeconds=time[end-1]; }
            if(LeftInclusiveWindowSampleCount>=2)
                LeftInclusiveStatistics=new ScopeRawRecordStatistics(time.Slice(_first,LeftInclusiveWindowSampleCount),volts.Slice(_first,LeftInclusiveWindowSampleCount));
            if(StrictlyLaterWindowSampleCount>=2)
                StrictlyLaterStatistics=new ScopeRawRecordStatistics(time.Slice(split,StrictlyLaterWindowSampleCount),volts.Slice(split,StrictlyLaterWindowSampleCount));
            Status=WindowSampleCount==0?ScopeBoundaryNeighborhoodStatus.NoWindowSamples
                :LeftInclusiveWindowSampleCount==0?ScopeBoundaryNeighborhoodStatus.RightSideOnly
                :StrictlyLaterWindowSampleCount==0?ScopeBoundaryNeighborhoodStatus.LeftSideOnly:ScopeBoundaryNeighborhoodStatus.BothSidesRetained;
        }
    }
}
