using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CableCandidatePeerCheck
    {
        public string Peer { get; internal set; }
        public bool Complete { get; internal set; }
        public int Comparisons { get; internal set; }
        public int Witnesses { get; internal set; }
    }
    public sealed partial class CableCandidateCheck
    {
        public string AuthoredRouteId { get; internal set; }
        public string ExcludedCaptureId { get; internal set; }
        public bool CaptureComplete { get; internal set; }
        public string CaptureFailure { get; internal set; }
        public bool Complete { get; internal set; }
        public int Comparisons { get; internal set; }
        public int Budget { get; internal set; }
        public int Bodies { get; internal set; }
        public int Peers { get; internal set; }
        public double MarginMetres { get; internal set; }
        public double RadiusMetres { get; internal set; }
        public double TerminalAccessMetres { get; internal set; }
        public IReadOnlyList<CableClearanceFinding> Findings { get; internal set; }
        public IReadOnlyList<CableCandidatePeerCheck> PeerChecks { get; internal set; }
        public string Failure { get; internal set; }
        public bool Passed=>CaptureComplete&&Complete&&Failure==null&&Findings.Count==0&&PeerChecks.Count==Peers;
    }
    public sealed class CableCandidateWorkspace
    {
        private readonly List<CableGeometryEntry> _entries=new List<CableGeometryEntry>();
        private readonly List<BenchCableObstacle> _bodies=new List<BenchCableObstacle>();
        private readonly bool _complete;
        private readonly string _failure;
        public CableCandidateWorkspace(IReadOnlyList<CableGeometryEntry> entries,IReadOnlyList<BenchCableObstacle> bodies,bool complete,string failure)
        {
            if(entries==null||bodies==null||entries.Count>1024||bodies.Count>10000)
                throw new ArgumentException("Candidate audit snapshot exceeds bounded capture support.");
            _complete=complete;
            _failure=failure;
            int vertices=0;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in entries)
            {
                if(entry==null||string.IsNullOrWhiteSpace(entry.Id)||!ids.Add(entry.Id)||!double.IsFinite(entry.InsulationRadius)||
                    entry.InsulationRadius<1e-6||entry.InsulationRadius>.01||!double.IsFinite(entry.TerminalAccess)||entry.TerminalAccess<0||entry.TerminalAccess>.1)
                    throw new ArgumentException("Invalid candidate audit captured cable.");
                var points=CableGeometry.Snapshot(entry.Points);
                vertices+=points.Count;
                if(vertices>200000)
                    throw new ArgumentException("Candidate audit snapshot exceeds 200000 vertices.");
                _entries.Add(new CableGeometryEntry {Id=entry.Id,AuthoredRouteId=entry.AuthoredRouteId,JumperId=entry.JumperId,Points=points.AsReadOnly(),
                    InsulationRadius=entry.InsulationRadius,TerminalAccess=entry.TerminalAccess});
            }
            // Reuse the existing body validator before retaining any candidate-check state.
            new CableClearanceAudit(bodies,1);
            foreach(var body in bodies)
                _bodies.Add(new BenchCableObstacle {Left=body.Left,Right=body.Right,Bottom=body.Bottom,Top=body.Top,Height=body.Height,Block=body.Block});
        }
        public CableCaptureInventory Inventory()
        {
            return CableCaptureInventory.Create(_entries.AsReadOnly(),_bodies.AsReadOnly(),_complete,_failure);
        }
        private CableGeometryEntry Original(string route,IReadOnlyList<BenchCablePoint> expected,double radius)
        {
            CableGeometryEntry match=null;
            foreach(var entry in _entries)
            {
                if(entry.AuthoredRouteId!=route)
                    continue;
                if(match!=null)
                    throw new ArgumentException("Authored route maps to multiple captured parts; no ambiguous original exclusion is allowed.");
                match=entry;
            }
            if(match==null)
                throw new ArgumentException("Authored route has no explicit captured identity; coordinate similarity is NOT used as identity.");
            if(match.InsulationRadius!=radius||match.Points.Count!=expected.Count)
                throw new ArgumentException("Captured original differs in radius or point count; rebuild scene before preparation.");
            for(int i=0;i<expected.Count;i++)
                if(CableGeometry.Distance(match.Points[i],expected[i])>1e-10)
                    throw new ArgumentException("Captured original coordinates differ from authored polyline; no stale original exclusion.");
            return match;
        }
        private static void KeepCandidateFindings(CableClearanceAudit audit,string candidate,List<CableClearanceFinding> findings)
        {
            foreach(var finding in audit.Findings)
                if(finding.Route==candidate||finding.Other==candidate)
                    findings.Add(finding);
        }
        public CableCandidateCheck Check(string route,IReadOnlyList<BenchCablePoint> original,IReadOnlyList<BenchCablePoint> candidate,double radius,
            double margin=.001,int budget=250000,CancellationToken cancellation=default(CancellationToken))
        {
            if(string.IsNullOrWhiteSpace(route)||!double.IsFinite(margin)||margin<0||margin>.05||budget<1||budget>2000000)
                throw new ArgumentException("Invalid authored candidate audit identity, margin or budget.");
            var before=CableGeometry.Snapshot(original,66);
            var after=CableGeometry.Snapshot(candidate,66);
            var source=Original(route,before,radius);
            if(CableGeometry.Distance(before[0],after[0])>1e-12||CableGeometry.Distance(before[before.Count-1],after[after.Count-1])>1e-12)
                throw new ArgumentException("Candidate changes captured route terminal endpoints.");
            var result=new CableCandidateCheck
            {
                AuthoredRouteId=route,ExcludedCaptureId=source.Id,CaptureComplete=_complete,CaptureFailure=_failure,
                Complete=true,Budget=budget,Bodies=_bodies.Count,Peers=_entries.Count-1,MarginMetres=margin,RadiusMetres=radius,
                TerminalAccessMetres=source.TerminalAccess
            };
            var findings=new List<CableClearanceFinding>();
            var checks=new List<CableCandidatePeerCheck>();
            string candidateId="candidate";
            var used=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in _entries) used.Add(entry.Id);
            while(used.Contains(candidateId)) candidateId="candidate:"+candidateId;
            cancellation.ThrowIfCancellationRequested();
            var bodyAudit=new CableClearanceAudit(_bodies,budget);
            bodyAudit.Add(candidateId,after,radius,margin,source.TerminalAccess);
            result.Comparisons=bodyAudit.ComparisonCount;
            result.Complete=bodyAudit.Complete;
            KeepCandidateFindings(bodyAudit,candidateId,findings);
            foreach(var peer in _entries)
            {
                cancellation.ThrowIfCancellationRequested();
                if(peer.Id==source.Id)
                    continue;
                int remaining=budget-result.Comparisons;
                if(!result.Complete||remaining<1)
                {
                    result.Complete=false;
                    break;
                }
                // Isolate each pair so unrelated peer/body warnings cannot consume
                // the diagnostic witness cap and hide candidate-specific findings.
                var audit=new CableClearanceAudit(new List<BenchCableObstacle>(),remaining);
                audit.Add(peer.Id,peer.Points,peer.InsulationRadius,margin,peer.TerminalAccess);
                int initial=audit.Findings.Count;
                audit.Add(candidateId,after,radius,margin,source.TerminalAccess);
                int count=findings.Count;
                KeepCandidateFindings(audit,candidateId,findings);
                result.Comparisons+=audit.ComparisonCount;
                result.Complete&=audit.Complete;
                checks.Add(new CableCandidatePeerCheck {Peer=peer.Id,Complete=audit.Complete,Comparisons=audit.ComparisonCount,Witnesses=findings.Count-count});
                // If a very complex peer filled the global witness cap before the
                // candidate arrived, absence of a candidate witness is not evidence.
                if(initial>=256)
                {
                    result.Complete=false;
                    result.Failure="Peer self-findings exhausted witness capacity before candidate comparison.";
                }
            }
            cancellation.ThrowIfCancellationRequested();
            if(checks.Count!=result.Peers)
                result.Complete=false;
            result.Findings=findings.AsReadOnly();
            result.PeerChecks=checks.AsReadOnly();
            return result;
        }
    }
}
