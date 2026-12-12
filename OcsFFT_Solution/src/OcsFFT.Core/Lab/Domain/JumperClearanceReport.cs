using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class JumperClearanceReport
    {
        public void Validate()
        {
            if (Options == null || Routes == null || PeerChecks == null || Findings == null || Routes.Count < 1 || Routes.Count > 64 ||
                BodyCount < 0 || BodyCount > 10000 || CapturedParts < Routes.Count || CapturedParts > 1024 ||
                Comparisons < 0 || Comparisons > Options.ComparisonBudget || Findings.Count > 4096)
                throw new InvalidOperationException("Incomplete or over-budget jumper clearance ledger.");
            long expected = (long)Routes.Count * (CapturedParts - Routes.Count) + (long)Routes.Count * (Routes.Count - 1) / 2;
            if (ExpectedPeerPairs != expected || PeerChecks.Count > expected)
                throw new InvalidOperationException("Jumper clearance expected peer coverage changed.");
            var sourceIds = new HashSet<string>(StringComparer.Ordinal);
            var auditIds = new HashSet<string>(StringComparer.Ordinal);
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            int counted = 0;
            bool complete = PeerChecks.Count == expected;
            foreach (var route in Routes)
            {
                if (route == null || string.IsNullOrWhiteSpace(route.JumperId) || !sourceIds.Add(route.JumperId) ||
                    string.IsNullOrWhiteSpace(route.CandidateAuditId) || !auditIds.Add(route.CandidateAuditId) ||
                    string.IsNullOrWhiteSpace(route.ExcludedCaptureId) || !excluded.Add(route.ExcludedCaptureId) ||
                    !double.IsFinite(route.TerminalAccessMetres) || route.TerminalAccessMetres < 0 || route.TerminalAccessMetres > .1 ||
                    route.BodyAndSelfComparisons < 0 || route.OriginalWasAutomatic && route.OriginalExactPolyline)
                    throw new InvalidOperationException("Jumper clearance route identity or body-check ledger changed.");
                ValidatePath(route.OriginalPoints, route.OriginalLengthMetres);
                ValidatePath(route.CandidatePoints, route.CandidateLengthMetres);
                counted += route.BodyAndSelfComparisons;
                complete &= route.BodyAndSelfComplete;
            }
            foreach (string id in auditIds)
                if (excluded.Contains(id))
                    throw new InvalidOperationException("Candidate identity collides with excluded original.");
            var pairs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var peer in PeerChecks)
            {
                if (peer == null || !sourceIds.Contains(peer.CandidateId) || string.IsNullOrWhiteSpace(peer.PeerCaptureId) ||
                    excluded.Contains(peer.PeerCaptureId) || peer.Comparisons < 0 || peer.Witnesses < 0 ||
                    !pairs.Add(peer.CandidateId.Length + ":" + peer.CandidateId + peer.PeerCaptureId))
                    throw new InvalidOperationException("Duplicate, excluded or unknown candidate-peer check.");
                if (peer.PeerIsCandidate && (!auditIds.Contains(peer.PeerCaptureId) || !sourceIds.Contains(peer.PeerJumperId) ||
                    peer.PeerJumperId == peer.CandidateId))
                    throw new InvalidOperationException("Invalid candidate-to-candidate peer check.");
                if (!peer.PeerIsCandidate && auditIds.Contains(peer.PeerCaptureId))
                    throw new InvalidOperationException("Candidate was mislabeled as an unchanged captured peer.");
                counted += peer.Comparisons;
                complete &= peer.Complete;
            }
            if (counted != Comparisons || Complete && !complete)
                throw new InvalidOperationException("Jumper clearance comparison totals or completion flags changed.");
            foreach (var finding in Findings)
            {
                if (finding == null || !auditIds.Contains(finding.Route) && !auditIds.Contains(finding.Other) ||
                    string.IsNullOrWhiteSpace(finding.Kind) || finding.SurfaceGapMetres.HasValue && !double.IsFinite(finding.SurfaceGapMetres.Value))
                    throw new InvalidOperationException("Unknown or nonfinite jumper candidate witness.");
                CableGeometry.ValidatePoint(finding.Location);
            }
        }
        private static void ValidatePath(IReadOnlyList<BenchCablePoint> points, double expectedLength)
        {
            CableGeometry.Snapshot(points);
            double length = CableGeometry.PolylineLength(points);
            if (!double.IsFinite(expectedLength) || expectedLength != length || length <= 0)
                throw new InvalidOperationException("Retained jumper centerline length changed or is nonfinite.");
        }
        public void RequirePassed()
        {
            Validate();
            if (!Passed)
                throw new InvalidOperationException("Jumper clearance refused: " + Status + "; " + (Failure ?? CaptureFailure ?? "inspect candidate witnesses"));
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Q(string value)
        {
            value = value ?? "";
            string first = value.TrimStart();
            if (first.Length > 0 && "=+-@".IndexOf(first[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public string ToText()
        {
            Validate();
            var text = new StringBuilder("JUMPER CANDIDATE / SUPPLIED BODY AND PEER CHECKS\n");
            text.Append("Status ").Append(Status).Append("; complete capture ").Append(CaptureComplete).Append("; complete audit ").Append(Complete).AppendLine();
            text.Append("Candidates ").Append(Routes.Count).Append("; captured parts ").Append(CapturedParts).Append("; body envelopes ").Append(BodyCount)
                .Append("; visited pairs ").Append(PeerChecks.Count).Append('/').Append(ExpectedPeerPairs).AppendLine();
            text.Append("Comparisons ").Append(Comparisons).Append('/').Append(Options.ComparisonBudget).Append("; surface margin ")
                .Append(N(Options.SurfaceMarginMetres)).Append(" m; insulation radius ").Append(N(Options.InsulationRadiusMetres)).AppendLine(" m");
            foreach (var route in Routes)
            {
                text.Append(route.JumperId).Append(": only excluded capture ").Append(route.ExcludedCaptureId).Append("; candidate audit id ")
                    .Append(route.CandidateAuditId).Append("; original/candidate chord lengths ").Append(N(route.OriginalLengthMetres)).Append(" / ")
                    .Append(N(route.CandidateLengthMetres)).AppendLine(" m");
                text.Append("  Original automatic ").Append(route.OriginalWasAutomatic)
                    .Append("; original/candidate direct polyline ").Append(route.OriginalExactPolyline).Append('/').Append(route.CandidateExactPolyline)
                    .Append("; terminal access exclusion ")
                    .Append(N(route.TerminalAccessMetres)).AppendLine(" m");
            }
            if (!string.IsNullOrEmpty(CaptureFailure)) text.Append("Capture failure: ").AppendLine(CaptureFailure);
            if (Failure != null) text.Append("Audit failure: ").AppendLine(Failure);
            foreach (var finding in Findings)
                text.Append(finding.Route).Append(" / ").Append(finding.Other).Append(": ").Append(finding.Kind).Append(" near m ")
                    .Append(N(finding.Location.X)).Append(',').Append(N(finding.Location.Y)).Append(',').Append(N(finding.Location.Z)).AppendLine();
            text.AppendLine("Checks captured centerline polylines against conservative AABBs and peer centerlines. Terminal/shared-endpoint/local-arclength exclusions remain explicit. NOT swept-solid collision, bend fatigue, electrical DRC or physical safety certification.");
            text.AppendLine("Only stable typed jumper identity permits original exclusion. Coincident/nearby peers remain obstacles. Batch candidates are compared with one another, never against their obsolete originals.");
            text.AppendLine("No pass from incomplete capture, unvisited pairs, witness truncation or exhausted budget. Automatic DESTINATION routing is unsupported until actual geometry is explicitly supplied; no hypothetical route receives clearance credit.");
            return text.ToString();
        }
        public string ToCsv()
        {
            Validate();
            var csv = new StringBuilder("# Jumper supplied-clearance diagnostic, not mechanical/electrical certification\n");
            csv.AppendLine("status,capture_complete,audit_complete,candidates,captured_parts,body_envelopes,visited_pairs,expected_pairs,comparisons,budget,margin_m,radius_m,capture_failure,failure");
            csv.Append(Status).Append(',').Append(CaptureComplete).Append(',').Append(Complete).Append(',').Append(Routes.Count).Append(',')
                .Append(CapturedParts).Append(',').Append(BodyCount).Append(',').Append(PeerChecks.Count).Append(',').Append(ExpectedPeerPairs).Append(',')
                .Append(Comparisons).Append(',').Append(Options.ComparisonBudget).Append(',').Append(N(Options.SurfaceMarginMetres)).Append(',')
                .Append(N(Options.InsulationRadiusMetres)).Append(',').Append(Q(CaptureFailure)).Append(',').Append(Q(Failure)).AppendLine();
            csv.AppendLine("jumper_id,candidate_audit_id,excluded_capture_id,original_automatic,original_length_m,candidate_length_m,terminal_access_m,body_self_complete,body_self_comparisons,original_exact_polyline,candidate_exact_polyline");
            foreach (var route in Routes)
                csv.Append(Q(route.JumperId)).Append(',').Append(Q(route.CandidateAuditId)).Append(',').Append(Q(route.ExcludedCaptureId)).Append(',')
                    .Append(route.OriginalWasAutomatic).Append(',').Append(N(route.OriginalLengthMetres)).Append(',').Append(N(route.CandidateLengthMetres)).Append(',')
                    .Append(N(route.TerminalAccessMetres)).Append(',').Append(route.BodyAndSelfComplete).Append(',').Append(route.BodyAndSelfComparisons).Append(',')
                    .Append(route.OriginalExactPolyline).Append(',').Append(route.CandidateExactPolyline).AppendLine();
            csv.AppendLine("candidate,peer_capture,peer_jumper,peer_is_candidate,complete,comparisons,witnesses");
            foreach (var peer in PeerChecks)
                csv.Append(Q(peer.CandidateId)).Append(',').Append(Q(peer.PeerCaptureId)).Append(',').Append(Q(peer.PeerJumperId)).Append(',')
                    .Append(peer.PeerIsCandidate).Append(',').Append(peer.Complete).Append(',').Append(peer.Comparisons).Append(',').Append(peer.Witnesses).AppendLine();
            csv.AppendLine("candidate,other,kind,x_m,y_m,z_m,signed_surface_gap_m");
            foreach (var finding in Findings)
                csv.Append(Q(finding.Route)).Append(',').Append(Q(finding.Other)).Append(',').Append(Q(finding.Kind)).Append(',')
                    .Append(N(finding.Location.X)).Append(',').Append(N(finding.Location.Y)).Append(',').Append(N(finding.Location.Z)).Append(',')
                    .Append(finding.SurfaceGapMetres.HasValue ? N(finding.SurfaceGapMetres.Value) : "undefined").AppendLine();
            csv.AppendLine("jumper,path,vertex,x_m,y_m,z_m");
            foreach (var route in Routes)
                foreach (bool original in new[] { true, false })
                {
                    var points = original ? route.OriginalPoints : route.CandidatePoints;
                    for (int i = 0; i < points.Count; i++)
                        csv.Append(Q(route.JumperId)).Append(',').Append(original ? "captured_original" : "candidate").Append(',').Append(i).Append(',')
                            .Append(N(points[i].X)).Append(',').Append(N(points[i].Y)).Append(',').Append(N(points[i].Z)).AppendLine();
                }
            return csv.ToString();
        }
    }
}
