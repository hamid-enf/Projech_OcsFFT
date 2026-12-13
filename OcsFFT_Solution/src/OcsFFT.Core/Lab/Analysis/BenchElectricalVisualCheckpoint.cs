using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Captured UI policy. Requested motion, OS/visibility policy and
    /// actual marker inventory are distinct from accepted electrical values.</summary>
    public sealed class BenchElectricalPresentationPolicy
    {
        public bool Enabled { get; }
        public bool ShowCurrent { get; }
        public bool ShowVoltage { get; }
        public bool MotionRequested { get; }
        public bool MotionAllowed { get; }
        public bool SceneVisible { get; }
        public int MappedTargets { get; }
        public int VisibleMarkers { get; }
        public int MissingGeometry { get; }
        public BenchElectricalPresentationPolicy(bool enabled,bool current,bool voltage,bool requested,bool allowed,bool visible,
            int mapped,int markers,int missing)
        {
            if(mapped<0||markers<0||missing<0) throw new ArgumentException("Presentation inventory cannot be negative.");
            Enabled=enabled;
            ShowCurrent=current;
            ShowVoltage=voltage;
            MotionRequested=requested;
            MotionAllowed=allowed;
            SceneVisible=visible;
            MappedTargets=mapped;
            VisibleMarkers=markers;
            MissingGeometry=missing;
        }
        public bool SamePolicy(BenchElectricalPresentationPolicy other)
        {
            return other!=null&&Enabled==other.Enabled&&ShowCurrent==other.ShowCurrent&&ShowVoltage==other.ShowVoltage
                &&MotionRequested==other.MotionRequested&&MotionAllowed==other.MotionAllowed&&SceneVisible==other.SceneVisible;
        }
        public bool SameGeometryCounts(BenchElectricalPresentationPolicy other)
        {
            return other!=null&&MappedTargets==other.MappedTargets&&VisibleMarkers==other.VisibleMarkers&&MissingGeometry==other.MissingGeometry;
        }
        public string Describe()
        {
            return "Enabled="+Enabled+"; current="+ShowCurrent+"; voltage="+ShowVoltage+"; requested motion="+MotionRequested
                +"; policy allows motion="+MotionAllowed+"; scene visible="+SceneVisible+"; mapped="+MappedTargets
                +"; visible markers="+VisibleMarkers+"; missing geometry="+MissingGeometry
                +". A static DC frame remains stationary even if motion policy is enabled.";
        }
    }

    /// <summary>One bounded historical pin. Identity is local to the window's
    /// actual trajectory epoch, not inferred from equal physical timestamps.</summary>
    public sealed class BenchElectricalVisualCheckpoint
    {
        public string Epoch { get; }
        public string Label { get; }
        public BenchElectricalVisualFrame Frame { get; }
        public BenchElectricalPresentationPolicy Policy { get; }
        public BenchElectricalVisualCheckpoint(string epoch,string label,BenchElectricalVisualFrame frame,BenchElectricalPresentationPolicy policy)
        {
            if(string.IsNullOrWhiteSpace(epoch)||epoch.Length>160) throw new ArgumentException("A checkpoint needs a bounded explicit trajectory identity.");
            if(frame==null||policy==null) throw new ArgumentNullException();
            Epoch=epoch;
            Label=string.IsNullOrWhiteSpace(label)?"Owner checkpoint":label.Length>200?label.Substring(0,200):label;
            Frame=frame;
            Policy=policy;
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine(Label);
            text.Append("Window/trajectory identity: ").AppendLine(Epoch);
            text.AppendLine(Frame.ClockLabel);
            text.AppendLine(Policy.Describe());
            text.AppendLine("This is an explicit historical display pin, not a saved physical initial state, screenshot, owner pass/fail observation or waveform.");
            text.AppendLine(Frame.ToText());
            return text.ToString();
        }
    }

    public enum BenchElectricalCheckpointRelation
    {
        NoCurrentFrame,
        DifferentTrajectory,
        DifferentSourceKind,
        SameStaticPoint,
        SameTransientEndpoint,
        LaterTransientEndpoint,
        BackwardsTransientEndpoint
    }

    public sealed class BenchElectricalTargetDifference
    {
        public string Key { get; }
        public BenchElectricalVisualItem Before { get; }
        public BenchElectricalVisualItem After { get; }
        public bool InventoryChanged { get { return Before==null||After==null; } }
        public bool VoltageChanged { get { return InventoryChanged||Before.VoltageVolts!=After.VoltageVolts; } }
        public bool CurrentChanged { get { return InventoryChanged||Before.CurrentAmps!=After.CurrentAmps; } }
        public bool OrientationChanged { get { return !InventoryChanged&&Before.Orientation!=After.Orientation; } }
        public bool QualificationChanged { get { return !InventoryChanged&&Before.Qualification!=After.Qualification; } }
        public bool GeometryMappingChanged { get { return !InventoryChanged&&(Before.VoltageLevel!=After.VoltageLevel||Before.CurrentLevel!=After.CurrentLevel); } }
        internal BenchElectricalTargetDifference(string key,BenchElectricalVisualItem before,BenchElectricalVisualItem after)
        {
            Key=key;
            Before=before;
            After=after;
        }
    }

    /// <summary>Exact comparison of two published display records. No solver,
    /// tolerance-based accuracy gate, inferred zero crossings or interpolation.</summary>
    public sealed class BenchElectricalCheckpointComparison
    {
        public BenchElectricalVisualCheckpoint Before { get; }
        public BenchElectricalVisualCheckpoint After { get; }
        public BenchElectricalCheckpointRelation Relation { get; }
        public bool CanComparePhysicalTime { get; }
        public double? PhysicalSecondsDifference { get; }
        public bool SameElectricalValues { get; }
        public bool SameAcceptanceQualification { get; }
        public int ChangedQualifications { get; }
        public bool SameVisualMapping { get; }
        public bool SamePresentationPolicy { get; }
        public bool SameGeometryCounts { get; }
        public bool? SameSymbolicPhase { get; }
        public int AddedTargets { get; }
        public int RemovedTargets { get; }
        public int ChangedVoltages { get; }
        public int ChangedCurrents { get; }
        public int ChangedOrientations { get; }
        public bool UnexpectedSameEndpointMutation { get; }
        public System.Collections.Generic.IReadOnlyList<BenchElectricalTargetDifference> Targets { get; }
        public string Summary { get; }
        public BenchElectricalCheckpointComparison(BenchElectricalVisualCheckpoint before,BenchElectricalVisualCheckpoint after)
        {
            Before=before??throw new ArgumentNullException(nameof(before));
            After=after;
            var a=before.Frame;
            var b=after?.Frame;
            if(after==null) Relation=BenchElectricalCheckpointRelation.NoCurrentFrame;
            else if(before.Epoch!=after.Epoch) Relation=BenchElectricalCheckpointRelation.DifferentTrajectory;
            else if(a.IsStaticOperatingPoint!=b.IsStaticOperatingPoint) Relation=BenchElectricalCheckpointRelation.DifferentSourceKind;
            else if(a.IsStaticOperatingPoint) Relation=BenchElectricalCheckpointRelation.SameStaticPoint;
            else if(a.PhysicalSeconds==b.PhysicalSeconds) Relation=BenchElectricalCheckpointRelation.SameTransientEndpoint;
            else Relation=a.PhysicalSeconds<b.PhysicalSeconds?BenchElectricalCheckpointRelation.LaterTransientEndpoint:BenchElectricalCheckpointRelation.BackwardsTransientEndpoint;
            CanComparePhysicalTime=after!=null&&before.Epoch==after.Epoch&&!a.IsStaticOperatingPoint&&!b.IsStaticOperatingPoint;
            if(CanComparePhysicalTime)
            {
                double difference=b.PhysicalSeconds-a.PhysicalSeconds;
                PhysicalSecondsDifference=double.IsFinite(difference)?difference:(double?)null;
                SameSymbolicPhase=a.Phase==b.Phase;
            }
            SameVisualMapping=b!=null&&a.VoltageReferenceVolts==b.VoltageReferenceVolts&&a.CurrentReferenceAmps==b.CurrentReferenceAmps
                &&(a.IsStaticOperatingPoint&&b.IsStaticOperatingPoint||a.SymbolicPeriodSeconds==b.SymbolicPeriodSeconds);
            SamePresentationPolicy=after!=null&&before.Policy.SamePolicy(after.Policy);
            SameGeometryCounts=after!=null&&before.Policy.SameGeometryCounts(after.Policy);
            var left=Index(a);
            var right=Index(b);
            var keys=new System.Collections.Generic.SortedSet<string>(left.Keys,StringComparer.Ordinal);
            keys.UnionWith(right.Keys);
            var targets=new System.Collections.Generic.List<BenchElectricalTargetDifference>(keys.Count);
            int added=0,removed=0,volts=0,amps=0,orientations=0;
            foreach(string key in keys)
            {
                left.TryGetValue(key,out var old);
                right.TryGetValue(key,out var current);
                var row=new BenchElectricalTargetDifference(key,old,current);
                targets.Add(row);
                if(old==null) added++;
                if(current==null) removed++;
                if(row.VoltageChanged) volts++;
                if(row.CurrentChanged) amps++;
                if(row.OrientationChanged) orientations++;
            }
            Targets=Array.AsReadOnly(targets.ToArray());
            int qualifications=0;
            foreach(var row in targets) if(row.QualificationChanged) qualifications++;
            ChangedQualifications=qualifications;
            SameAcceptanceQualification=b!=null&&qualifications==0&&a.LastAcceptedBeforeFault==b.LastAcceptedBeforeFault
                &&a.MissingItems==b.MissingItems&&a.OmittedByLimit==b.OmittedByLimit;
            AddedTargets=added;
            RemovedTargets=removed;
            ChangedVoltages=volts;
            ChangedCurrents=amps;
            ChangedOrientations=orientations;
            SameElectricalValues=b!=null&&added==0&&removed==0&&volts==0&&amps==0&&orientations==0;
            UnexpectedSameEndpointMutation=(Relation==BenchElectricalCheckpointRelation.SameStaticPoint
                ||Relation==BenchElectricalCheckpointRelation.SameTransientEndpoint)&&!SameElectricalValues;
            Summary=Relation+" · electrical values "+(SameElectricalValues?"identical":"different or unavailable")
                +" · added "+added+" / removed "+removed+" / voltage changes "+volts+" / current changes "+amps
                +(UnexpectedSameEndpointMutation?" · SAME-ENDPOINT MUTATION: inspect trajectory/reset identity":"")
                +". Exact published-record comparison, not a numerical accuracy or owner-test certificate.";
        }
        private static System.Collections.Generic.Dictionary<string,BenchElectricalVisualItem> Index(BenchElectricalVisualFrame frame)
        {
            var result=new System.Collections.Generic.Dictionary<string,BenchElectricalVisualItem>(StringComparer.Ordinal);
            if(frame!=null) foreach(var item in frame.Items) result.Add(item.TargetKind+":"+item.Id,item);
            return result;
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary);
            text.Append("Pinned: ").Append(Before.Label).Append(" · ").AppendLine(Before.Frame.ClockLabel);
            text.Append("Current: ").AppendLine(After==null?"no current frame; removed/unknown is not zero":After.Frame.ClockLabel);
            text.Append("Physical time difference: ").AppendLine(CanComparePhysicalTime?(PhysicalSecondsDifference?.ToString("G17",CultureInfo.InvariantCulture)??"unrepresentable")+" s":"not comparable (static, absent, different source or different trajectory)");
            text.Append("Acceptance/coverage qualification identical: ").AppendLine(SameAcceptanceQualification.ToString());
            text.Append("Changed per-target qualifications: ").AppendLine(ChangedQualifications.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Equal electrical values do not erase a last-accepted-before-fault label or changed missing/omitted coverage. Qualification changes are reported separately from numeric mutations.");
            text.Append("Visual mapping identical: ").AppendLine(SameVisualMapping.ToString());
            text.Append("Presentation policy identical: ").AppendLine(SamePresentationPolicy.ToString());
            text.Append("Geometry counts identical: ").AppendLine(SameGeometryCounts.ToString());
            text.Append("Transient symbolic phase identical: ").AppendLine(SameSymbolicPhase?.ToString()??"not applicable");
            text.AppendLine("A changed visual mapping or reduced-motion preference may move/resize graphics without changing an electrical value. Equal phase at different times does not prove pause; symbolic phase wraps. Counts alone do not prove identical geometry.");
            text.AppendLine("Missing targets and nullable current/voltage stay missing. Differences across epochs are descriptive only, not an integrated physical interval or a rewind. Sign changes between pins do not count all intervening AC crossings.");
            text.AppendLine("For a pause check, pin then compare within the same trajectory/endpoint. For reset/rewire, expect a cleared frame or a different trajectory identity. For DC, no physical time delta or moving phase is manufactured.");
            foreach(var row in Targets)
            {
                if(!row.InventoryChanged&&!row.VoltageChanged&&!row.CurrentChanged&&!row.OrientationChanged&&!row.GeometryMappingChanged&&!row.QualificationChanged) continue;
                text.Append(row.Key).Append(" · before ").Append(Values(row.Before)).Append(" · after ").AppendLine(Values(row.After));
                if(row.QualificationChanged)
                {
                    text.Append("Before qualification: ").AppendLine(row.Before.Qualification);
                    text.Append("After qualification: ").AppendLine(row.After.Qualification);
                }
            }
            return text.ToString();
        }
        private static string Values(BenchElectricalVisualItem item)
        {
            if(item==null) return "absent";
            return "V="+(item.VoltageVolts?.ToString("G9",CultureInfo.InvariantCulture)??"unavailable")
                +" V, I="+(item.CurrentAmps?.ToString("G9",CultureInfo.InvariantCulture)??"undetermined")+" A ["+item.Orientation+"]";
        }
    }
}
