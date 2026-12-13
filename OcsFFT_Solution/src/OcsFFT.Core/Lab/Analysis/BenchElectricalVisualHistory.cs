using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BenchElectricalHistoryRecord
    {
        public long Sequence { get; }
        public long Segment { get; }
        public BenchElectricalVisualFrame Frame { get; }
        public string BoundaryReason { get; }
        internal BenchElectricalHistoryRecord(long sequence,long segment,BenchElectricalVisualFrame frame,string reason)
        {
            Sequence=sequence;
            Segment=segment;
            Frame=frame;
            BoundaryReason=reason;
        }
    }

    /// <summary>Bounded original presentation publications. Repeated endpoint
    /// remaps replace the tail, never generate additional physical samples.</summary>
    public sealed class BenchElectricalVisualHistory
    {
        public const int Capacity=128;
        private readonly LinkedList<BenchElectricalHistoryRecord> _records=new LinkedList<BenchElectricalHistoryRecord>();
        private BenchElectricalVisualFrame _last;
        private long _segment=1;
        private string _pendingBoundary="First retained publication";
        public long DistinctPublications { get; private set; }
        public long ReplacedRemaps { get; private set; }
        public long DroppedRecords { get; private set; }
        public long RefusedRecords { get; private set; }
        public long Interruptions { get; private set; }
        public string LastRefusal { get; private set; }
        public string LastInterruption { get; private set; }
        public bool AwaitingPublication { get { return _pendingBoundary!=null; } }
        public IReadOnlyList<BenchElectricalHistoryRecord> Records
        {
            get { return Array.AsReadOnly(new List<BenchElectricalHistoryRecord>(_records).ToArray()); }
        }
        public void Interrupt(string reason)
        {
            // Multiple OFF/refusal notifications before another publication
            // create one gap, not an invented run of missing samples.
            if(_pendingBoundary==null)
            {
                _segment++;
                Interruptions++;
            }
            _pendingBoundary=Bounded(reason,"Display publication interrupted");
            LastInterruption=_pendingBoundary;
        }
        public bool Observe(BenchElectricalVisualFrame frame,out string refusal)
        {
            refusal=null;
            if(frame==null) refusal="No accepted display frame supplied to history.";
            else if(frame.IsStaticOperatingPoint) refusal="DC is a static point; it cannot enter a timed publication history.";
            else if(_last!=null&&frame.PhysicalSeconds<_last.PhysicalSeconds)
                refusal="Presentation history cannot rewind. Reset its trajectory before a new run.";
            else if(_last!=null&&frame.PhysicalSeconds==_last.PhysicalSeconds&&!SameValues(_last,frame))
                refusal="An equal accepted timestamp contains changed electrical values or coverage.";
            if(refusal!=null)
            {
                RefusedRecords++;
                LastRefusal=refusal;
                Interrupt(refusal);
                return false;
            }
            if(_last!=null&&frame.PhysicalSeconds==_last.PhysicalSeconds)
            {
                // An OFF/ON remap of the last endpoint is still the old sample.
                // Keep a pending gap until a strictly later endpoint arrives.
                var prior=_records.Last.Value;
                _records.Last.Value=new BenchElectricalHistoryRecord(prior.Sequence,prior.Segment,frame,prior.BoundaryReason);
                _last=frame;
                ReplacedRemaps++;
                LastRefusal=null;
                return true;
            }
            DistinctPublications++;
            _records.AddLast(new BenchElectricalHistoryRecord(DistinctPublications,_segment,frame,_pendingBoundary));
            _pendingBoundary=null;
            if(_records.Count>Capacity)
            {
                _records.RemoveFirst();
                DroppedRecords++;
            }
            _last=frame;
            LastRefusal=null;
            return true;
        }
        private static string Bounded(string value,string fallback)
        {
            if(string.IsNullOrWhiteSpace(value)) return fallback;
            return value.Length>300?value.Substring(0,300):value;
        }
        private static bool SameValues(BenchElectricalVisualFrame a,BenchElectricalVisualFrame b)
        {
            if(a.Items.Count!=b.Items.Count||a.MissingItems!=b.MissingItems||a.OmittedByLimit!=b.OmittedByLimit) return false;
            var index=new Dictionary<string,BenchElectricalVisualItem>(StringComparer.Ordinal);
            foreach(var item in a.Items) index.Add(item.TargetKind+":"+item.Id,item);
            foreach(var item in b.Items)
            {
                if(!index.TryGetValue(item.TargetKind+":"+item.Id,out var prior)||item.Orientation!=prior.Orientation
                    ||item.VoltageVolts!=prior.VoltageVolts||item.CurrentAmps!=prior.CurrentAmps) return false;
            }
            return true;
        }
        public BenchElectricalTargetHistory Target(BenchVisualTargetKind kind,string id)
        {
            if(string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Choose an explicit electrical target identity.");
            return new BenchElectricalTargetHistory(kind,id,Records,DroppedRecords,AwaitingPublication,LastInterruption);
        }
        public string Summary()
        {
            return "Retained electrical publications "+_records.Count+" / "+Capacity+"; distinct observed "+DistinctPublications
                +"; same-endpoint remaps replaced "+ReplacedRemaps+"; older records evicted "+DroppedRecords
                +"; interruptions "+Interruptions+"; refused "+RefusedRecords
                +(AwaitingPublication?"; awaiting a new publication":"")
                +". This is display history, not raw scope data or every solver step.";
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary());
            if(LastRefusal!=null) text.Append("Last refusal: ").AppendLine(LastRefusal);
            if(LastInterruption!=null) text.Append("Last interruption: ").AppendLine(LastInterruption);
            text.AppendLine("Samples retain their original accepted timestamps and nullable quantities. No resampling, time-zero prepend, interpolation, extrapolation, hold-last-value fill or waveform reconstruction occurs. Global OFF/refusals break the displayed segment; a subsequent same-time remap is not a new physical observation.");
            text.AppendLine("Even adjacent retained records can omit many accepted solver steps. An uninterrupted display segment is only a sequence of observed UI publications, not proof of a continuous signal or adequate acquisition bandwidth. Eviction is explicit and never replaced by min/max envelopes.");
            if(_records.First!=null)
            {
                text.Append("Retained first accepted time: ").Append(_records.First.Value.Frame.PhysicalSeconds.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
                text.Append("Retained last accepted time: ").Append(_records.Last.Value.Frame.PhysicalSeconds.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
            }
            return text.ToString();
        }
    }

    public sealed class BenchElectricalTargetSample
    {
        public long Publication { get; }
        public long Segment { get; }
        public double PhysicalSeconds { get; }
        public double SymbolicPeriodSeconds { get; }
        public double Phase { get; }
        public BenchElectricalVisualItem Item { get; }
        public bool Present { get { return Item!=null; } }
        public bool LastAcceptedBeforeFault { get; }
        public string BoundaryReason { get; }
        internal BenchElectricalTargetSample(BenchElectricalHistoryRecord record,BenchElectricalVisualItem item)
        {
            Publication=record.Sequence;
            Segment=record.Segment;
            PhysicalSeconds=record.Frame.PhysicalSeconds;
            SymbolicPeriodSeconds=record.Frame.SymbolicPeriodSeconds;
            Phase=record.Frame.Phase;
            LastAcceptedBeforeFault=record.Frame.LastAcceptedBeforeFault;
            BoundaryReason=record.BoundaryReason;
            Item=item;
        }
    }

    public sealed class BenchElectricalTargetHistory
    {
        public BenchVisualTargetKind Kind { get; }
        public string Id { get; }
        public IReadOnlyList<BenchElectricalTargetSample> Samples { get; }
        public long EvictedPublications { get; }
        public bool AwaitingPublication { get; }
        public string LastInterruption { get; }
        public int MissingTargets { get; }
        public int UnknownCurrents { get; }
        public int UnavailableVoltages { get; }
        internal BenchElectricalTargetHistory(BenchVisualTargetKind kind,string id,IReadOnlyList<BenchElectricalHistoryRecord> records,
            long evicted,bool awaiting,string interruption)
        {
            Kind=kind;
            Id=id;
            EvictedPublications=evicted;
            AwaitingPublication=awaiting;
            LastInterruption=interruption;
            var samples=new List<BenchElectricalTargetSample>(records.Count);
            int missing=0,unknown=0,volts=0;
            foreach(var record in records)
            {
                BenchElectricalVisualItem found=null;
                foreach(var item in record.Frame.Items)
                    if(item.TargetKind==kind&&string.Equals(item.Id,id,StringComparison.Ordinal)) { found=item; break; }
                samples.Add(new BenchElectricalTargetSample(record,found));
                if(found==null) missing++;
                else
                {
                    if(!found.CurrentAmps.HasValue) unknown++;
                    if(!found.VoltageVolts.HasValue) volts++;
                }
            }
            Samples=samples.AsReadOnly();
            MissingTargets=missing;
            UnknownCurrents=unknown;
            UnavailableVoltages=volts;
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary());
            text.AppendLine("ORIGINAL NUMERIC PUBLICATIONS — signed terminal values, not geometry levels");
            if(LastInterruption!=null) text.Append("Last display interruption: ").AppendLine(LastInterruption);
            if(Samples.Count==0) text.AppendLine("No retained accepted transient publications. No zero or initial timestamp was inserted.");
            long? previousSegment=null;
            foreach(var sample in Samples)
            {
                if(!previousSegment.HasValue||previousSegment.Value!=sample.Segment)
                {
                    text.Append("SEGMENT ").Append(sample.Segment).Append(": ").AppendLine(sample.BoundaryReason??"retained prefix; earlier boundary may have been evicted");
                    text.AppendLine("Do not connect across this boundary or infer an electrical edge here.");
                }
                text.Append('#').Append(sample.Publication).Append(" accepted t=")
                    .Append(sample.PhysicalSeconds.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
                if(sample.Item==null)
                {
                    text.AppendLine("Target absent in this publication; neither voltage nor current is zero-filled.");
                }
                else
                {
                    text.Append("Orientation: ").AppendLine(sample.Item.Orientation);
                    text.Append("V(A-B): ").Append(sample.Item.VoltageVolts?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable").AppendLine(" V");
                    text.Append("I(A-to-B): ").Append(sample.Item.CurrentAmps?.ToString("G17",CultureInfo.InvariantCulture)??"undetermined").AppendLine(" A");
                    text.AppendLine(sample.Item.Qualification);
                }
                if(sample.LastAcceptedBeforeFault) text.AppendLine("LAST ACCEPTED BEFORE FAULT — not the failed trial.");
                text.Append("Symbolic mapping only: period=").Append(sample.SymbolicPeriodSeconds.ToString("G17",CultureInfo.InvariantCulture))
                    .Append(" s; phase=").AppendLine(sample.Phase.ToString("G17",CultureInfo.InvariantCulture));
                previousSegment=sample.Segment;
            }
            text.AppendLine("Numeric publication inspection does not advance the solver, create new samples, imply continuous acquisition or establish frequency, thermal equilibrium, integrated power or test readiness.");
            return text.ToString();
        }
        public string Summary()
        {
            return Kind+" "+Id+" · original display publications "+Samples.Count+"; target absent "+MissingTargets
                +"; present but I undetermined "+UnknownCurrents+"; present but V unavailable "+UnavailableVoltages
                +"; older publications evicted "+EvictedPublications
                +(AwaitingPublication?"; display interrupted — retained dots are historical":"")
                +". Dots only, not a reconstructed waveform.";
        }
    }
}
