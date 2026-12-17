using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceMarkerPlacementTests
    {
        private static readonly ComponentInstanceId Datum = new ComponentInstanceId("reference.one");
        public static void Run()
        {
            ReportedFirstDatum();
            ReportedRemovalSetup();
            ExactMarkerType();
            ActualHolePose();
            RotatedAndRaisedBoard();
            AllHoleKinds();
            UnknownBoard();
            UnknownStrip();
            UnknownAperture();
            MissingPose();
            WrongX();
            WrongY();
            WrongHeight();
            NonfinitePose();
            ExtraPin();
            WrongPin();
            OrdinaryPackageNotExempt();
            RoundTrip();
            MarkerIsNotObstacle();
            History();
        }

        private static void Valid(LabProject project, string detail)
        {
            var problems = project.BreadboardSeats.Validate(project.Graph, project.Placements,
                project.Breadboards, project.Values, project.PhysicalParts);
            Check(!problems.Any(p => p.Severity != "warning"), detail + " actual seating inventory is valid");
            Check(LabProject.FromJson(project.ToJson()).Ok, detail + " strict project reopens");
        }

        private static void ReportedFirstDatum()
        {
            var source = new LabProject();
            string saved = source.ToJson();
            var plan = Reference(source);
            var next = plan.After();
            Valid(next, "reported first-datum transactional-copy failure");
            Check(next.Graph.Component(Datum).Pins.Count == 1, "datum remains a single terminal, not fabricated two-lead package");
            Check(source.ToJson() == saved, "datum validation fix does not mutate source");
            Check(next.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var hole) && hole.Equals(Hole(source)), "datum validation fix retains selected actual aperture");
        }

        private static void ReportedRemovalSetup()
        {
            var source = Reference(new LabProject()).After();
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Datum).After();
            Valid(next, "reported removal suite datum setup");
            Check(next.Graph.Component(Datum) == null, "valid one-terminal datum can be removed transactionally");
            Check(!next.BreadboardSeats.IsOccupied(Hole(source)), "datum removal frees occupied actual aperture");
            Check(source.Graph.Component(Datum) != null, "datum removal preparation retains original source marker");
        }

        private static void ExactMarkerType()
        {
            Check(ReferenceMarkerPlacement.IsMarker(Reference(new LabProject()).After().Graph.Component(Datum)), "datum validation dispatch recognizes exact definition");
            Check(!ReferenceMarkerPlacement.IsMarker(Native().Graph.Component(Owner)), "resistor does not inherit datum validation exemption");
            Check(!ReferenceMarkerPlacement.IsMarker(null), "missing component cannot be a datum marker");
            Check(ReferenceMarkerPlacement.Definition == "reference.voltage", "datum definition is existing persisted identity");
            Check(ReferenceMarkerPlacement.Terminal == "ref", "datum terminal is existing persisted identity");
        }

        private static void ActualHolePose()
        {
            var source = new LabProject();
            var hole = Hole(source, 3, 2);
            var pose = ReferenceMarkerPlacement.AtHole(source.Breadboards, hole);
            var board = Board(source);
            board.WorldToLocal(pose.X, pose.Y, pose.Z, out var x, out var y, out var z);
            board.Definition.TryGetHolePosition(hole, out var ex, out var ey);
            Near(x, ex, "datum pose uses actual aperture x");
            Near(y, ey, "datum pose uses actual aperture y");
            Near(z, ReferenceMarkerPlacement.GlyphHeight, "datum glyph remains above board, not inside its metal contact");
            Near(pose.RotationRadians, board.Placement.RotationRadians, "datum pose follows board frame");
        }

        private static void RotatedAndRaisedBoard()
        {
            foreach(double angle in new[] {-.8, 0.0, .3, Math.PI / 2, Math.PI})
            {
                var source = new LabProject();
                Board(source).SetPlacement(new Placement(.12, -.09, .025, angle));
                var next = Reference(source, strip: 5, position: 3).After();
                Valid(next, "rotated/raised datum " + angle);
                next.Placements.TryGet(Datum, out var pose);
                Near(pose.Z, .025 + ReferenceMarkerPlacement.GlyphHeight, "datum follows raised board surface");
                Check(next.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var seat) && seat.Equals(Hole(source, 5, 3)), "rotated datum retains actual contact identity");
            }
        }

        private static void AllHoleKinds()
        {
            var source = new LabProject();
            foreach(var strip in Board(source).Definition.Strips)
            {
                var hole = new BreadboardContactLocation(Board(source).Id, new NetId(strip.Id), 0, strip.Kind);
                var next = WorkbenchTopologyCommands.PlaceReference(source, Datum, "REF1", hole).After();
                Valid(next, "datum actual strip " + strip.Id);
                Check(next.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var saved) && saved.Equals(hole), "datum strip kind remains explicit");
            }
        }

        private static void UnknownBoard()
        {
            var source = new LabProject();
            var hole = Hole(source);
            var bad = new BreadboardContactLocation(new BoardId("board.absent"), hole.StripId, hole.Position, hole.Kind);
            Reject(() => ReferenceMarkerPlacement.AtHole(source.Breadboards, bad), "datum pose cannot invent a missing board");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => ReferenceMarkerPlacement.AtHole(null, hole), "datum pose requires workspace");
        }

        private static void UnknownStrip()
        {
            var source = new LabProject();
            var bad = new BreadboardContactLocation(Board(source).Id, new NetId("strip.absent"), 0, BreadboardContactKind.TerminalStrip);
            Reject(() => ReferenceMarkerPlacement.AtHole(source.Breadboards, bad), "datum pose cannot invent a missing strip");
        }

        private static void UnknownAperture()
        {
            var source = new LabProject();
            var hole = Hole(source);
            var bad = new BreadboardContactLocation(hole.BoardId, hole.StripId, 10000, hole.Kind);
            Reject(() => ReferenceMarkerPlacement.AtHole(source.Breadboards, bad), "datum pose cannot invent an out-of-range aperture");
        }

        private static void Refused(LabProject candidate, string detail)
        {
            var result = LabProject.FromJson(candidate.ToJson());
            Check(!result.Ok, detail + " malformed datum fails strict project reopen");
            var problems = candidate.BreadboardSeats.Validate(candidate.Graph, candidate.Placements,
                candidate.Breadboards, candidate.Values, candidate.PhysicalParts);
            Check(problems.Any(p => p.Severity == "error"), detail + " diagnostic remains a seating error");
        }

        private static void MissingPose()
        {
            var source = Reference(new LabProject()).After();
            source.Placements.Remove(Datum);
            Refused(source, "missing datum glyph pose");
        }

        private static void WrongX()
        {
            var source = Reference(new LabProject()).After();
            source.Placements.TryGet(Datum, out var pose);
            pose.X += .00254;
            source.Placements.Set(Datum, pose);
            Refused(source, "datum one aperture away in x");
        }

        private static void WrongY()
        {
            var source = Reference(new LabProject()).After();
            source.Placements.TryGet(Datum, out var pose);
            pose.Y += .00254;
            source.Placements.Set(Datum, pose);
            Refused(source, "datum one aperture away in y");
        }

        private static void WrongHeight()
        {
            var source = Reference(new LabProject()).After();
            source.Placements.TryGet(Datum, out var pose);
            pose.Z += .001;
            source.Placements.Set(Datum, pose);
            Refused(source, "datum at wrong glyph height");
        }

        private static void NonfinitePose()
        {
            var source = Reference(new LabProject()).After();
            source.Placements.TryGet(Datum, out var pose);
            pose.X = double.NaN;
            Reject(() => source.Placements.Set(Datum, pose), "nonfinite marker placement is refused by the placement map before seating validation");
            Valid(source, "nonfinite marker refusal preserves valid original pose");
        }

        private static void ExtraPin()
        {
            var source = Reference(new LabProject()).After();
            source.Graph.SetPins(Datum, new[] {new PinDefinition("ref", PinElectricalType.Passive, 1), new PinDefinition("fake", PinElectricalType.Passive, 2)});
            Refused(source, "two-terminal object disguised as datum");
        }

        private static void WrongPin()
        {
            var source = Reference(new LabProject()).After();
            var originalPin=PinId.Of(Datum,"ref");
            var referenceNet=source.Graph.NetOf(originalPin);
            source.BreadboardSeats.RemoveComponent(Datum);
            source.Graph.Disconnect(originalPin);
            source.Graph.SetPins(Datum, new[] {new PinDefinition("fake", PinElectricalType.Passive, 1)});
            source.Graph.Connect(PinId.Of(Datum,"fake"),referenceNet);
            source.BreadboardSeats.Seat(PinId.Of(Datum, "fake"), Hole(source));
            Refused(source, "datum with non-ref terminal");
        }

        private static void OrdinaryPackageNotExempt()
        {
            var source = Native();
            source.BreadboardSeats.Seat(PinId.Of(Owner, source.Graph.Component(Owner).Pins[0].Name), Hole(source));
            Check(source.BreadboardSeats.Validate(source.Graph, source.Placements, source.Breadboards, source.Values, source.PhysicalParts).Any(p => p.Severity == "error"), "ordinary native lead checks remain enforced");
        }

        private static void RoundTrip()
        {
            var source = Reference(new LabProject()).After();
            var copied = ProjectPhysicalEdits.Copy(source);
            Equal(copied, source, "datum strict transactional copy preserves exact persisted document");
            Valid(copied, "datum repeated strict copy");
        }

        private static void MarkerIsNotObstacle()
        {
            var source = Reference(new LabProject()).After();
            var body = NativeBodyBounds.Inspect(source, Datum);
            Check(body.Coverage == NativeBodyCoverage.NonPhysicalMarker, "datum seating repair does not turn glyph into physical package");
            Check(body.Bodies == null, "datum glyph remains no body collision solid");
            Check(source.BreadboardSeats.IsOccupied(Hole(source)), "nonphysical datum still reserves its explicit actual aperture");
        }

        private static void History()
        {
            var workspace = new Workspace(new LabProject());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            var plan = Reference(before);
            journal.Apply(plan.Label, before, p => plan.After(), workspace.Read, workspace.Publish).RequireAccepted();
            Valid(workspace.Current, "published datum");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "datum validation repair retains exact undo");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Valid(workspace.Current, "redone datum");
        }
    }
}
