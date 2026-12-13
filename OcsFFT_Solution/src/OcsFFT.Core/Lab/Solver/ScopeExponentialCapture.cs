using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeExponentialLawContext
    {
        public string ReceiptId { get; }
        public string OwnerOrChannel { get; }
        public string Kind { get; }
        public double BoundaryAbsoluteSeconds { get; }
        public double? BoundaryRelativeSeconds { get; }
        public double? LaterAcceptedAbsoluteSeconds { get; }
        public double? LaterAcceptedRelativeSeconds { get; }
        public bool BoundaryInActualFitSpan { get; }
        public bool LaterAcknowledgementInActualFitSpan { get; }
        public string State { get; }
        internal ScopeExponentialLawContext(string id,string owner,string kind,double boundary,double? later,string state,double anchor,double start,double end)
        {
            ReceiptId=id;
            OwnerOrChannel=owner;
            Kind=kind;
            BoundaryAbsoluteSeconds=boundary;
            LaterAcceptedAbsoluteSeconds=later;
            State=state;
            double relative=boundary-anchor;
            if(double.IsFinite(relative))
            {
                BoundaryRelativeSeconds=relative;
                BoundaryInActualFitSpan=relative>=start&&relative<=end;
            }
            if(later.HasValue)
            {
                double relativeLater=later.Value-anchor;
                if(double.IsFinite(relativeLater))
                {
                    LaterAcceptedRelativeSeconds=relativeLater;
                    LaterAcknowledgementInActualFitSpan=relativeLater>=start&&relativeLater<=end;
                }
            }
        }
    }

    /// <summary>Pins one immutable raw capture and explicit fit assumptions.
    /// Reports remain tied to that capture when acquisition/UI fields change.</summary>
    public sealed class ScopeExponentialCapture
    {
        internal ScopeFrame Frame { get; }
        private readonly ScopeTrace _trace;
        public ScopeExponentialFit Fit { get; }
        public ScopeExponentialSensitivity Sensitivity { get; }
        public ScopeExponentialIntervalDiagnostics Intervals { get; }
        public ScopePassiveRelaxationReference PassiveReference { get; }
        public ScopeExponentialResidualStructure ResidualStructure { get; }
        public ScopeExponentialWindowCoverage WindowCoverage { get; }
        public ScopeExponentialReceiverEvidence ReceiverEvidence { get; }
        public string CapturedStatus { get; }
        public double CapturedAbsoluteAnchorSeconds { get; }
        public double? ActualFitStartAbsoluteSeconds { get; }
        public double? ActualFitEndAbsoluteSeconds { get; }
        public bool IsSimulated { get; }=true;
        public ScopeChannelSettings CapturedReceiverSettings { get; }
        public ScopeAcquisitionSettings CapturedAcquisitionSettings { get; }
        public IReadOnlyList<ScopeExponentialLawContext> StoredLawContext { get; }
        public int StoredOrdinaryReceiptCount { get; }
        public int StoredGeneratorReceiptCount { get; }
        public int BoundariesInsideActualFitSpan { get; }
        public int LaterAcknowledgementsInsideActualFitSpan { get; }
        public string LawContextLimitation { get; }="Stored ordinary and finite-generator receipts only, positioned on the actual original-sample fit span. The inventory is not a full edit replay, source/receiver connectivity check, periodic edge detector or list of nonlinear/protection transitions. No listed boundary does not prove constant excitation. Boundaries on either fit endpoint are included explicitly. Context is disclosed, not silently removed or used to select a more favorable window.";
        public string CaptureLimitation { get; }="Simulated receiver samples after captured coupling/probe/front-end processing, not direct component internal state. Fit does not undo AC coupling, bandwidth filtering, probe loading, noise, trigger interpolation or numerical integration error. Compressed history and static operating points are refused. Captured settings are provenance, not evidence that this receiver is manufacturer-calibrated.";

        public ScopeExponentialCapture(ScopeFrame frame,ScopeExponentialRequest request,double explicitTargetPerturbationVolts=0,ScopePassiveRelaxationRequest passiveReference=null)
        {
            if(frame==null||!frame.Ok||frame.IsStatic||frame.IsHistorySummary||!frame.TriggerAbsoluteSeconds.HasValue)
                throw new ArgumentException("Conditional decay analysis needs a raw transient receiver capture with a physical anchor; static/compressed records are not substituted.");
            if(request==null) throw new ArgumentNullException(nameof(request));
            foreach(var trace in frame.Traces) if(trace.Channel==request.Channel) { _trace=trace; break; }
            if(_trace==null) throw new ArgumentException("Selected receiver channel is absent from this raw capture.");
            Frame=frame;
            CapturedStatus=frame.Status;
            CapturedAbsoluteAnchorSeconds=frame.TriggerAbsoluteSeconds.Value;
            CapturedAcquisitionSettings=frame.Acquisition;
            if(frame.ChannelSettings.TryGetValue(request.Channel,out var settings)) CapturedReceiverSettings=settings;
            Fit=new ScopeExponentialFit(frame.TimeSpan,_trace.SampleSpan,request);
            WindowCoverage=new ScopeExponentialWindowCoverage(frame.TimeSpan,Fit);
            ReceiverEvidence=new ScopeExponentialReceiverEvidence(Fit,CapturedReceiverSettings);
            Sensitivity=new ScopeExponentialSensitivity(frame.TimeSpan,_trace.SampleSpan,Fit,explicitTargetPerturbationVolts);
            Intervals=new ScopeExponentialIntervalDiagnostics(Fit);
            ResidualStructure=new ScopeExponentialResidualStructure(Fit);
            if(passiveReference!=null) PassiveReference=new ScopePassiveRelaxationReference(Fit,passiveReference);
            StoredOrdinaryReceiptCount=frame.ScheduledEvents.Count;
            StoredGeneratorReceiptCount=frame.GeneratorBoundaries.Count;
            var context=new List<ScopeExponentialLawContext>();
            if(Fit.ActualStartSeconds.HasValue)
            {
                double start=Fit.ActualStartSeconds.Value,end=Fit.ActualEndSeconds.Value;
                double absoluteStart=CapturedAbsoluteAnchorSeconds+start,absoluteEnd=CapturedAbsoluteAnchorSeconds+end;
                if(double.IsFinite(absoluteStart)) ActualFitStartAbsoluteSeconds=absoluteStart;
                if(double.IsFinite(absoluteEnd)) ActualFitEndAbsoluteSeconds=absoluteEnd;
                foreach(var receipt in frame.ScheduledEvents)
                {
                    var row=new ScopeExponentialLawContext(receipt.Id,receipt.Owner.ToString(),receipt.Kind.ToString(),receipt.BoundarySeconds,
                        receipt.FirstAcceptedSampleSeconds,"First later new-law sample accepted",CapturedAbsoluteAnchorSeconds,start,end);
                    if(row.BoundaryInActualFitSpan||row.LaterAcknowledgementInActualFitSpan) context.Add(row);
                }
                foreach(var receipt in frame.GeneratorBoundaries)
                {
                    var row=new ScopeExponentialLawContext(receipt.Id,"GEN CH"+receipt.Channel,receipt.Kind.ToString(),receipt.BoundarySeconds,
                        receipt.FirstLaterAcceptedSampleSeconds,receipt.State.ToString(),CapturedAbsoluteAnchorSeconds,start,end);
                    if(row.BoundaryInActualFitSpan||row.LaterAcknowledgementInActualFitSpan) context.Add(row);
                }
            }
            context.Sort((a,b)=>
            {
                int order=a.BoundaryAbsoluteSeconds.CompareTo(b.BoundaryAbsoluteSeconds);
                return order!=0?order:string.CompareOrdinal(a.ReceiptId,b.ReceiptId);
            });
            foreach(var row in context)
            {
                if(row.BoundaryInActualFitSpan) BoundariesInsideActualFitSpan++;
                if(row.LaterAcknowledgementInActualFitSpan) LaterAcknowledgementsInsideActualFitSpan++;
            }
            StoredLawContext=context.AsReadOnly();
        }
    }
}
