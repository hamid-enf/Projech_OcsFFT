using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum DiscretePlacementIssueKind
    {
        MissingBoard, InvalidComponent, MissingValue, UnsupportedPackage,
        PitchMismatch, OccupiedHole, OccupiedEnvelope, NoFreePlan
    }
    public sealed class DiscretePlacementIssue
    {
        public DiscretePlacementIssueKind Kind { get; }
        public string Detail { get; }
        public string Remedy { get; }
        internal DiscretePlacementIssue(DiscretePlacementIssueKind kind,string detail,string remedy)
        {
            Kind=kind; Detail=detail; Remedy=remedy;
        }
    }
    /// <summary>Explains a failed real insertion search. Does not change pitch,
    /// convert SMD to through-hole, or invent a different electrical node.</summary>
    public sealed class DiscretePlacementAssessment
    {
        public IReadOnlyList<DiscretePlacementIssue> Issues { get; }
        public double? DeclaredPitchMm { get; }
        public double? ClosestHolePairPitchMm { get; }
        public double? PitchDifferenceMm { get; }
        public int CompatibleHolePairCount { get; }
        public int FreeHolePairCount { get; }
        public string Summary { get; }
        private DiscretePlacementAssessment(CircuitGraph graph,IDictionary<ComponentInstanceId,Placement> placements,
            BreadboardWorkspace workspace,BreadboardSeatMap seats,ValueMap values,ComponentInstanceId owner,BoardId boardId)
        {
            var issues=new List<DiscretePlacementIssue>();
            var component=graph?.Component(owner);
            if(component==null||(component.Pins.Count!=2&&!RgbLedModel.IsDefinition(component.Definition.Value)&&!MagneticAssemblyModel.IsDefinition(component.Definition.Value)&&!(component.Pins.Count==3&&PotentiometerModel.Supports(component.Definition.Value))))
            {
                issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.InvalidComponent,"A supported two-terminal component is required.","Choose a supported two-terminal model; multiple windings need their own electrical topology."));
                Issues=issues.AsReadOnly(); Summary=issues[0].Detail; return;
            }
            if(values==null||!values.TryGet(owner,out _))
                issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.MissingValue,"The component has no configured value.","Configure the electrical value before physical insertion."));
            var template=PartLibrary.Resolve(component,values);
            if(template?.Footprint==null)
            {
                issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.UnsupportedPackage,"No supported physical package is bound to this instance.","Select an explicitly supported package, not a visually similar substitution."));
                Issues=issues.AsReadOnly(); Summary=issues[0].Detail; return;
            }
            DeclaredPitchMm=template.Footprint.PinPitchM*1000;
            if(workspace==null||!workspace.TryGet(boardId,out var board))
            {
                issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.MissingBoard,"No selected physical board exists.","Add/select a physical board before inserting through-hole leads."));
                Issues=issues.AsReadOnly(); Summary=issues[0].Detail; return;
            }
            if(component.Pins.Count>2)
            {
                bool found=BreadboardInsertion.FindFreePlacement(graph,placements,workspace,seats,owner,boardId,out var inline,values:values);
                CompatibleHolePairCount=found?1:0; FreeHolePairCount=found?1:0;
                if(!found) issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.NoFreePlan,
                    "No complete multi-terminal inline insertion is available.","Free four independent strips and a package-sized envelope; endpoint-only availability is insufficient."));
                Summary=found?"Complete multi-lead insertion found; all interior pins checked.":issues[issues.Count-1].Detail;
                Issues=issues.AsReadOnly(); return;
            }
            var holes=new List<BreadboardContactLocation>();
            var points=new List<Placement>();
            foreach(var point in board.Definition.EnumerateHolePoints(0))
            {
                double x,y,z;
                board.LocalToWorld(point.X,point.Y,0,out x,out y,out z);
                if(!board.TryGetContactLocationFromWorld(x,y,out var location)) continue;
                holes.Add(location); points.Add(new Placement(x,y,z,0));
            }
            double best=double.PositiveInfinity,closest=0;
            int compatible=0,free=0;
            // A bounded board definition has a finite hole set. Only aligned
            // pairs are candidates, matching the insertion engine's quarter turns.
            for(int a=0;a<points.Count;a++)
            {
                for(int b=a+1;b<points.Count;b++)
                {
                    double dx=points[b].X-points[a].X,dy=points[b].Y-points[a].Y;
                    double c=Math.Cos(board.Placement.RotationRadians),s=Math.Sin(board.Placement.RotationRadians);
                    double localX=dx*c+dy*s,localY=-dx*s+dy*c;
                    if(Math.Abs(localX)>1e-7&&Math.Abs(localY)>1e-7) continue;
                    double pitch=Math.Sqrt(dx*dx+dy*dy);
                    if(pitch<=0) continue;
                    double delta=Math.Abs(pitch-template.Footprint.PinPitchM);
                    if(delta<best) { best=delta; closest=pitch; }
                    if(delta>board.Definition.HoleToleranceM*2) continue;
                    if(board.ElectricalProfile.EffectiveStripId(holes[a])==board.ElectricalProfile.EffectiveStripId(holes[b])) continue;
                    compatible++;
                    if(Occupied(seats,holes[a],owner)||Occupied(seats,holes[b],owner)
                        ||workspace.IsJumperHoleOccupied(holes[a])||workspace.IsJumperHoleOccupied(holes[b])) continue;
                    free++;
                }
            }
            CompatibleHolePairCount=compatible;
            FreeHolePairCount=free;
            if(double.IsFinite(best))
            {
                ClosestHolePairPitchMm=closest*1000;
                PitchDifferenceMm=best*1000;
            }
            if(compatible==0)
                issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.PitchMismatch,
                    "Declared lead pitch "+N(DeclaredPitchMm.Value)+" mm has no aligned, non-shunting hole pair on this board. Closest aligned pitch: "+(ClosestHolePairPitchMm.HasValue?N(ClosestHolePairPitchMm.Value):"none")+" mm.",
                    "Use a genuinely compatible declared lead form/adapter. The library will not stretch leads or change datasheet dimensions silently."));
            else if(free==0)
                issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.OccupiedHole,
                    "Every compatible non-shunting pair has a seated lead or jumper at a required hole.","Free the required holes or choose another physical board."));
            else issues.Add(new DiscretePlacementIssue(DiscretePlacementIssueKind.NoFreePlan,
                "Compatible hole pairs exist, but full insertion was refused by package clearance or attached equipment occupancy.",
                "Inspect package envelopes, instrument tips and free board space. No component was placed."));
            Issues=new ReadOnlyCollection<DiscretePlacementIssue>(issues);
            Summary=issues[issues.Count-1].Detail+Environment.NewLine+issues[issues.Count-1].Remedy;
        }
        public static DiscretePlacementAssessment ExplainFailure(CircuitGraph graph,IDictionary<ComponentInstanceId,Placement> placements,
            BreadboardWorkspace workspace,BreadboardSeatMap seats,ValueMap values,ComponentInstanceId owner,BoardId boardId)
        {
            if(seats==null) throw new ArgumentNullException(nameof(seats));
            return new DiscretePlacementAssessment(graph,placements,workspace,seats,values,owner,boardId);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("PHYSICAL INSERTION ASSESSMENT");
            text.AppendLine(Summary);
            if(DeclaredPitchMm.HasValue)
                text.Append("Declared pitch: ").Append(N(DeclaredPitchMm.Value)).AppendLine(" mm");
            if(ClosestHolePairPitchMm.HasValue)
                text.Append("Closest aligned board pair: ").Append(N(ClosestHolePairPitchMm.Value)).AppendLine(" mm");
            if(PitchDifferenceMm.HasValue)
                text.Append("Absolute pitch difference: ").Append(N(PitchDifferenceMm.Value)).AppendLine(" mm");
            text.Append("Pitch-compatible non-shunting pairs: ").AppendLine(CompatibleHolePairCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Pairs without component/jumper hole occupancy: ").AppendLine(FreeHolePairCount.ToString(CultureInfo.InvariantCulture));
            foreach(var issue in Issues)
            {
                text.AppendLine();
                text.Append(issue.Kind).Append(": ").AppendLine(issue.Detail);
                text.Append("Remedy: ").AppendLine(issue.Remedy);
            }
            text.AppendLine();
            text.AppendLine("Free-hole counts are not successful placement plans: package clearance, board edges, attached instrument tips and exact insertion rules still apply.");
            text.AppendLine("No alternate footprint, resized body, stretched pitch or unrecorded lead bend was substituted. No electrical connection is inferred from visible overlap.");
            return text.ToString();
        }
        private static bool Occupied(BreadboardSeatMap seats,BreadboardContactLocation location,ComponentInstanceId ignored)
        {
            foreach(var seat in seats.Seats)
                if(seat.Pin.Owner!=ignored&&seat.Location.Equals(location)) return true;
            return false;
        }
        private static string N(double value)
        {
            return value.ToString("G9",CultureInfo.InvariantCulture);
        }
    }
}
