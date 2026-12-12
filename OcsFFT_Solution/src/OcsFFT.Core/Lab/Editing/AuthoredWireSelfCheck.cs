using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class AuthoredWireSelfCheck
    {
        public bool Complete { get; private set; }
        public IReadOnlyList<CableClearanceFinding> Findings { get; private set; }
        public int Comparisons { get; private set; }
        public double CheckedRadius { get; private set; }
        public double OriginalLength { get; private set; }
        public double CandidateLength { get; private set; }
        public bool Passed=>Complete&&Findings.Count==0;
        public static AuthoredWireSelfCheck Analyze(WireRoute route,IReadOnlyList<BenchCablePoint> original,IReadOnlyList<BenchCablePoint> candidate,
            int comparisonBudget=250000)
        {
            if(route==null)
                throw new ArgumentNullException(nameof(route));
            var source=CableGeometry.Snapshot(original,WireRoute.MaximumControlPoints+2);
            var target=CableGeometry.Snapshot(candidate,WireRoute.MaximumControlPoints+2);
            if(CableGeometry.Distance(source[0],target[0])>1e-12||CableGeometry.Distance(source[source.Count-1],target[target.Count-1])>1e-12)
                throw new ArgumentException("Authored self-check requires unchanged resolved endpoints.");
            var audit=new CableClearanceAudit(new List<BenchCableObstacle>(),comparisonBudget);
            audit.Add(route.Id.Value,target,route.RadiusMetres,0,0);
            return new AuthoredWireSelfCheck
            {
                Complete=audit.Complete,Findings=new List<CableClearanceFinding>(audit.Findings).AsReadOnly(),Comparisons=audit.ComparisonCount,
                CheckedRadius=route.RadiusMetres,OriginalLength=CableGeometry.PolylineLength(source),CandidateLength=CableGeometry.PolylineLength(target)
            };
        }
        public void RequirePassed()
        {
            if(!Complete)
                throw new ArgumentException("Candidate self-clearance audit exhausted its budget; persistent geometry edit refused, not assumed clear.");
            if(Findings.Count>0)
                throw new ArgumentException("Candidate has nonlocal self-clearance witnesses; persistent geometry edit refused. "+ToText());
        }
        public string ToText()
        {
            var text=new StringBuilder("CANDIDATE NONLOCAL SELF-CLEARANCE\n");
            text.Append("Complete ").Append(Complete).Append("; findings ").Append(Findings.Count).Append("; bounded comparisons ").Append(Comparisons)
                .Append("; checked insulation radius ").Append(CablePathProfile.F(CheckedRadius)).AppendLine(" m");
            text.Append("Stored chord length change ").Append(CablePathProfile.F(CandidateLength-OriginalLength)).AppendLine(" m");
            foreach(var finding in Findings)
                text.Append(finding.Kind).Append(" at ").Append(CablePathProfile.F(finding.Location.X)).Append(',')
                    .Append(CablePathProfile.F(finding.Location.Y)).Append(',').Append(CablePathProfile.F(finding.Location.Z)).Append(" m; gap ")
                    .Append(finding.SurfaceGapMetres.HasValue?CablePathProfile.F(finding.SurfaceGapMetres.Value):"undefined").AppendLine(" m");
            text.AppendLine("Checks stored candidate chords only, with existing local-arclength exclusions. No body/peer/terminal contact, analytic-arc tube, conductor elasticity or electrical DRC certification.");
            return text.ToString();
        }
    }
}
