using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class JumperClearanceWorkspace
    {
        private static void Keep(CableClearanceAudit audit, string candidate, List<CableClearanceFinding> target,
            JumperClearanceReport report)
        {
            foreach (var finding in audit.Findings)
                if (finding.Route == candidate || finding.Other == candidate)
                {
                    if (target.Count >= 4096)
                    {
                        report.Complete = false;
                        report.Failure = "Candidate witness retention reached 4096; no missing witness is interpreted as clearance.";
                        return;
                    }
                    target.Add(new CableClearanceFinding
                    {
                        Route = finding.Route,
                        Other = finding.Other,
                        Kind = finding.Kind,
                        Location = finding.Location,
                        SurfaceGapMetres = finding.SurfaceGapMetres
                    });
                }
        }
        private static int Remaining(JumperClearanceReport report)
        {
            return report.Options.ComparisonBudget - report.Comparisons;
        }
        private static void Spend(JumperClearanceReport report, CableClearanceAudit audit)
        {
            report.Comparisons += audit.ComparisonCount;
            report.Complete &= audit.Complete;
            if (!audit.Complete && report.Failure == null)
                report.Failure = "Supplied geometry comparison budget exhausted.";
        }
        private JumperClearanceReport Audit(IReadOnlyList<JumperClearanceRoute> routes, HashSet<string> excluded,
            JumperClearanceOptions options, CancellationToken cancellation)
        {
            var result = new JumperClearanceReport
            {
                Options = options,
                CaptureComplete = _complete,
                CaptureFailure = _failure,
                Complete = true,
                CapturedParts = _entries.Count,
                BodyCount = _bodies.Count,
                ExpectedPeerPairs = (long)routes.Count * (_entries.Count - routes.Count) + (long)routes.Count * (routes.Count - 1) / 2,
                Routes = routes
            };
            var findings = new List<CableClearanceFinding>();
            var peers = new List<JumperClearancePeer>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in _entries)
                used.Add(entry.Id);
            int serial = 0;
            foreach (var route in routes)
            {
                string id;
                do { id = "$candidate.jumper:" + (++serial); } while (!used.Add(id));
                route.CandidateAuditId = id;
            }
            for (int i = 0; i < routes.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var route = routes[i];
                if (Remaining(result) < 1)
                {
                    result.Complete = false;
                    break;
                }
                var body = new CableClearanceAudit(_bodies, Remaining(result));
                body.Add(route.CandidateAuditId, route.CandidatePoints, options.InsulationRadiusMetres,
                    options.SurfaceMarginMetres, route.TerminalAccessMetres);
                route.BodyAndSelfComplete = body.Complete;
                route.BodyAndSelfComparisons = body.ComparisonCount;
                Spend(result, body);
                Keep(body, route.CandidateAuditId, findings, result);
                if (!result.Complete)
                    break;
                foreach (var peer in _entries)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (excluded.Contains(peer.Id))
                        continue;
                    CheckPair(result, route, peer.Id, peer.JumperId, peer.Points, peer.InsulationRadius,
                        peer.TerminalAccess, false, peers, findings);
                    if (!result.Complete)
                        break;
                }
                if (!result.Complete)
                    break;
                for (int j = i + 1; j < routes.Count; j++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var peer = routes[j];
                    CheckPair(result, route, peer.CandidateAuditId, peer.JumperId, peer.CandidatePoints,
                        options.InsulationRadiusMetres, peer.TerminalAccessMetres, true, peers, findings);
                    if (!result.Complete)
                        break;
                }
                if (!result.Complete)
                    break;
            }
            result.PeerChecks = peers.AsReadOnly();
            result.Findings = findings.AsReadOnly();
            if (peers.Count != result.ExpectedPeerPairs)
                result.Complete = false;
            foreach (var route in routes)
                result.Complete &= route.BodyAndSelfComplete;
            cancellation.ThrowIfCancellationRequested();
            result.Validate();
            return result;
        }
        private static void CheckPair(JumperClearanceReport report, JumperClearanceRoute route, string peerId,
            string peerJumperId, IReadOnlyList<BenchCablePoint> peerPoints, double peerRadius, double terminalAccess,
            bool candidatePeer, List<JumperClearancePeer> checks, List<CableClearanceFinding> findings)
        {
            if (Remaining(report) < 1)
            {
                report.Complete = false;
                return;
            }
            var pair = new CableClearanceAudit(new List<BenchCableObstacle>(), Remaining(report));
            pair.Add(peerId, peerPoints, peerRadius, report.Options.SurfaceMarginMetres, terminalAccess);
            int initial = pair.Findings.Count;
            pair.Add(route.CandidateAuditId, route.CandidatePoints, report.Options.InsulationRadiusMetres,
                report.Options.SurfaceMarginMetres, route.TerminalAccessMetres);
            int previous = findings.Count;
            Keep(pair, route.CandidateAuditId, findings, report);
            Spend(report, pair);
            bool complete = pair.Complete && initial < 256;
            checks.Add(new JumperClearancePeer
            {
                CandidateId = route.JumperId,
                PeerCaptureId = peerId,
                PeerJumperId = peerJumperId,
                PeerIsCandidate = candidatePeer,
                Complete = complete,
                Comparisons = pair.ComparisonCount,
                Witnesses = findings.Count - previous
            });
            if (!complete)
            {
                report.Complete = false;
                report.Failure = initial >= 256 ? "Peer self-witness cap saturated before candidate checks; no clearance inference allowed." :
                    "Candidate/peer comparison was incomplete.";
            }
        }
    }
}
