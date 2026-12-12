using System;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class CableCandidateCheck
    {
        public void RequirePassed()
        {
            if(!CaptureComplete)
                throw new InvalidOperationException("Scene capture incomplete; geometry application refused: "+CaptureFailure);
            if(!Complete)
                throw new InvalidOperationException("Candidate body/peer audit incomplete or budget exhausted; geometry application refused.");
            if(Failure!=null)
                throw new InvalidOperationException("Candidate audit failed: "+Failure);
            if(Findings.Count>0)
                throw new InvalidOperationException("Candidate has body/peer/self proximity witnesses; application refused. "+ToText());
            if(PeerChecks.Count!=Peers)
                throw new InvalidOperationException("Not every captured peer was checked; application refused.");
        }
        public string ToText()
        {
            var text=new StringBuilder("AUTHORED CANDIDATE BODY / PEER GATE\n");
            text.Append("Authored route ").Append(AuthoredRouteId).Append("; only excluded capture ").Append(ExcludedCaptureId).AppendLine();
            text.Append("Gate ").Append(Passed?"PASSED SUPPLIED CHECKS":"REFUSED / INCOMPLETE / WITNESSES")
                .Append("; capture complete ").Append(CaptureComplete).Append("; audit complete ").Append(Complete).AppendLine();
            text.Append("Bodies ").Append(Bodies).Append("; captured peers ").Append(Peers).Append("; checked peers ").Append(PeerChecks.Count)
                .Append("; comparisons ").Append(Comparisons).Append('/').Append(Budget).AppendLine();
            text.Append("Insulation radius ").Append(CablePathProfile.F(RadiusMetres)).Append(" m; requested surface margin ")
                .Append(CablePathProfile.F(MarginMetres)).Append(" m; endpoint access exclusion ").Append(CablePathProfile.F(TerminalAccessMetres)).AppendLine(" m");
            if(!string.IsNullOrEmpty(CaptureFailure)) text.Append("Capture: ").AppendLine(CaptureFailure);
            if(Failure!=null) text.Append("Failure: ").AppendLine(Failure);
            foreach(var peer in PeerChecks)
                text.Append("Peer ").Append(peer.Peer).Append(": complete ").Append(peer.Complete).Append("; comparisons ")
                    .Append(peer.Comparisons).Append("; candidate witnesses ").Append(peer.Witnesses).AppendLine();
            foreach(var finding in Findings)
                text.Append(finding.Kind).Append(" / ").Append(finding.Other).Append(" at m ")
                    .Append(CablePathProfile.F(finding.Location.X)).Append(',').Append(CablePathProfile.F(finding.Location.Y)).Append(',')
                    .Append(CablePathProfile.F(finding.Location.Z)).Append("; signed gap ")
                    .Append(finding.SurfaceGapMetres.HasValue?CablePathProfile.F(finding.SurfaceGapMetres.Value):"undefined").AppendLine(" m");
            text.AppendLine("Checks captured polylines and conservative body AABBs only. Terminal-access, shared-endpoint and local-arclength exclusions remain in effect. Not exact swept-solid collision, connector contact, bend fatigue or electrical DRC certification.");
            text.AppendLine("Only the stable-identity original is excluded. Similar/coincident peers are NOT excluded by coordinates. Incomplete capture, budget exhaustion and unvisited peers refuse, never imply a pass.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Authored route candidate supplied-clearance gate; not exact solid or electrical certification\n");
            csv.Append("# authored_route=").Append(CablePathProfile.Csv(AuthoredRouteId)).Append(",excluded_capture=")
                .Append(CablePathProfile.Csv(ExcludedCaptureId)).AppendLine();
            csv.Append("# passed=").Append(Passed).Append(",capture_complete=").Append(CaptureComplete).Append(",audit_complete=").Append(Complete)
                .Append(",comparisons=").Append(Comparisons).Append(",budget=").Append(Budget).AppendLine();
            csv.Append("# bodies=").Append(Bodies).Append(",captured_peers=").Append(Peers).Append(",checked_peers=").Append(PeerChecks.Count).AppendLine();
            csv.Append("# radius_m=").Append(CablePathProfile.F(RadiusMetres)).Append(",surface_margin_m=").Append(CablePathProfile.F(MarginMetres))
                .Append(",terminal_access_m=").Append(CablePathProfile.F(TerminalAccessMetres)).AppendLine();
            csv.Append("# capture_failure=").Append(CablePathProfile.Csv(CaptureFailure??"")).Append(",failure=").Append(CablePathProfile.Csv(Failure??"")).AppendLine();
            csv.AppendLine("peer,complete,comparisons,candidate_witnesses");
            foreach(var peer in PeerChecks)
                csv.Append(CablePathProfile.Csv(peer.Peer)).Append(',').Append(peer.Complete).Append(',').Append(peer.Comparisons).Append(',').Append(peer.Witnesses).AppendLine();
            csv.AppendLine("route,other,kind,x_m,y_m,z_m,signed_surface_gap_m");
            foreach(var finding in Findings)
                csv.Append(CablePathProfile.Csv(finding.Route)).Append(',').Append(CablePathProfile.Csv(finding.Other)).Append(',')
                    .Append(CablePathProfile.Csv(finding.Kind)).Append(',').Append(CablePathProfile.F(finding.Location.X)).Append(',')
                    .Append(CablePathProfile.F(finding.Location.Y)).Append(',').Append(CablePathProfile.F(finding.Location.Z)).Append(',')
                    .Append(finding.SurfaceGapMetres.HasValue?CablePathProfile.F(finding.SurfaceGapMetres.Value):"undefined").AppendLine();
            return csv.ToString();
        }
    }
}
