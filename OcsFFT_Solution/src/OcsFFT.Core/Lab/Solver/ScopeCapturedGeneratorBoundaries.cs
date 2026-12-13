using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeCapturedGeneratorBoundary
    {
        public string Id { get; }
        public int Channel { get; }
        public GeneratorFiniteBoundaryKind Kind { get; }
        public double BoundaryAbsoluteSeconds { get; }
        public double? FirstLaterAbsoluteSeconds { get; }
        public double? BoundaryRelativeSeconds { get; }
        public double? FirstLaterRelativeSeconds { get; }
        public ScopeEventCoverage BoundaryCoverage { get; }
        public ScopeEventCoverage? LaterSampleCoverage { get; }
        public GeneratorBoundaryReceiptState ReceiptState { get; }
        public bool CanReferenceRawStep { get; }
        public double OpenCircuitLeftVolts { get; }
        public double OpenCircuitRightVolts { get; }
        public string Label
        {
            get
            {
                return "GEN CH"+Channel+" · "+Kind+" · "
                    +(BoundaryRelativeSeconds.HasValue?BoundaryRelativeSeconds.Value.ToString("G7",CultureInfo.InvariantCulture)+" rel s":"no physical anchor")
                    +" · source open-circuit "+OpenCircuitLeftVolts.ToString("G6",CultureInfo.InvariantCulture)+" → "
                    +OpenCircuitRightVolts.ToString("G6",CultureInfo.InvariantCulture)+" V · "+ReceiptState+" · "+BoundaryCoverage;
            }
        }

        internal ScopeCapturedGeneratorBoundary(GeneratorBoundaryReceipt receipt,ScopeFrame frame,ScopeCapturedEventTimeline coverage)
        {
            Id=receipt.Id;
            Channel=receipt.Channel;
            Kind=receipt.Kind;
            BoundaryAbsoluteSeconds=receipt.BoundarySeconds;
            FirstLaterAbsoluteSeconds=receipt.FirstLaterAcceptedSampleSeconds;
            ReceiptState=receipt.State;
            OpenCircuitLeftVolts=receipt.OpenCircuitLeftVolts;
            OpenCircuitRightVolts=receipt.OpenCircuitRightVolts;
            if(!frame.IsStatic&&frame.TriggerAbsoluteSeconds.HasValue)
            {
                double relative=receipt.BoundarySeconds-frame.TriggerAbsoluteSeconds.Value;
                if(double.IsFinite(relative)) BoundaryRelativeSeconds=relative;
                if(FirstLaterAbsoluteSeconds.HasValue)
                {
                    double later=FirstLaterAbsoluteSeconds.Value-frame.TriggerAbsoluteSeconds.Value;
                    if(double.IsFinite(later)) FirstLaterRelativeSeconds=later;
                }
            }
            BoundaryCoverage=Classify(BoundaryAbsoluteSeconds,coverage);
            if(FirstLaterAbsoluteSeconds.HasValue) LaterSampleCoverage=Classify(FirstLaterAbsoluteSeconds.Value,coverage);
            CanReferenceRawStep=coverage.IsRawTransient&&BoundaryRelativeSeconds.HasValue
                &&BoundaryCoverage==ScopeEventCoverage.WithinRetainedRecord
                &&receipt.State==GeneratorBoundaryReceiptState.LaterSampleAccepted
                &&LaterSampleCoverage==ScopeEventCoverage.WithinRetainedRecord;
        }

        private static ScopeEventCoverage Classify(double time,ScopeCapturedEventTimeline coverage)
        {
            if(!coverage.RecordStartAbsoluteSeconds.HasValue||!coverage.RecordEndAbsoluteSeconds.HasValue)
                return ScopeEventCoverage.NoPhysicalAnchor;
            if(time<coverage.RecordStartAbsoluteSeconds.Value) return ScopeEventCoverage.BeforeRetainedRecord;
            if(time>coverage.RecordEndAbsoluteSeconds.Value) return ScopeEventCoverage.AfterRetainedRecord;
            return ScopeEventCoverage.WithinRetainedRecord;
        }
    }

    public sealed class ScopeCapturedGeneratorBoundaries
    {
        public IReadOnlyList<ScopeCapturedGeneratorBoundary> Events { get; }
        public int TotalReceiptCount { get; }
        public int OmittedOldestCount { get; }
        public string Limitation { get; }="Autonomous finite generator burst/sweep boundaries only, not periodic edges, protection crossings or complete front-panel replay. Source open-circuit law values are not receiver initial/target levels. A source event is not proof of connectivity or a resolved receiver step. Raw reference requires both the boundary and its acknowledged later sample in the record.";

        public ScopeCapturedGeneratorBoundaries(ScopeFrame frame,int maximumEvents=256)
        {
            var coverage=new ScopeCapturedEventTimeline(frame,1);
            if(maximumEvents<1||maximumEvents>TransientSession.MaximumGeneratorBoundaryReceipts)
                throw new ArgumentOutOfRangeException(nameof(maximumEvents));
            TotalReceiptCount=frame.GeneratorBoundaries.Count;
            OmittedOldestCount=Math.Max(0,TotalReceiptCount-maximumEvents);
            var events=new List<ScopeCapturedGeneratorBoundary>();
            for(int i=OmittedOldestCount;i<TotalReceiptCount;i++)
                events.Add(new ScopeCapturedGeneratorBoundary(frame.GeneratorBoundaries[i],frame,coverage));
            Events=events.AsReadOnly();
        }

        public ScopeCapturedGeneratorBoundary RequireRawStepReference(string id)
        {
            if(string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Select a captured source boundary receipt.");
            foreach(var entry in Events) if(entry.Id==id)
            {
                if(!entry.CanReferenceRawStep)
                    throw new ArgumentException("This source boundary and an acknowledged later sample are not both eligible raw transient evidence. Pending/superseded, static, compressed or out-of-record source events cannot define a raw response reference.");
                return entry;
            }
            throw new ArgumentException("The selected source boundary is not in the current bounded capture selector. Refresh the captured receipts.");
        }
    }
}
