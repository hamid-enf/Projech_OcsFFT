using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CableGeometryEntry
    {
        public string Id { get; internal set; }
        public string AuthoredRouteId { get; internal set; }
        public string JumperId { get; internal set; }
        public double InsulationRadius { get; internal set; }
        public double TerminalAccess { get; internal set; }
        public IReadOnlyList<BenchCablePoint> Points { get; internal set; }
    }
    public sealed class CableShapePreview
    {
        public string OriginalId { get; internal set; }
        public CableBendPlan Plan { get; internal set; }
        public CablePathProfile OriginalProfile { get; internal set; }
        public CablePathProfile CandidateProfile { get; internal set; }
        public IReadOnlyList<CableClearanceFinding> ClearanceFindings { get; internal set; }
        public bool ClearanceComplete { get; internal set; }
        public bool CaptureComplete { get; internal set; }
        public bool CandidatePassesSuppliedChecks => Plan.AllCornersRounded&&ClearanceComplete&&CaptureComplete&&ClearanceFindings.Count==0;
        public string ToCsv()
        {
            var text=new StringBuilder("# CANDIDATE ONLY; original authored path unchanged; not mechanical certification\n");
            text.Append("# source_id=").Append(CablePathProfile.Csv(OriginalId)).AppendLine();
            text.Append("# supplied_checks_passed=").Append(CandidatePassesSuppliedChecks).Append(",capture_complete=").Append(CaptureComplete)
                .Append(",clearance_complete=").Append(ClearanceComplete).Append(",unrounded_corners=").Append(Plan.Issues.Count).AppendLine();
            text.Append("# analytic_length_m=").Append(CablePathProfile.F(Plan.AnalyticLength)).Append(",chord_length_m=").Append(CablePathProfile.F(Plan.ChordLength)).AppendLine();
            text.Append(CandidateProfile.PointsCsv());
            text.AppendLine("# circular target arc metadata; candidate coordinate polyline approximates these arcs");
            text.AppendLine("corner,radius_m,sweep_rad,tangent_cut_m,chords,max_sagitta_m");
            foreach(var arc in Plan.Bends)
                text.Append(arc.Vertex).Append(',').Append(CablePathProfile.F(arc.Radius)).Append(',').Append(CablePathProfile.F(arc.SweepRadians))
                    .Append(',').Append(CablePathProfile.F(arc.TangentCut)).Append(',').Append(arc.Chords).Append(',').Append(CablePathProfile.F(arc.MaximumSagitta)).AppendLine();
            foreach(var issue in Plan.Issues)
                text.Append("# unrounded,").Append(issue.Vertex).Append(',').Append(CablePathProfile.Csv(issue.Reason)).AppendLine();
            return text.ToString();
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.Append("GEOMETRY PREVIEW FOR ").AppendLine(OriginalId);
            text.AppendLine(CandidatePassesSuppliedChecks?"Supplied candidate checks passed; NOT a mechanical safety certificate.":"Candidate has unrounded corners, clearance witnesses or incomplete checks; inspect before use.");
            text.AppendLine(OriginalProfile.ToText());
            text.AppendLine(Plan.ToText());
            text.Append("Capture complete ").Append(CaptureComplete).Append(" · clearance complete ").Append(ClearanceComplete).Append(" · candidate witnesses ").Append(ClearanceFindings.Count).AppendLine();
            foreach(var finding in ClearanceFindings)
            {
                text.Append(finding.Kind).Append(" / ").Append(finding.Other).Append(" near mm ")
                    .Append(CablePathProfile.F(finding.Location.X*1000)).Append(", ")
                    .Append(CablePathProfile.F(finding.Location.Y*1000)).Append(", ")
                    .Append(CablePathProfile.F(finding.Location.Z*1000)).AppendLine();
            }
            text.AppendLine("Original path is retained. Overlay/export is a candidate only. No topology, persisted control points, conductor dimensions or electrical R/L are changed.");
            return text.ToString();
        }
    }
    public sealed class CableGeometryWorkspace
    {
        private readonly List<CableGeometryEntry> _entries=new List<CableGeometryEntry>();
        private readonly List<BenchCableObstacle> _bodies=new List<BenchCableObstacle>();
        private readonly HashSet<string> _ids=new HashSet<string>(StringComparer.Ordinal);
        private int _vertices;
        public bool CaptureComplete { get; private set; }=true;
        public string CaptureFailure { get; private set; }="";
        public IReadOnlyList<CableGeometryEntry> Entries => _entries.AsReadOnly();
        public CableGeometryWorkspace(IReadOnlyList<BenchCableObstacle> bodies)
        {
            if(bodies==null)
                throw new ArgumentNullException(nameof(bodies));
            foreach(var b in bodies)
            {
                if(b==null)
                    throw new ArgumentException("Null cable body envelope.");
                _bodies.Add(new BenchCableObstacle {Left=b.Left,Right=b.Right,Bottom=b.Bottom,Top=b.Top,Height=b.Height,Block=b.Block});
            }
        }
        public CableCandidateWorkspace CandidateSnapshot()
        {
            return new CableCandidateWorkspace(_entries,_bodies,CaptureComplete,CaptureFailure);
        }
        public JumperClearanceWorkspace JumperSnapshot()
        {
            return new JumperClearanceWorkspace(_entries, _bodies, CaptureComplete, CaptureFailure);
        }
        public void MarkIncomplete(string reason)
        {
            CaptureComplete=false;
            CaptureFailure=reason??"Unspecified geometry capture failure.";
        }
        public void Add(string id,IReadOnlyList<BenchCablePoint> points,double radius,double terminalAccess,string authoredRouteId=null,string jumperId=null)
        {
            if(string.IsNullOrWhiteSpace(id)||_ids.Contains(id)||!double.IsFinite(radius)||radius<1e-6||radius>.01
                ||!double.IsFinite(terminalAccess)||terminalAccess<0||terminalAccess>.1
                ||authoredRouteId!=null&&string.IsNullOrWhiteSpace(authoredRouteId)
                ||jumperId!=null&&string.IsNullOrWhiteSpace(jumperId)
                ||authoredRouteId!=null&&jumperId!=null)
                throw new ArgumentException("Invalid/duplicate cable geometry entry or conflicting typed route identities.");
            var snapshot=CableGeometry.Snapshot(points);
            if(_entries.Count>=1024||_vertices+snapshot.Count>200000)
            {
                MarkIncomplete("Geometry capture exceeds 1024 path parts or 200000 vertices.");
                return;
            }
            _ids.Add(id);
            _vertices+=snapshot.Count;
            _entries.Add(new CableGeometryEntry
            {
                Id=id,AuthoredRouteId=authoredRouteId,JumperId=jumperId,
                Points=snapshot.AsReadOnly(),
                InsulationRadius=radius,
                TerminalAccess=terminalAccess
            });
        }
        public CableGeometryEntry Entry(int oneBasedIndex)
        {
            if(oneBasedIndex<1||oneBasedIndex>_entries.Count)
                throw new ArgumentOutOfRangeException(nameof(oneBasedIndex),"Choose a captured route-part index from 1 to "+_entries.Count+".");
            return _entries[oneBasedIndex-1];
        }
        public CableShapePreview Preview(int oneBasedIndex,double bendRadius,double chordTolerance,int workBudget=250000,CancellationToken cancellation=default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            var selected=Entry(oneBasedIndex);
            var plan=CableCircularBends.Create(selected.Points,bendRadius,chordTolerance,cancellation:cancellation);
            var audit=new CableClearanceAudit(_bodies,workBudget);
            foreach(var entry in _entries)
            {
                cancellation.ThrowIfCancellationRequested();
                if(entry.Id==selected.Id)
                    continue;
                audit.Add(entry.Id,entry.Points,entry.InsulationRadius,terminalAccess:entry.TerminalAccess);
            }
            string candidateId="candidate:"+selected.Id;
            while(_ids.Contains(candidateId))
                candidateId="candidate:"+candidateId;
            double sagitta=0;
            foreach(var arc in plan.Bends)
                sagitta=Math.Max(sagitta,arc.MaximumSagitta);
            audit.Add(candidateId,plan.Points,selected.InsulationRadius,clearance:.001+2*sagitta,terminalAccess:selected.TerminalAccess);
            var findings=new List<CableClearanceFinding>();
            foreach(var finding in audit.Findings)
            {
                if(finding.Route==candidateId||finding.Other==candidateId)
                    findings.Add(finding);
            }
            cancellation.ThrowIfCancellationRequested();
            return new CableShapePreview
            {
                OriginalId=selected.Id,
                Plan=plan,
                OriginalProfile=CablePathProfile.Analyze(selected.Id,selected.Points,bendRadius),
                CandidateProfile=CablePathProfile.Analyze(candidateId,plan.Points,bendRadius),
                ClearanceFindings=findings.AsReadOnly(),
                ClearanceComplete=audit.Complete,
                CaptureComplete=CaptureComplete
            };
        }
        public string Summary(double requestedRadius)
        {
            var text=new StringBuilder("CAPTURED CABLE GEOMETRY · REBUILD-LOCAL ROUTE PARTS\n");
            text.Append("Parts ").Append(_entries.Count).Append(" · vertices ").Append(_vertices).Append(" · complete ").Append(CaptureComplete).AppendLine();
            if(!CaptureComplete)
                text.Append("INCOMPLETE: ").AppendLine(CaptureFailure);
            for(int i=0;i<_entries.Count;i++)
            {
                var entry=_entries[i];
                var p=CablePathProfile.Analyze(entry.Id,entry.Points,requestedRadius);
                text.Append(i+1).Append(" / ").Append(entry.Id).Append(" · ").Append(CablePathProfile.F(p.LengthMetres*1000)).Append(" mm · radius warnings ").Append(p.RadiusWarnings).AppendLine();
            }
            text.AppendLine("A physical cable may contain multiple parts (connector/free lead/angular legs). Do not sum fragments as a guaranteed installed conductor cut length. Indices change on scene rebuild.");
            return text.ToString();
        }
    }
}
