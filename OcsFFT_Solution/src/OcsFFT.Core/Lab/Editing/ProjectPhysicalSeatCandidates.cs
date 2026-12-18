using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class PhysicalSeatCandidate
    {
        public Placement Pose { get; }
        public IReadOnlyDictionary<string,BreadboardContactLocation> Targets { get; }
        public double TranslationFromCurrent { get; }
        public double RotationFromCurrent { get; }
        public double Insertion { get; }
        internal PhysicalSeatCandidate(Placement pose,Placement previous,IDictionary<string,BreadboardContactLocation> targets,double insertion)
        {
            Pose=pose;
            Targets=new System.Collections.ObjectModel.ReadOnlyDictionary<string,BreadboardContactLocation>(new Dictionary<string,BreadboardContactLocation>(targets,StringComparer.Ordinal));
            double dx=pose.X-previous.X,dy=pose.Y-previous.Y,dz=pose.Z-previous.Z;
            TranslationFromCurrent=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            RotationFromCurrent=PhysicalMountGeometry.AngleDifference(pose.RotationRadians,previous.RotationRadians);
            Insertion=insertion;
        }
        public string Assignments()
        {
            return "# REVIEW ONLY; adopt actual seating explicitly\n"+string.Join("\n",Targets.Select(pair=>pair.Key+","+pair.Value.StripId.Value+","+pair.Value.Position.ToString(CultureInfo.InvariantCulture)));
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.Append("Translation from current body pose: ").Append(TranslationFromCurrent.ToString("G8",CultureInfo.InvariantCulture)).AppendLine(" m");
            text.Append("Rotation from current pose: ").Append((RotationFromCurrent*180/Math.PI).ToString("G8",CultureInfo.InvariantCulture)).AppendLine(" degrees");
            text.Append("Insertion depth: ").Append(Insertion.ToString("G8",CultureInfo.InvariantCulture)).AppendLine(" m");
            text.AppendLine("Actual fixed lead endpoints fit distinct free apertures by one rigid planar pose. This is a declared-geometry candidate, not mechanical CAD qualification, electrical auto-wiring or proof that the chosen circuit is correct.");
            text.AppendLine(Assignments());
            return text.ToString();
        }
    }
    public sealed class PhysicalSeatCandidateSearch
    {
        private sealed class Hole
        {
            public BreadboardContactLocation Location;
            public double X;
            public double Y;
            public double Z;
        }
        public IReadOnlyList<PhysicalSeatCandidate> Candidates { get; }
        public int TestedPoses { get; }
        public int VisitedAnchorPairs { get; }
        public bool BudgetExhausted { get; }
        public int OccupiedApertures { get; }
        public int AvailableApertures { get; }
        public bool Truncated { get; }
        public string Scope { get; }
        private PhysicalSeatCandidateSearch(IEnumerable<PhysicalSeatCandidate> candidates,int tested,int occupied,int available,bool truncated,string scope,int visitedAnchorPairs=0,bool budgetExhausted=false)
        {
            Candidates=Array.AsReadOnly(candidates.OrderBy(c=>c.TranslationFromCurrent).ThenBy(c=>Math.Abs(c.RotationFromCurrent)).ToArray());
            TestedPoses=tested;
            VisitedAnchorPairs=visitedAnchorPairs;
            BudgetExhausted=budgetExhausted;
            OccupiedApertures=occupied;
            AvailableApertures=available;
            Truncated=truncated;
            Scope=scope;
        }
        public static PhysicalSeatCandidateSearch Find(LabProject project,ComponentInstanceId id,BoardId boardId,double insertion=.001,int maximumCandidates=24,bool independentStrips=false,PhysicalMountSearchLimits limits=null)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            if(maximumCandidates<1||maximumCandidates>128) throw new ArgumentException("Explicit candidate bound must be 1..128.");
            if(!double.IsFinite(insertion)||insertion<ProjectPhysicalSeating.MinimumInsertion||insertion>ProjectPhysicalSeating.MaximumInsertion)
                throw new ArgumentException("Supported explicit insertion depth required.");
            limits=limits??PhysicalMountSearchLimits.Discovery;
            var part=project.PhysicalParts.Require(id);
            if(!project.Breadboards.TryGet(boardId,out var board)) throw new ArgumentException("Existing actual board required.");
            if(!project.Placements.TryGet(id,out var previous)) throw new ArgumentException("Actual retained construction has no persisted body pose.");
            var inventory=ProjectPhysicalContactInventory.Inspect(project);
            var occupied=new HashSet<BreadboardContactLocation>(inventory.Occupants.Where(o=>o.Location.BoardId==boardId&&!(o.Kind=="retained-package-lead"&&o.Identity==id.Value)).Select(o=>o.Location));
            var holes=new List<Hole>();
            foreach(var strip in board.Definition.Strips)
                for(int position=0;position<strip.Count;position++)
                {
                    var location=new BreadboardContactLocation(boardId,new NetId(strip.Id),position,strip.Kind);
                    if(occupied.Contains(location)) continue;
                    strip.GetHolePosition(position,out double x,out double y);
                    board.LocalToWorld(x,y,-insertion,out double wx,out double wy,out double wz);
                    holes.Add(new Hole {Location=location,X=wx,Y=wy,Z=wz});
                }
            if(holes.Count>2048) throw new ArgumentException("Candidate discovery supports at most 2048 available holes on one board; use explicit manual assignments for larger boards.");
            var apertureIndex=new PhysicalApertureIndex(holes.Select(h=>(h.X,h.Y,h.Z)),ProjectPhysicalSeating.PositionTolerance);
            var names=part.Pins.ToArray();
            if(names.Length<2) throw new ArgumentException("At least two fixed actual package leads required to determine candidate orientation.");
            var points=names.Select(pin=>part.LocalEndpoint(pin)).ToArray();
            int anchor=0,second=-1;
            double longest=0;
            for(int a=0;a<points.Length;a++)
                for(int b=a+1;b<points.Length;b++)
                {
                    double dx=points[b].X-points[a].X,dy=points[b].Y-points[a].Y;
                    double distance=dx*dx+dy*dy;
                    if(distance>longest)
                    {
                        longest=distance;
                        anchor=a;
                        second=b;
                    }
                }
            if(second<0||longest<1e-12) throw new ArgumentException("Actual pin pattern has no supported planar anchor baseline.");
            double length=Math.Sqrt(longest);
            double localAngle=Math.Atan2(points[second].Y-points[anchor].Y,points[second].X-points[anchor].X);
            var order=holes.OrderBy(h=>Math.Pow(h.X-previous.X,2)+Math.Pow(h.Y-previous.Y,2)).ToArray();
            var candidates=new List<PhysicalSeatCandidate>();
            var seen=new HashSet<string>(StringComparer.Ordinal);
            int tested=0;
            bool truncated=false;
            bool budgetExhausted=false;
            int visited=0;
            foreach(var first in order)
            {
                foreach(var other in order)
                {
                    if(first==other) continue;
                    if(visited>=limits.AnchorPairBudget)
                    {
                        budgetExhausted=true;
                        truncated=true;
                        break;
                    }
                    visited++;
                    double dx=other.X-first.X,dy=other.Y-first.Y;
                    if(Math.Abs(Math.Sqrt(dx*dx+dy*dy)-length)>ProjectPhysicalSeating.PositionTolerance) continue;
                    tested++;
                    double angle=Math.Atan2(dy,dx)-localAngle;
                    // Orthogonal lattice law: a seated body heading is a
                    // multiple of 90° only — the reported "parts arrive at
                    // 45°" defect. Diagonal anchor pairs are skipped here so
                    // the axis-aligned seat (nearest current pose first)
                    // wins instead of a diagonal body on the hole grid.
                    double lattice=Math.Round(angle/(Math.PI/2))*(Math.PI/2);
                    if(Math.Abs(PhysicalMountGeometry.AngleDifference(angle,lattice))>1e-6) continue;
                    double co=Math.Cos(angle),si=Math.Sin(angle);
                    double px=first.X-co*points[anchor].X+si*points[anchor].Y;
                    double py=first.Y-si*points[anchor].X-co*points[anchor].Y;
                    double pz=first.Z-points[anchor].Z;
                    if(!limits.Accepts(previous,new Placement(px,py,pz,angle))) continue;
                    var targets=new Dictionary<string,BreadboardContactLocation>(StringComparer.Ordinal);
                    bool fits=true;
                    for(int pin=0;pin<points.Length;pin++)
                    {
                        double x=px+co*points[pin].X-si*points[pin].Y;
                        double y=py+si*points[pin].X+co*points[pin].Y;
                        double z=pz+points[pin].Z;
                        if(!apertureIndex.FindUnique(x,y,z,out int nearby)||targets.Values.Contains(holes[nearby].Location))
                        {
                            fits=false;
                            break;
                        }
                        targets.Add(names[pin],holes[nearby].Location);
                    }
                    if(!fits) continue;
                    if((part.Carrier!=null||independentStrips)&&targets.Values.Select(t=>t.StripId).Distinct().Count()!=targets.Count) continue;
                    string key=string.Join(";",names.Select(n=>n+":"+targets[n]));
                    if(!seen.Add(key)) continue;
                    try
                    {
                        var pose=ProjectPhysicalSeating.Fit(project,id,targets,insertion);
                        if(!limits.Accepts(previous,pose)) continue;
                        if(limits.CheckRetainedBodies) PhysicalRetainedClearance.RequireClear(project,id,pose);
                        candidates.Add(new PhysicalSeatCandidate(pose,previous,targets,insertion));
                    }
                    catch(ArgumentException)
                    {
                        // Every candidate must pass the exact same retained
                        // geometry validation as explicit manual seating.
                        continue;
                    }
                    if(candidates.Count>=maximumCandidates)
                    {
                        truncated=true;
                        break;
                    }
                }
                if(truncated) break;
            }
            return new PhysicalSeatCandidateSearch(candidates,tested,occupied.Count,holes.Count,truncated,
                "All actual free apertures on "+boardId+"; ordered anchor search nearest current body position. The result limit truncates discovery and is not a global minimum-placement optimizer. "+limits.Scope,visited,budgetExhausted);
        }
        public string Describe()
        {
            var text=new StringBuilder(Scope+"\n");
            text.Append(VisitedAnchorPairs).AppendLine(" anchor pairs visited within explicit work budget");
            if(BudgetExhausted) text.AppendLine("Work budget exhausted: no-fit is NOT established; use explicit hole assignments or increase the bounded discovery budget.");
            text.Append(TestedPoses).Append(" compatible anchor baselines examined; ").Append(AvailableApertures).Append(" available apertures; ").Append(OccupiedApertures).AppendLine(" occupied apertures");
            text.Append(Candidates.Count).Append(Truncated?" candidates retained (bounded, search truncated)":" candidates retained (anchor search exhausted)").AppendLine();
            if(Candidates.Count==0) text.AppendLine("No supported rigid fixed-lead pattern found at this insertion depth. Flexible or bent leads, bridging multiple boards, virtual inline footprints and moving connector contacts are not substituted.");
            for(int index=0;index<Candidates.Count;index++)
                text.Append("CANDIDATE ").Append(index+1).AppendLine().AppendLine(Candidates[index].Describe());
            return text.ToString();
        }
    }
}
