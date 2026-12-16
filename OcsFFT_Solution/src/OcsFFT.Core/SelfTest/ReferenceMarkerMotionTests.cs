using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceMarkerMotionTests
    {
        private static readonly ComponentInstanceId Datum = new ComponentInstanceId("reference.one");
        public static void Run()
        {
            ExactDestination();
            OldContactFreed();
            NetPreserved();
            RootPreserved();
            NoOp();
            PrivateMove();
            DetachedSnapshots();
            MissingOwner();
            WrongFamily();
            MissingBoard();
            InvalidAperture();
            OccupiedDatum();
            OccupiedSupply();
            OccupiedGenerator();
            OccupiedScope();
            OccupiedJumper();
            SameStripMovement();
            NudgeColumn();
            NudgeReverse();
            NudgeZero();
            RotatedNudge();
            DifferentBoard();
            InvalidDirection();
            StalePublication();
            History();
            FailedPublication();
        }
        private static LabProject Source() => Reference(new LabProject(), strip: 10, position: 2).After();

        private static void ExactDestination()
        {
            var source = Source();
            var destination = Hole(source, 14, 2);
            var plan = ReferenceMarkerMotion.MoveTo(source, Datum, destination);
            var candidate = plan.After();
            Check(candidate.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var actual) && actual.Equals(destination), "datum move seats exact selected aperture");
            candidate.Placements.TryGet(Datum, out var pose);
            Check(pose.Equals(ReferenceMarkerPlacement.AtHole(candidate.Breadboards, destination)), "datum move glyph follows exact selected aperture");
            Check(LabProject.FromJson(candidate.ToJson()).Ok, "moved datum strict project reopens");
        }
        private static void OldContactFreed()
        {
            var source = Source();
            var candidate = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 14, 2)).After();
            Check(!candidate.BreadboardSeats.IsOccupied(Hole(source, 10, 2)), "datum move releases old aperture");
            Check(source.BreadboardSeats.IsOccupied(Hole(source, 10, 2)), "datum preparation retains old live aperture");
            Check(candidate.BreadboardSeats.Seats.Count() == 1, "datum move never duplicates original physical contact");
        }
        private static void NetPreserved()
        {
            var source = Source();
            var candidate = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 14, 2)).After();
            SameNets(source, candidate, Datum);
            Check(!ProjectDocumentChangeInventory.Inspect(source, candidate).LogicalGraphRecordsChanged, "datum move changes actual copper interface, not explicit named net");
        }
        private static void RootPreserved()
        {
            var source = Source();
            var candidate = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 14, 2)).After();
            Check(candidate.Graph.Ground.Id == source.Graph.Ground.Id, "datum move preserves explicit ground identity");
            Check(candidate.Graph.Ground.IsGround, "datum move retains original ground role");
        }
        private static void NoOp()
        {
            var source = Source();
            source.Scope.SetHold(true);
            var plan = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 10, 2));
            Check(!plan.ChangesDocument, "same actual datum contact creates no history delta");
            Equal(plan.After(), source, "same-contact datum move retains exact serialized configuration");
        }
        private static void PrivateMove()
        {
            var source = Source();
            string saved = source.ToJson();
            var plan = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 14, 2));
            Check(source.ToJson() == saved, "datum move preparation never changes live graph, pose or contact");
            Check(plan.MatchesBefore(source), "datum move retains authoritative before guard");
        }
        private static void DetachedSnapshots()
        {
            var source = Source();
            var plan = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 14, 2));
            var expected = plan.After();
            var candidate = plan.After();
            candidate.BreadboardSeats.RemoveComponent(Datum);
            candidate.Placements.Remove(Datum);
            Equal(plan.After(), expected, "datum candidate accessor cannot expose private seat or glyph maps");
        }
        private static void MissingOwner()
        {
            var source = Source();
            Reject(() => ReferenceMarkerMotion.MoveTo(source, Other, Hole(source, 14)), "datum move requires actual selected marker");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => ReferenceMarkerMotion.MoveTo(null, Datum, Hole(source)), "datum move requires source document");
        }
        private static void WrongFamily()
        {
            var source = Native();
            Reject(() => ReferenceMarkerMotion.MoveTo(source, Owner, Hole(source)), "resistor cannot bypass native seating through datum movement");
            Reject(() => ReferenceMarkerMotion.Nudge(source, Owner, .00254, 0), "resistor cannot use one-terminal datum nudge");
        }
        private static void MissingBoard()
        {
            var source = Source();
            var hole = Hole(source);
            var invalid = new BreadboardContactLocation(new BoardId("board.missing"), hole.StripId, hole.Position, hole.Kind);
            Reject(() => ReferenceMarkerMotion.MoveTo(source, Datum, invalid), "datum move refuses missing destination board");
        }
        private static void InvalidAperture()
        {
            var source = Source();
            var hole = Hole(source);
            var invalid = new BreadboardContactLocation(hole.BoardId, hole.StripId, 9999, hole.Kind);
            Reject(() => ReferenceMarkerMotion.MoveTo(source, Datum, invalid), "datum move refuses nonexistent physical hole");
        }
        private static void Occupied(Action<LabProject, BreadboardContactLocation> occupy, string detail)
        {
            var source = Source();
            var target = Hole(source, 14, 2);
            occupy(source, target);
            string saved = source.ToJson();
            Reject(() => ReferenceMarkerMotion.MoveTo(source, Datum, target), detail + " retains exact occupancy check");
            Check(source.ToJson() == saved, detail + " refuses without releasing original marker aperture");
        }
        private static void OccupiedDatum()
        {
            Occupied((source, target) =>
            {
                var next = WorkbenchTopologyCommands.PlaceReference(source, Other, "REF2", target).After();
                source.Graph = next.Graph;
                source.Placements = next.Placements;
                source.BreadboardSeats = next.BreadboardSeats;
            }, "other marker occupation");
        }
        private static void OccupiedSupply()
        {
            Occupied((source, target) => source.DcSupply.Channel(1).Attach(true, target), "supply occupation");
        }
        private static void OccupiedGenerator()
        {
            Occupied((source, target) => source.Generator.Channel(1).Attach(true, target), "generator occupation");
        }
        private static void OccupiedScope()
        {
            Occupied((source, target) => source.Scope.Channel(1).Attach(true, target), "scope occupation");
        }
        private static void OccupiedJumper()
        {
            Occupied((source, target) => source.Breadboards.AddJumper(new BreadboardJumper("datum.guard", target,
                Hole(source, 20, 2), JumperRole.Ground, "#55AA99", ParameterSpec.Exact("R", "ohm", .01, Evidence))), "jumper occupation");
        }
        private static void SameStripMovement()
        {
            var source = Source();
            var target = Hole(source, 10, 3);
            var candidate = ReferenceMarkerMotion.MoveTo(source, Datum, target).After();
            Check(candidate.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var saved) && saved.Equals(target), "datum can move to different free aperture on same copper strip");
            SameNets(source, candidate, Datum);
        }
        private static void NudgeColumn()
        {
            var source = Source();
            source.Placements.TryGet(Datum, out var before);
            var candidate = ReferenceMarkerMotion.Nudge(source, Datum, .00254, 0).After();
            candidate.Placements.TryGet(Datum, out var after);
            Near(after.X - before.X, .00254, "datum right key moves one actual board column");
            Near(after.Y, before.Y, "datum right key does not shift row");
            Check(after.Z == before.Z, "datum right key retains glyph height");
        }
        private static void NudgeReverse()
        {
            var source = Source();
            var moved = ReferenceMarkerMotion.Nudge(source, Datum, .00254, 0).After();
            var returned = ReferenceMarkerMotion.Nudge(moved, Datum, -.00254, 0).After();
            SameSeats(source, returned, Datum);
            SameNets(source, returned, Datum);
        }
        private static void NudgeZero()
        {
            var source = Source();
            var plan = ReferenceMarkerMotion.Nudge(source, Datum, 0, 0);
            Check(!plan.ChangesDocument, "zero datum nudge remains a true no-op");
            Equal(plan.After(), source, "zero datum nudge preserves exact complete source");
        }
        private static void RotatedNudge()
        {
            var source = new LabProject();
            Board(source).SetPlacement(new Placement(.02, .01, .01, .7));
            source = Reference(source, strip: 10, position: 2).After();
            source.Placements.TryGet(Datum, out var before);
            var candidate = ReferenceMarkerMotion.Nudge(source, Datum, .00254, 0).After();
            candidate.Placements.TryGet(Datum, out var after);
            Near(Math.Sqrt(Math.Pow(after.X - before.X, 2) + Math.Pow(after.Y - before.Y, 2)), .00254, "rotated datum arrow uses actual board pitch");
            Check(LabProject.FromJson(candidate.ToJson()).Ok, "rotated datum keyboard candidate passes strict seating validation");
        }
        private static void DifferentBoard()
        {
            var source = Source();
            var id = new BoardId("board.datum.target");
            source.Breadboards.Add(new BreadboardInstance(id, "Other board", BreadboardInstance.FullSize830DefinitionId,
                new Placement(.22, -.2, .01, .5), Board(source).ElectricalProfile));
            var hole = Hole(source, 14, 2);
            var target = new BreadboardContactLocation(id, hole.StripId, hole.Position, hole.Kind);
            var candidate = ReferenceMarkerMotion.MoveTo(source, Datum, target).After();
            Check(candidate.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var actual) && actual.BoardId == id, "explicit datum relocation can choose another independent board");
            SameNets(source, candidate, Datum);
        }
        private static void InvalidDirection()
        {
            var source = Source();
            foreach(double bad in new[] {double.NaN, double.PositiveInfinity, -.3})
                Reject(() => ReferenceMarkerMotion.Nudge(source, Datum, bad, 0), "datum nudge refuses nonfinite or out-of-budget travel");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => ReferenceMarkerMotion.Nudge(null, Datum, .00254, 0), "datum nudge requires original source");
        }
        private static void StalePublication()
        {
            var source = Source();
            var plan = ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 14, 2));
            source.AmbientCelsius += 1;
            var workspace = new Workspace(source);
            var receipt = new ProjectDocumentPublisher().Publish(plan, workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "stale datum movement");
            Check(workspace.Publications == 0, "stale datum movement cannot overwrite newer document");
        }
        private static void History()
        {
            var workspace = new Workspace(Source());
            var before = workspace.Read();
            var plan = ReferenceMarkerMotion.MoveTo(before, Datum, Hole(before, 14, 2));
            var journal = new ProjectPublicationJournal(before);
            journal.Apply(plan.Label, before, p => plan.After(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "datum move undo restores prior copper contact");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, plan.After(), "datum move redo restores exact target copper contact");
        }
        private static void FailedPublication()
        {
            var workspace = new Workspace(Source());
            var before = workspace.Read();
            var plan = ReferenceMarkerMotion.MoveTo(before, Datum, Hole(before, 14, 2));
            workspace.OnPublish = (next, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(next);
                if(call == 1) throw new InvalidOperationException("synthetic datum glyph rebuild refusal");
            };
            var receipt = new ProjectDocumentPublisher().Publish(plan, workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "datum failed-render rollback");
            Equal(workspace.Current, before, "failed datum render restores old actual aperture and glyph together");
        }
    }
}
