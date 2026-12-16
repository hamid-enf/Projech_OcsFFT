using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeBenchMotionTests
    {
        public static void Run()
        {
            FreeMove();
            FreeRotation();
            SourceIsolation();
            SeatedDetachment();
            NamedNetsRetained();
            HistoryUndo();
            HistoryRedo();
            OverBoardRefused();
            BoardBoundary();
            MissingOwnerRefused();
            RetainedOwnerRefused();
            UnknownGeometryRefused();
            WorkspaceEdges();
            KnownObstacle();
            IndependentCandidates();
            CorruptPose();
            NewConstructionMovement();
        }

        private static Placement BenchPose()
        {
            return new Placement(.25, .15, .03, .4);
        }

        private static void FreeMove()
        {
            var source = NativeSource();
            var proposed = BenchPose();
            var next = NativeBenchMotion.Prepare(source, Owner, proposed);
            Check(next.Placements.TryGet(Owner, out var actual) && actual.Equals(proposed), "native bench move stores exact requested free pose");
            Check(!next.BreadboardSeats.ContainsOwner(Owner), "native bench pose claims no seats");
            Check(!next.Breadboards.TryGetMount(Owner, out _), "native bench pose claims no board mount");
            Check(LabProject.FromJson(next.ToJson()).Ok, "native bench candidate strictly reopens");
            Check(next.Graph.Component(Owner).Definition == source.Graph.Component(Owner).Definition, "native bench move preserves definition");
        }

        private static void FreeRotation()
        {
            var source = NativeSource();
            foreach(double angle in new[] {-Math.PI, -.37, 0, .7, 2 * Math.PI})
            {
                var proposed = new Placement(.25, .15, .03, angle);
                var next = NativeBenchMotion.Prepare(source, Owner, proposed);
                Check(next.Placements.TryGet(Owner, out var actual) && actual.Equals(proposed), "free native rotation is not forced to a board lattice");
                Check(!next.BreadboardSeats.ContainsOwner(Owner), "free native rotation does not invent contacts");
            }
        }

        private static void SourceIsolation()
        {
            var source = NativeSource();
            string saved = source.ToJson();
            var next = NativeBenchMotion.Prepare(source, Owner, BenchPose());
            Check(source.ToJson() == saved, "native bench preparation leaves source maps untouched");
            next.Placements.Set(Owner, new Placement(.3, .3, .1, 1));
            Check(source.ToJson() == saved, "native bench candidate does not alias source placement map");
        }

        private static LabProject SeatedNative()
        {
            return NativePrepared(NativeSource()).Candidate();
        }

        private static void SeatedDetachment()
        {
            var source = SeatedNative();
            Check(source.BreadboardSeats.ContainsOwner(Owner), "bench detach fixture starts actually seated");
            Check(source.Breadboards.TryGetMount(Owner, out _), "bench detach fixture starts board mounted");
            var next = NativeBenchMotion.Prepare(source, Owner, BenchPose());
            Check(!next.BreadboardSeats.ContainsOwner(Owner), "bench drop explicitly removes actual contacts");
            Check(!next.Breadboards.TryGetMount(Owner, out _), "bench drop explicitly removes mount");
            Check(source.BreadboardSeats.ContainsOwner(Owner), "bench preparation does not detach authoritative source");
            Check(next.State == null, "bench detach invalidates saved runtime state");
        }

        private static void NamedNetsRetained()
        {
            var source = SeatedNative();
            var next = NativeBenchMotion.Prepare(source, Owner, BenchPose());
            foreach(var pin in source.Graph.Component(Owner).Pins)
            {
                var id = PinId.Of(Owner, pin.Name);
                Check(!source.Graph.NetOf(id).IsEmpty, "bench fixture terminal has explicit named net");
                Check(next.Graph.NetOf(id) == source.Graph.NetOf(id), "bench unseating retains explicit named net: " + pin.Name);
            }
            var changes = ProjectDocumentChangeInventory.Inspect(source, next);
            Check(!changes.LogicalGraphRecordsChanged, "bench unseating removes physical copper path, not logical wiring");
            Check(changes.ChangedValueRecords.Count == 0, "bench move cannot retune native coefficients");
        }

        private static void HistoryUndo()
        {
            var source = SeatedNative();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            journal.Apply("Move native to bench", source,
                p => NativeBenchMotion.Prepare(p, Owner, BenchPose()), workspace.Read, workspace.Publish).RequireAccepted();
            Check(!workspace.Current.BreadboardSeats.ContainsOwner(Owner), "published bench edit detaches actual seats");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "undo native bench movement restores complete contact document");
            Check(journal.RedoCount == 1, "undo bench movement has forward history");
        }

        private static void HistoryRedo()
        {
            var workspace = new Workspace(SeatedNative());
            var journal = new ProjectPublicationJournal(workspace.Current);
            journal.Apply("Move native to bench", workspace.Read(),
                p => NativeBenchMotion.Prepare(p, Owner, BenchPose()), workspace.Read, workspace.Publish).RequireAccepted();
            var bench = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, bench, "redo native bench movement restores exact free pose and detached contacts");
            Check(journal.Matches(workspace.Current), "bench redo leaves journal aligned");
        }

        private static void OverBoardRefused()
        {
            var source = NativeSource();
            string saved = source.ToJson();
            Reject(() => NativeBenchMotion.Prepare(source, Owner, new Placement(0, 0, .03, .3)), "bench path cannot evade exact insertion over board centre");
            Check(source.ToJson() == saved, "refused over-board free move retains original source");
        }

        private static void BoardBoundary()
        {
            var source = NativeSource();
            var board = Board(source);
            board.LocalToWorld(board.Definition.WidthM * .5, 0, 0, out var x, out var y, out var z);
            Check(NativeBenchMotion.IsOverBoard(source, new Placement(x, y, z, 0)), "board centre-containment includes physical boundary");
            board.LocalToWorld(board.Definition.WidthM * .5 + .001, 0, 0, out x, out y, out z);
            Check(!NativeBenchMotion.IsOverBoard(source, new Placement(x, y, z, 0)), "bench classification begins outside all board centre extents");
        }

        private static void MissingOwnerRefused()
        {
            var source = NativeSource();
            Reject(() => NativeBenchMotion.Prepare(source, Other, BenchPose()), "bench move requires actual component identity");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => NativeBenchMotion.Prepare(null, Owner, BenchPose()), "bench move requires actual document");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => NativeBenchMotion.IsOverBoard(null, BenchPose()), "bench classification requires actual document");
        }

        private static void RetainedOwnerRefused()
        {
            var source = Project(Primitive());
            Reject(() => NativeBenchMotion.Prepare(source, Owner, BenchPose()), "native bench path cannot substitute retained package geometry");
        }

        private static void UnknownGeometryRefused()
        {
            var source = Unknown(new LabProject());
            Reject(() => NativeBenchMotion.Prepare(source, new ComponentInstanceId("native.unknown"), BenchPose()), "unresolved native geometry cannot become a free bench cube");
            Check(source.Graph.Component(new ComponentInstanceId("native.unknown")) != null, "refused unknown motion keeps original owner");
        }

        private static void WorkspaceEdges()
        {
            var source = NativeSource();
            foreach(var proposed in new[]
            {
                new Placement(.5, .2, .03, 0),
                new Placement(-.5, .2, .03, 0),
                new Placement(.2, .5, .03, 0),
                new Placement(.2, -.5, .03, 0),
                new Placement(.2, .2, .5, 0),
                new Placement(.2, .2, -.5, 0)
            })
                Reject(() => NativeBenchMotion.Prepare(source, Owner, proposed), "whole native reserve, not just centre, must fit bench bounds");
            var valid = NativeBenchMotion.Prepare(source, Owner, new Placement(.4, .4, .1, 0));
            Check(valid.Placements.TryGet(Owner, out var pose) && pose.X == .4, "interior bench pose remains usable");
        }

        private static void KnownObstacle()
        {
            var source = AddRetained(NativeSource(), Other.Value, BenchPose());
            string saved = source.ToJson();
            Reject(() => NativeBenchMotion.Prepare(source, Owner, BenchPose()), "native bench move still checks retained obstacle");
            Check(source.ToJson() == saved, "bench collision refusal does not partially detach source");
        }

        private static void IndependentCandidates()
        {
            var source = NativeSource();
            var first = NativeBenchMotion.Prepare(source, Owner, BenchPose());
            var second = NativeBenchMotion.Prepare(source, Owner, new Placement(.3, -.2, .04, -.5));
            first.Placements.TryGet(Owner, out var a);
            second.Placements.TryGet(Owner, out var b);
            Check(!a.Equals(b), "separate bench preparations own separate candidate poses");
            Check(source.Placements.TryGet(Owner, out var old) && old.X == .2, "independent preparations do not mutate source baseline");
        }

        private static void CorruptPose()
        {
            var source = NativeSource();
            var pose = BenchPose();
            pose.X = double.NaN;
            Reject(() => NativeBenchMotion.Prepare(source, Owner, pose), "mutable placement struct cannot bypass finite pose checks");
            pose = BenchPose();
            pose.RotationRadians = double.PositiveInfinity;
            Reject(() => NativeBenchMotion.IsOverBoard(source, pose), "nonfinite rotation cannot enter board classifier");
        }

        private static void NewConstructionMovement()
        {
            foreach(var template in PartLibrary.All.Where(t => t.NewValue().Potentiometer != null || t.NewValue().Passive?.Layered != null))
            {
                var source = AddNative(new LabProject(), Owner, new Placement(.2, .1, .03, 0), template);
                var next = NativeBenchMotion.Prepare(source, Owner, BenchPose());
                Check(next.Placements.TryGet(Owner, out var actual) && actual.Equals(BenchPose()), "construction-backed native package can move on bench: " + template.Definition);
                Check(!next.BreadboardSeats.ContainsOwner(Owner), "construction-backed bench movement does not invent insertion");
            }
        }
    }
}
