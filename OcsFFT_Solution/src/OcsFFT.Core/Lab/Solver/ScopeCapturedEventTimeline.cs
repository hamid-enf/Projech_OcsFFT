using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeEventCoverage
    {
        BeforeRetainedRecord,
        WithinRetainedRecord,
        AfterRetainedRecord,
        NoPhysicalAnchor
    }

    /// <summary>One acknowledged constitutive event positioned against an
    /// immutable scope capture. Positioning does not claim that this component
    /// is the cause of a waveform on a particular receiver channel.</summary>
    public sealed class ScopeCapturedEvent
    {
        public string Id { get; }
        public ComponentInstanceId Owner { get; }
        public ElementKind Kind { get; }
        public double BoundaryAbsoluteSeconds { get; }
        public double FirstNewLawAbsoluteSeconds { get; }
        public double? BoundaryRelativeSeconds { get; }
        public double? FirstNewLawRelativeSeconds { get; }
        public ScopeEventCoverage BoundaryCoverage { get; }
        public ScopeEventCoverage FirstNewLawCoverage { get; }
        public bool CanReferenceRawStep { get; }
        public double? AppliedValue { get; }
        public string Unit { get; }
        public string Description { get; }
        public string Label
        {
            get
            {
                string relative=BoundaryRelativeSeconds.HasValue?BoundaryRelativeSeconds.Value.ToString("G7",CultureInfo.InvariantCulture)+" rel s":"no relative anchor";
                string value=AppliedValue.HasValue?AppliedValue.Value.ToString("G7",CultureInfo.InvariantCulture)+" "+Unit:"law value unavailable";
                return Owner+" · "+relative+" · "+value+" · "+BoundaryCoverage+" · "+Id;
            }
        }

        internal ScopeCapturedEvent(TransientEventReceipt receipt,double? anchor,double? absoluteStart,double? absoluteEnd,bool rawTransient)
        {
            if(receipt==null) throw new ArgumentNullException(nameof(receipt));
            Id=receipt.Id;
            Owner=receipt.Owner;
            Kind=receipt.Kind;
            BoundaryAbsoluteSeconds=receipt.BoundarySeconds;
            FirstNewLawAbsoluteSeconds=receipt.FirstAcceptedSampleSeconds;
            AppliedValue=receipt.AppliedLaw?.Value;
            Unit=receipt.AppliedLaw?.Unit??"";
            Description=receipt.Description;
            if(anchor.HasValue)
            {
                double boundary=receipt.BoundarySeconds-anchor.Value;
                double first=receipt.FirstAcceptedSampleSeconds-anchor.Value;
                if(double.IsFinite(boundary)) BoundaryRelativeSeconds=boundary;
                if(double.IsFinite(first)) FirstNewLawRelativeSeconds=first;
            }
            BoundaryCoverage=Coverage(receipt.BoundarySeconds,absoluteStart,absoluteEnd);
            FirstNewLawCoverage=Coverage(receipt.FirstAcceptedSampleSeconds,absoluteStart,absoluteEnd);
            CanReferenceRawStep=rawTransient&&BoundaryRelativeSeconds.HasValue&&absoluteEnd.HasValue
                &&BoundaryCoverage==ScopeEventCoverage.WithinRetainedRecord&&receipt.BoundarySeconds<absoluteEnd.Value;
        }

        private static ScopeEventCoverage Coverage(double time,double? start,double? end)
        {
            if(!start.HasValue||!end.HasValue) return ScopeEventCoverage.NoPhysicalAnchor;
            if(time<start.Value) return ScopeEventCoverage.BeforeRetainedRecord;
            if(time>end.Value) return ScopeEventCoverage.AfterRetainedRecord;
            return ScopeEventCoverage.WithinRetainedRecord;
        }
    }

    public sealed class ScopeCapturedEventTimeline
    {
        public IReadOnlyList<ScopeCapturedEvent> Events { get; }
        public int TotalReceiptCount { get; }
        public int OmittedOldestCount { get; }
        public double? RecordStartAbsoluteSeconds { get; }
        public double? RecordEndAbsoluteSeconds { get; }
        public bool IsRawTransient { get; }
        public string Limitation { get; }="These are acknowledged ordinary constitutive events only. Generator/PSU front-panel edits are not a complete replay here. A displayed event is not evidence of causal connectivity to the selected scope channel.";

        public ScopeCapturedEventTimeline(ScopeFrame frame,int maximumEvents=256)
        {
            if(frame==null||!frame.Ok) throw new ArgumentException("An accepted scope capture is required to position its event receipts.");
            if(maximumEvents<1||maximumEvents>TransientSession.MaximumReservedChangeIds)
                throw new ArgumentOutOfRangeException(nameof(maximumEvents));
            TotalReceiptCount=frame.ScheduledEvents.Count;
            OmittedOldestCount=Math.Max(0,TotalReceiptCount-maximumEvents);
            double? anchor=frame.IsStatic?(double?)null:frame.TriggerAbsoluteSeconds;
            if(frame.IsHistorySummary)
            {
                RecordStartAbsoluteSeconds=frame.HistoryWindow.StartSeconds;
                RecordEndAbsoluteSeconds=frame.HistoryWindow.EndSeconds;
            }
            else if(anchor.HasValue&&!frame.IsStatic)
            {
                var time=frame.TimeSpan;
                double start=anchor.Value+time[0];
                double end=anchor.Value+time[time.Length-1];
                if(double.IsFinite(start)&&double.IsFinite(end)&&end>start)
                {
                    RecordStartAbsoluteSeconds=start;
                    RecordEndAbsoluteSeconds=end;
                }
            }
            IsRawTransient=!frame.IsHistorySummary&&!frame.IsStatic&&anchor.HasValue&&RecordStartAbsoluteSeconds.HasValue;
            var events=new List<ScopeCapturedEvent>(Math.Min(maximumEvents,TotalReceiptCount));
            for(int i=OmittedOldestCount;i<TotalReceiptCount;i++)
                events.Add(new ScopeCapturedEvent(frame.ScheduledEvents[i],anchor,RecordStartAbsoluteSeconds,RecordEndAbsoluteSeconds,IsRawTransient));
            Events=events.AsReadOnly();
        }

        public ScopeCapturedEvent RequireRawStepReference(string eventId)
        {
            foreach(var entry in Events)
            {
                if(entry.Id!=eventId) continue;
                if(!entry.CanReferenceRawStep)
                    throw new ArgumentException("That event boundary is outside the raw transient capture, at its final endpoint, or only represented by compressed/static data.");
                return entry;
            }
            throw new ArgumentException("The event ID is not in this retained event view. Select a receipt belonging to the current capture.");
        }
    }
}
