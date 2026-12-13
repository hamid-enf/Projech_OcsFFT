using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BenchElectricalVisualReceipt
    {
        public long Sequence { get; }
        public double PhysicalSeconds { get; }
        public double Phase { get; }
        public bool RepeatedEndpoint { get; }
        public bool MappingChanged { get; }
        public int AvailableItems { get; }
        public int UnknownCurrents { get; }
        public int CurrentSignChanges { get; }
        public int VoltageSignChanges { get; }
        public bool LastAcceptedBeforeFault { get; }
        internal BenchElectricalVisualReceipt(long sequence,BenchElectricalVisualFrame frame,bool repeated,bool mapping,int currentSigns,int voltageSigns)
        {
            Sequence=sequence;
            PhysicalSeconds=frame.PhysicalSeconds;
            Phase=frame.Phase;
            RepeatedEndpoint=repeated;
            MappingChanged=mapping;
            AvailableItems=frame.Items.Count;
            foreach(var item in frame.Items) if(!item.CurrentAmps.HasValue) UnknownCurrents++;
            CurrentSignChanges=currentSigns;
            VoltageSignChanges=voltageSigns;
            LastAcceptedBeforeFault=frame.LastAcceptedBeforeFault;
        }
    }

    /// <summary>Bounded observer of graphics publications, NOT solver-step
    /// receipts or a count of all electrical zero crossings between frames.</summary>
    public sealed class BenchElectricalVisualLedger
    {
        public const int Capacity=256;
        private readonly Queue<BenchElectricalVisualReceipt> _receipts=new Queue<BenchElectricalVisualReceipt>();
        private BenchElectricalVisualFrame _previous;
        public long PublishedFrames { get; private set; }
        public long DistinctEndpoints { get; private set; }
        public long RepeatedEndpoints { get; private set; }
        public long MappingChanges { get; private set; }
        public long RefusedFrames { get; private set; }
        public long DroppedReceipts { get; private set; }
        public string LastRefusal { get; private set; }
        public double? FirstPhysicalSeconds { get; private set; }
        public double? LastPhysicalSeconds { get { return _previous?.PhysicalSeconds; } }
        public IReadOnlyList<BenchElectricalVisualReceipt> Receipts
        {
            get { return Array.AsReadOnly(_receipts.ToArray()); }
        }
        public bool Observe(BenchElectricalVisualFrame frame,out string refusal)
        {
            refusal=null;
            if(frame==null) refusal="Null electrical presentation frame.";
            else if(frame.IsStaticOperatingPoint) refusal="Static DC graphics have no accepted transient clock and cannot enter the transient publication ledger.";
            else if(_previous!=null&&frame.PhysicalSeconds<_previous.PhysicalSeconds)
                refusal="Electrical presentation time moved backward without an explicit reset.";
            else if(_previous!=null&&frame.PhysicalSeconds==_previous.PhysicalSeconds&&!SameElectricalValues(_previous,frame))
                refusal="Different electrical values/inventory at the same accepted endpoint; reset the presentation epoch after a circuit change.";
            if(refusal!=null)
            {
                RefusedFrames++;
                LastRefusal=refusal;
                return false;
            }
            bool repeated=_previous!=null&&frame.PhysicalSeconds==_previous.PhysicalSeconds;
            bool mapping=_previous!=null&&(frame.SymbolicPeriodSeconds!=_previous.SymbolicPeriodSeconds
                ||frame.VoltageReferenceVolts!=_previous.VoltageReferenceVolts||frame.CurrentReferenceAmps!=_previous.CurrentReferenceAmps);
            int currentSigns=0,voltageSigns=0;
            if(_previous!=null&&!repeated)
            {
                var previous=Index(_previous);
                foreach(var item in frame.Items)
                {
                    if(!previous.TryGetValue(Key(item),out var old)) continue;
                    if(old.CurrentAmps.HasValue&&item.CurrentAmps.HasValue&&old.CurrentDirection!=item.CurrentDirection) currentSigns++;
                    if(old.VoltageVolts.HasValue&&item.VoltageVolts.HasValue&&old.VoltagePolarity!=item.VoltagePolarity) voltageSigns++;
                }
            }
            var receipt=new BenchElectricalVisualReceipt(PublishedFrames+1,frame,repeated,mapping,currentSigns,voltageSigns);
            _receipts.Enqueue(receipt);
            if(_receipts.Count>Capacity)
            {
                _receipts.Dequeue();
                DroppedReceipts++;
            }
            if(!FirstPhysicalSeconds.HasValue) FirstPhysicalSeconds=frame.PhysicalSeconds;
            PublishedFrames++;
            if(repeated) RepeatedEndpoints++;
            else DistinctEndpoints++;
            if(mapping) MappingChanges++;
            _previous=frame;
            LastRefusal=null;
            return true;
        }
        private static string Key(BenchElectricalVisualItem item)
        {
            return item.TargetKind+":"+item.Id;
        }
        private static Dictionary<string,BenchElectricalVisualItem> Index(BenchElectricalVisualFrame frame)
        {
            var items=new Dictionary<string,BenchElectricalVisualItem>(StringComparer.Ordinal);
            foreach(var item in frame.Items) items.Add(Key(item),item);
            return items;
        }
        private static bool SameElectricalValues(BenchElectricalVisualFrame a,BenchElectricalVisualFrame b)
        {
            if(a.Items.Count!=b.Items.Count||a.MissingItems!=b.MissingItems||a.OmittedByLimit!=b.OmittedByLimit) return false;
            var previous=Index(a);
            foreach(var item in b.Items)
            {
                if(!previous.TryGetValue(Key(item),out var old)||old.Orientation!=item.Orientation
                    ||old.VoltageVolts!=item.VoltageVolts||old.CurrentAmps!=item.CurrentAmps) return false;
            }
            return true;
        }
        public string Summary()
        {
            return "Graphics publications "+PublishedFrames+" / distinct accepted endpoints "+DistinctEndpoints
                +" / repeated endpoint "+RepeatedEndpoints+" / mapping remaps "+MappingChanges
                +" / refused "+RefusedFrames+" / dropped publication receipts "+DroppedReceipts
                +". These are UI publications, NOT all solver steps, cycles or electrical zero crossings.";
        }
        public string Csv()
        {
            var text=new StringBuilder("publication,accepted_s,phase,repeated_endpoint,mapping_changed,item_count,unknown_currents,current_sign_changes_since_previous_publication,voltage_sign_changes_since_previous_publication,last_accepted_before_fault\n");
            foreach(var receipt in _receipts)
            {
                text.Append(receipt.Sequence.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(receipt.PhysicalSeconds.ToString("G17",CultureInfo.InvariantCulture)).Append(',');
                text.Append(receipt.Phase.ToString("G17",CultureInfo.InvariantCulture)).Append(',');
                text.Append(B(receipt.RepeatedEndpoint)).Append(',').Append(B(receipt.MappingChanged)).Append(',');
                text.Append(receipt.AvailableItems.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(receipt.UnknownCurrents.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(receipt.CurrentSignChanges.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(receipt.VoltageSignChanges.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(B(receipt.LastAcceptedBeforeFault)).Append('\n');
            }
            return text.ToString();
        }
        public string OwnerChecks()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary());
            text.Append("First publication time: ").AppendLine(FirstPhysicalSeconds?.ToString("G17",CultureInfo.InvariantCulture)??"none");
            text.Append("Latest publication time: ").AppendLine(LastPhysicalSeconds?.ToString("G17",CultureInfo.InvariantCulture)??"none");
            if(LastRefusal!=null) text.Append("Last refusal: ").AppendLine(LastRefusal);
            text.AppendLine("Owner check: enable globally, Play a starter, select a component and a jumper, then Pause. The accepted endpoint and symbolic phase must freeze; a preference remap may change geometry, not electrical values.");
            text.AppendLine("Owner check: disable globally while paused/running. Geometry must disappear without changing source setpoints, accepted physical time policy or the circuit. Enabling may republish an existing endpoint; it does not execute a solver step.");
            text.AppendLine("Owner check: Stop/reset, edit/reopen and trigger a source/model refusal. Old V/I markers must clear; a retained pre-fault endpoint must be explicitly identified, not drawn as a successful failed trial.");
            text.AppendLine("Owner check: negative current reverses conventional arrows; a capacitor initial undetermined current has no arrow, not a zero-current certificate. Verify numbers against a separate accepted branch-balance export at the same time.");
            text.AppendLine("Sign-change counts compare published endpoints only and include transitions to/from exact zero. Fast AC can reverse multiple times between publications without being counted. This ledger cannot estimate frequency or certify temporal resolution.");
            return text.ToString();
        }
        private static string B(bool value) { return value?"true":"false"; }
    }
}
