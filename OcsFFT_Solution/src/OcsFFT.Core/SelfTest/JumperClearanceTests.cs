using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core
{
    internal static class JumperClearanceTests
    {
        private static BreadboardContactLocation Hole(BreadboardInstance board, int strip)
        {
            var definition = board.Definition.Strips[strip];
            return new BreadboardContactLocation(board.Id, new NetId(definition.Id), 0, definition.Kind);
        }
        private static BreadboardJumper Wire(BreadboardInstance board, string id, int first, int last, double height)
        {
            var a = Hole(board, first);
            var b = Hole(board, last);
            double x, y;
            board.Definition.TryGetHolePosition(a, out x, out y);
            return new BreadboardJumper(id, a, b, JumperRole.Signal, "#E6B84D",
                ParameterSpec.Exact("R", "ohm", .02, new Provenance(SourceKind.UserDefined, "synthetic clearance fixture")),
                new[] { new WireRoutePoint(x, y, height) }, JumperConductorModel.Estimate(false));
        }
        private static bool Refuses(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            return false;
        }
        private static List<BenchCablePoint> Path(BreadboardWorkspace workspace, BreadboardJumper wire)
        {
            var points = new List<BenchCablePoint>();
            foreach (var p in JumperAuthoredPath.Rounded(workspace, wire))
                points.Add(new BenchCablePoint(p.X, p.Y, p.Z));
            return points;
        }
        public static void Run()
        {
            var workspace = BreadboardWorkspace.CreateDefault(null);
            var board = workspace.Boards[0];
            var wire = Wire(board, "jumper.clearance.a", 0, 1, .012);
            workspace.AddJumper(wire);
            var target = JumperBendOperations.Translate(wire, new WireRoutePoint(.002, 0, 0));
            var candidate = new JumperRouteCandidate(workspace, wire, target);
            var geometry = new CableGeometryWorkspace(Array.Empty<BenchCableObstacle>());
            var sourcePath = Path(workspace, wire);
            geometry.Add("capture.a", sourcePath, .00055, .008, jumperId: wire.Id);
            var snapshot = geometry.JumperSnapshot();
            var report = snapshot.Check(workspace, new[] { candidate });
            report.Validate();
            SelfTestHost.Check(report.Routes.Count == 1 && report.Routes[0].ExcludedCaptureId == "capture.a" &&
                report.ExpectedPeerPairs == 0 && report.PeerChecks.Count == 0,
                "jumper clearance: typed original is the only excluded path; no invented peer pairs");
            SelfTestHost.Check(report.ToCsv().Contains("candidate_audit_id") && report.ToText().Contains("NOT swept-solid"),
                "jumper clearance: ledger retains exact identities and approximation limitations");
            sourcePath.Clear();
            SelfTestHost.Check(report.Routes[0].OriginalPoints.Count > 2,
                "jumper clearance: capture owns its path independently of caller list");
            var unmapped = new CableGeometryWorkspace(Array.Empty<BenchCableObstacle>());
            unmapped.Add("same.geometry", Path(workspace, wire), .00055, .008);
            SelfTestHost.Check(Refuses(() => unmapped.JumperSnapshot().Check(workspace, new[] { candidate })),
                "jumper clearance: coordinate similarity cannot substitute for stable typed source identity");
            geometry.Add("duplicate.identity", Path(workspace, wire), .00055, .008, jumperId: wire.Id);
            SelfTestHost.Check(Refuses(() => geometry.JumperSnapshot().Check(workspace, new[] { candidate })),
                "jumper clearance: ambiguous split/duplicate source identity is refused");
            var incomplete = new CableGeometryWorkspace(Array.Empty<BenchCableObstacle>());
            incomplete.Add("capture.a", Path(workspace, wire), .00055, .008, jumperId: wire.Id);
            incomplete.MarkIncomplete("synthetic missing body");
            var incompleteReport = incomplete.JumperSnapshot().Check(workspace, new[] { candidate });
            SelfTestHost.Check(!incompleteReport.Passed && Refuses(incompleteReport.RequirePassed),
                "jumper clearance: incomplete capture cannot pass even with zero witnesses");
            SelfTestHost.Check(Refuses(() => incomplete.JumperSnapshot().CapturedBends(workspace, wire)),
                "jumper clearance: incomplete capture cannot supply trusted editable anchors");
            var automatic = JumperEditValue.WithBends(target, Array.Empty<WireRoutePoint>());
            SelfTestHost.Check(Refuses(() => new JumperRouteCandidate(workspace, wire, automatic)),
                "jumper clearance: unknown automatic destination is never credited as a checked route");
            var budget = snapshot.Check(workspace, new[] { candidate }, new JumperClearanceOptions(budget: 1));
            SelfTestHost.Check(!budget.Passed && budget.Comparisons <= 1 && Refuses(budget.RequirePassed),
                "jumper clearance: exhausted budget refuses without overspend or partial pass");
            var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            bool cancellationObserved = false;
            try { snapshot.Check(workspace, new[] { candidate }, cancellation: cancelled.Token); }
            catch (OperationCanceledException) { cancellationObserved = true; }
            cancelled.Dispose();
            SelfTestHost.Check(cancellationObserved, "jumper clearance: pre-cancelled audit never publishes partial report");
            var withPeer = new CableGeometryWorkspace(Array.Empty<BenchCableObstacle>());
            withPeer.Add("capture.a", Path(workspace, wire), .00055, .008, jumperId: wire.Id);
            withPeer.Add("coincident.peer", candidate.Points, .00055, .008);
            var collision = withPeer.JumperSnapshot().Check(workspace, new[] { candidate });
            SelfTestHost.Check(!collision.Passed && collision.ExpectedPeerPairs == 1 && collision.PeerChecks.Count == 1,
                "jumper clearance: coincident unmapped peer remains an obstacle, not an original-path exclusion");
            workspace.ReplaceJumper(target);
            SelfTestHost.Check(Refuses(() => snapshot.Check(workspace, new[] { candidate })),
                "jumper clearance: changed source after candidate preparation refuses");
        }
    }
    internal static class JumperBatchEditTests
    {
        private static BreadboardContactLocation Hole(BreadboardInstance board, int strip)
        {
            var d = board.Definition.Strips[strip];
            return new BreadboardContactLocation(board.Id, new NetId(d.Id), 0, d.Kind);
        }
        private static bool Refuses(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            return false;
        }
        public static void Run()
        {
            var workspace = BreadboardWorkspace.CreateDefault(null);
            var board = workspace.Boards[0];
            var first = new BreadboardJumper("jumper.batch.a", Hole(board, 0), Hole(board, 1), JumperRole.Signal, "#E6B84D",
                ParameterSpec.Exact("R", "ohm", .02, new Provenance(SourceKind.UserDefined, "synthetic batch fixture")),
                new[] { new WireRoutePoint(0, 0, .014) }, JumperConductorModel.Estimate(false));
            var second = new BreadboardJumper("jumper.batch.b", Hole(board, 2), Hole(board, 3), JumperRole.Signal, "#E6B84D",
                JumperEditValue.Copy(first.Resistance), new[] { new WireRoutePoint(.02, 0, .02) }, JumperEditValue.Copy(first.Conductor));
            workspace.AddJumper(first);
            workspace.AddJumper(second);
            var context = new JumperEditContext(workspace, new BreadboardSeatMap());
            var a = JumperBendOperations.Retarget(workspace, first, first.Start, second.End, true);
            var b = JumperBendOperations.Retarget(workspace, second, second.Start, first.End, true);
            SelfTestHost.Check(Refuses(() => context.ValidateCandidate(a, a.Id)),
                "jumper batch: individual endpoint edit correctly sees currently occupied destination");
            var replacements = new[] { a, b };
            var change = new JumperBatchChange(context, replacements, "Synthetic endpoint swap");
            var history = new JumperBatchHistory(2);
            SelfTestHost.Check(change.ChangesElectricalModel && change.ContactChanges == 2,
                "jumper batch: final-state swap explicitly declares both electrical contact changes");
            SelfTestHost.Check(Refuses(() => history.Commit(change, context, false)) && history.UndoCount == 0 &&
                JumperEditValue.Same(JumperEditValue.Find(workspace, first.Id), first),
                "jumper batch: missing acknowledgement leaves all sources and history intact");
            history.Commit(change, context, true);
            SelfTestHost.Check(JumperEditValue.Same(JumperEditValue.Find(workspace, a.Id), a) &&
                JumperEditValue.Same(JumperEditValue.Find(workspace, b.Id), b) && history.UndoCount == 1,
                "jumper batch: endpoint swap commits as one final-state model replacement");
            history.Undo(context, true);
            SelfTestHost.Check(JumperEditValue.Same(JumperEditValue.Find(workspace, first.Id), first) &&
                JumperEditValue.Same(JumperEditValue.Find(workspace, second.Id), second) && history.RedoCount == 1,
                "jumper batch: one undo restores both complete source states");
            var blocked = new JumperEditContext(workspace, context.Seats, hole => hole.Equals(a.End));
            SelfTestHost.Check(Refuses(() => history.Redo(blocked, true)) && history.RedoCount == 1 &&
                JumperEditValue.Same(JumperEditValue.Find(workspace, first.Id), first),
                "jumper batch: live instrument occupancy refuses entire redo without consuming history");
            var draft = JumperBatchText.FromWorkspace(workspace, new[] { first.Id, second.Id });
            string text = JumperBatchText.Format(draft);
            var parsed = JumperBatchText.Parse(text);
            SelfTestHost.Check(parsed.Jumpers.Count == 2 && parsed.Build(context).Count == 2,
                "jumper batch: strict multi-block draft roundtrips explicit identity and frame controls");
            SelfTestHost.Check(Refuses(() => JumperBatchText.Parse(text.Replace("finish|" + first.Id, "finish|wrong.id"))),
                "jumper batch: mismatched block terminator refuses instead of silently merging identities");
            SelfTestHost.Check(Refuses(() => JumperBatchText.FromWorkspace(workspace, new[] { first.Id, first.Id })),
                "jumper batch: duplicate selection cannot masquerade as two independent originals");
            SelfTestHost.Check(Refuses(() => workspace.ReplaceJumpersAtomically(new[] { a })) &&
                JumperEditValue.Same(JumperEditValue.Find(workspace, first.Id), first),
                "jumper batch: final physical-hole conflict refuses atomically even through workspace API");
            history.Redo(context, true);
            workspace.ReplaceJumper(JumperBendOperations.Translate(a, new WireRoutePoint(.001, 0, 0)));
            SelfTestHost.Check(Refuses(() => history.Undo(context, true)) && history.UndoCount == 1 &&
                JumperEditValue.Same(JumperEditValue.Find(workspace, b.Id), b),
                "jumper batch: intervening change to one member prevents partial undo of any other member");
        }
    }
}
