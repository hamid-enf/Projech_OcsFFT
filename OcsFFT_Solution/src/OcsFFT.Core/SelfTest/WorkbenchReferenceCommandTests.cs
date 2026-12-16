using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchReferenceCommandTests
    {
        private static readonly ComponentInstanceId Datum = new ComponentInstanceId("reference.one");
        public static void Run()
        {
            FirstDatum();
            SecondDatum();
            ActualSeat();
            ActualPose();
            RotatedBoard();
            OccupiedMarker();
            OccupiedSupply();
            OccupiedGenerator();
            OccupiedScope();
            OccupiedJumper();
            MissingBoard();
            InvalidStrip();
            InvalidPosition();
            DuplicateIdentity();
            DuplicateNet();
            Labels();
            SourceIsolation();
            StrictRoundTrip();
            History();
        }

        private static void FirstDatum()
        {
            var source = new LabProject();
            var plan = Reference(source);
            var candidate = plan.After();
            Check(candidate.Graph.Component(Datum).Definition.Value == "reference.voltage", "reference command creates explicit marker definition");
            Check(candidate.Graph.Component(Datum).Pins.Count == 1, "reference marker owns one real main-graph terminal");
            var net = candidate.Graph.Net(candidate.Graph.NetOf(PinId.Of(Datum, "ref")));
            Check(net != null && net.IsGround, "first explicit datum becomes logical root only when none exists");
            Check(candidate.Graph.Ground != null, "first explicit datum provides logical root");
            Check(!candidate.Values.TryGet(Datum, out _), "reference glyph does not invent voltage source value");
        }

        private static void SecondDatum()
        {
            var first = Reference(new LabProject()).After();
            var second = Reference(first, "reference.two", 1).After();
            var other = new ComponentInstanceId("reference.two");
            var firstNet = second.Graph.NetOf(PinId.Of(Datum, "ref"));
            var secondNet = second.Graph.NetOf(PinId.Of(other, "ref"));
            Check(firstNet != secondNet, "separate reference markers do not merge named domains");
            Check(second.Graph.Net(firstNet).IsGround, "second datum preserves first root flag");
            Check(!second.Graph.Net(secondNet).IsGround, "second datum does not silently ground another named net");
            Check(second.Graph.Component(other).Pins.Count == 1, "second datum remains explicit independent terminal");
        }

        private static void ActualSeat()
        {
            var source = new LabProject();
            var target = Hole(source);
            var candidate = Reference(source).After();
            Check(candidate.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out var seat) && seat.Equals(target), "datum is seated at exact selected physical aperture");
            Check(candidate.BreadboardSeats.Seats.Count() == 1, "reference command creates no unrelated contacts");
            Check(!candidate.Breadboards.TryGetMount(Datum, out _), "reference glyph does not invent a package board mount");
        }

        private static void ActualPose()
        {
            var source = new LabProject();
            var board = Board(source);
            board.Definition.TryGetHolePosition(Hole(source), out var x, out var y);
            board.LocalToWorld(x, y, .004, out var wx, out var wy, out var wz);
            var candidate = Reference(source).After();
            Check(candidate.Placements.TryGet(Datum, out var pose), "datum has persisted view placement");
            Near(pose.X, wx, "datum world x follows selected actual hole");
            Near(pose.Y, wy, "datum world y follows selected actual hole");
            Near(pose.Z, wz, "datum glyph height is separate from electrical contact");
            Near(pose.RotationRadians, board.Placement.RotationRadians, "datum glyph follows actual board orientation");
        }

        private static void RotatedBoard()
        {
            var source = new LabProject();
            Board(source).SetPlacement(new Placement(.1, -.1, .01, .7));
            var candidate = Reference(source).After();
            candidate.Placements.TryGet(Datum, out var pose);
            Board(candidate).WorldToLocal(pose.X, pose.Y, pose.Z, out var x, out var y, out var z);
            Board(source).Definition.TryGetHolePosition(Hole(source), out var expectedX, out var expectedY);
            Near(x, expectedX, "datum selected-hole x survives independently rotated board");
            Near(y, expectedY, "datum selected-hole y survives independently rotated board");
            Near(z, .004, "datum glyph offset uses rotated board frame");
        }

        private static void OccupiedMarker()
        {
            var source = Reference(new LabProject()).After();
            string saved = source.ToJson();
            Reject(() => Reference(source, "reference.two"), "datum cannot share already seated marker aperture");
            Check(source.ToJson() == saved, "occupied datum refusal retains original root and contact");
        }

        private static void OccupiedSupply()
        {
            var source = new LabProject();
            source.DcSupply.Channel(1).Attach(true, Hole(source));
            Reject(() => Reference(source), "datum cannot consume supply-tip aperture");
            Check(source.DcSupply.Channel(1).Positive.HasValue, "datum refusal retains supply tip");
        }

        private static void OccupiedGenerator()
        {
            var source = new LabProject();
            source.Generator.Channel(1).Attach(true, Hole(source));
            Reject(() => Reference(source), "datum cannot consume generator-tip aperture");
            Check(source.Generator.Channel(1).Positive.HasValue, "datum refusal retains generator tip");
        }

        private static void OccupiedScope()
        {
            var source = new LabProject();
            source.Scope.Channel(1).Attach(true, Hole(source));
            Reject(() => Reference(source), "datum cannot consume scope-probe aperture");
            Check(source.Scope.Channel(1).Tip.HasValue, "datum refusal retains scope probe");
        }

        private static void OccupiedJumper()
        {
            var source = new LabProject();
            source.Breadboards.AddJumper(new BreadboardJumper("datum.guard", Hole(source), Hole(source, 1),
                JumperRole.Signal, "#CCAA55", ParameterSpec.Exact("R", "ohm", .01, Evidence)));
            Reject(() => Reference(source), "datum cannot consume authored jumper endpoint aperture");
            Check(source.Breadboards.IsJumperHoleOccupied(Hole(source)), "datum refusal retains jumper endpoint");
        }

        private static void MissingBoard()
        {
            var source = new LabProject();
            var original = Hole(source);
            var invalid = new BreadboardContactLocation(new BoardId("board.absent"), original.StripId, original.Position, original.Kind);
            Reject(() => WorkbenchTopologyCommands.PlaceReference(source, Datum, "REF1", invalid), "reference command requires existing actual board");
            Check(source.Graph.Component(Datum) == null, "missing-board refusal leaves no partial marker");
        }

        private static void InvalidStrip()
        {
            var source = new LabProject();
            var invalid = new BreadboardContactLocation(BreadboardWorkspace.MainBoardId, new NetId("absent.strip"), 0, BreadboardContactKind.TerminalStrip);
            Reject(() => WorkbenchTopologyCommands.PlaceReference(source, Datum, "REF1", invalid), "reference command requires actual strip identity");
        }

        private static void InvalidPosition()
        {
            var source = new LabProject();
            var original = Hole(source);
            var invalid = new BreadboardContactLocation(original.BoardId, original.StripId, 1000, original.Kind);
            Reject(() => WorkbenchTopologyCommands.PlaceReference(source, Datum, "REF1", invalid), "reference command requires actual in-strip position");
        }

        private static void DuplicateIdentity()
        {
            var source = Reference(new LabProject()).After();
            Reject(() => WorkbenchTopologyCommands.PlaceReference(source, Datum, "REF2", Hole(source, 1)), "reference command cannot overwrite existing marker owner");
            Check(source.Graph.Component(Datum).Reference == "reference.one", "duplicate owner does not rename original marker");
        }

        private static void DuplicateNet()
        {
            var source = new LabProject();
            var net = new NetId("reference." + Datum.Value);
            source.Graph.AddNet(net, false);
            Reject(() => WorkbenchTopologyCommands.PlaceReference(source, Datum, "REF1", Hole(source)), "reference command cannot repurpose existing named net");
            Check(!source.Graph.Net(net).IsGround, "duplicate marker net refusal does not change ground flag");
        }

        private static void Labels()
        {
            foreach(string label in new[] {"", " ", new string('x', 161)})
                Reject(() => WorkbenchTopologyCommands.PlaceReference(new LabProject(), Datum, label, Hole(new LabProject())), "reference command requires bounded nonempty display label");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchTopologyCommands.PlaceReference(null, Datum, "REF1", default(BreadboardContactLocation)), "reference command requires source document");
        }

        private static void SourceIsolation()
        {
            var source = new LabProject();
            string saved = source.ToJson();
            var plan = Reference(source);
            Check(source.ToJson() == saved, "reference preparation does not mutate graph, seats or ground");
            var after = plan.After();
            after.Graph.RemoveComponent(Datum);
            Check(plan.After().Graph.Component(Datum) != null, "reference candidate accessor does not expose private graph");
            Check(plan.MatchesBefore(source), "reference preparation preserves exact original readback guard");
        }

        private static void StrictRoundTrip()
        {
            var candidate = Reference(new LabProject()).After();
            var read = LabProject.FromJson(candidate.ToJson());
            Check(read.Ok, "reference candidate survives strict main-project reopen");
            Check(read.Project.BreadboardSeats.TryGet(PinId.Of(Datum, "ref"), out _), "reference strict reopen retains actual contact");
        }

        private static void History()
        {
            var workspace = new Workspace(new LabProject());
            var before = workspace.Read();
            var plan = Reference(before);
            var journal = new ProjectPublicationJournal(before);
            journal.Apply(plan.Label, before, p => plan.After(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "reference undo removes marker, net and seat as one complete document edit");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, plan.After(), "reference redo restores exact root and actual aperture");
        }
    }
}
