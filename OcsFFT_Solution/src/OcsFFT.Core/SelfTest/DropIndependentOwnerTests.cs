using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DropIndependentOwnerTests
    {
        public static void Run()
        {
            OtherPose();
            OtherValue();
            OtherSeats();
            OtherBoard();
            OtherJumper();
            OverlayDoesNotMoveNative();
            NativeDoesNotMoveOverlay();
            DatumDoesNotMoveOverlay();
            PreviewPreservesInventory();
            StaleOtherOwner();
        }
        private static LabProject Pair()
        {
            return MixedBodyFixture.AddNative(Free(), Other, new Placement(.35, .2, .03, -.2));
        }
        private static void OtherPose()
        {
            var source = Pair();
            var next = Accept(NativeDropDraft.Prepare(source, Owner, Bench(source)), source).After();
            Check(NativePoseGeometry.Same(Pose(source, Other), Pose(next, Other)), "selected native drop cannot move unrelated owner's pose");
            Check(next.Graph.Component(Other).Definition == source.Graph.Component(Other).Definition, "selected native drop retains unrelated definition");
            SameNets(source, next, Other);
        }
        private static void OtherValue()
        {
            var source = Pair();
            var next = Accept(NativeDropDraft.Prepare(source, Owner, Bench(source)), source).After();
            Near(Value(source, Other).Primary.Typ, Value(next, Other).Primary.Typ, "selected drop cannot reset unrelated configured primary value");
            Check(Value(source, Other).Primary.Name == Value(next, Other).Primary.Name, "selected drop retains unrelated parameter identity");
        }
        private static void OtherSeats()
        {
            var source = DropFixture.Seated();
            source = MixedBodyFixture.AddNative(source, Other, new Placement(.35, .2, .03, -.2));
            var draft = NativeDropDraft.Prepare(source, Other, new Placement(.36, .2, .03, -.2));
            var next = Accept(draft, source).After();
            SameSeats(source, next, Owner);
            Check(next.Breadboards.TryGetMount(Owner, out var board) && board == Board(source).Id, "neighbor's bench movement retains selected unrelated actual board mount");
            SameNets(source, next, Owner);
        }
        private static void OtherBoard()
        {
            var source = Free();
            var extra = new BreadboardInstance(new BoardId("drop.far.board"), "Far board", Board(source).Definition,
                new Placement(-.25, -.2, .02, .4), BreadboardElectricalProfile.CreateGenericEstimate());
            source.Breadboards.Add(extra);
            var next = Accept(NativeDropDraft.Prepare(source, Owner, Bench(source)), source).After();
            Check(next.Breadboards.TryGet(extra.Id, out var retained), "native drop retains unrelated physical board");
            Check(NativePoseGeometry.Same(extra.Placement, retained.Placement), "native drop cannot fit or reposition unrelated board");
        }
        private static void OtherJumper()
        {
            var source = Free();
            source.Breadboards.AddJumper(BreadboardJumper.Estimated("drop.unrelated.wire", Hole(source, 40), Hole(source, 42), JumperRole.Signal, "#447799"));
            var next = Accept(NativeDropDraft.Prepare(source, Owner, Bench(source)), source).After();
            Check(next.Breadboards.Jumpers.Count == 1, "native drop retains unrelated jumper inventory");
            var wire = next.Breadboards.Jumpers[0];
            Check(wire.Id == "drop.unrelated.wire" && wire.Start.Equals(Hole(source, 40)) && wire.End.Equals(Hole(source, 42)), "native drop preserves stable jumper identity and exact endpoints");
        }
        private static void OverlayDoesNotMoveNative()
        {
            var source = MixedBodyFixture.AddNative(Overlay(), Owner, new Placement(.2, .1, .03, 0));
            var next = MeasurementOverlayMotion.Nudge(source, Probe, .01, 0).After();
            Check(NativePoseGeometry.Same(Pose(source), Pose(next)), "measurement overlay drag cannot move native circuit body");
            SameNets(source, next, Owner);
            Check(Value(next).Primary.Typ == Value(source).Primary.Typ, "measurement overlay drag cannot alter native value");
        }
        private static void NativeDoesNotMoveOverlay()
        {
            var source = MixedBodyFixture.AddNative(Overlay(), Owner, new Placement(.2, .1, .03, 0));
            var next = Accept(NativeDropDraft.Prepare(source, Owner, Bench(source)), source).After();
            Check(NativePoseGeometry.Same(Pose(source, Probe), Pose(next, Probe)), "native drop cannot move measurement overlay glyph");
            SameNets(source, next, Probe);
            Check(!next.BreadboardSeats.ContainsOwner(Probe), "native package insertion cannot fabricate measurement overlay seats");
        }
        private static void DatumDoesNotMoveOverlay()
        {
            var source = Reference(Overlay(), "datum.drag", 20, 2).After();
            var next = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source)).Authorize(source).After();
            Check(NativePoseGeometry.Same(Pose(source, Probe), Pose(next, Probe)), "datum drop cannot move unrelated measurement overlay");
            SameNets(source, next, Probe);
            Check(next.Graph.Ground.Id == source.Graph.Ground.Id, "datum drop preserves existing measurement return root");
        }
        private static void PreviewPreservesInventory()
        {
            var source = MixedBodyFixture.AddNative(Overlay(), Owner, new Placement(.2, .1, .03, 0));
            var session = new GlyphDragSession(source, Probe);
            var preview = session.PreviewPlacements();
            Check(preview.ContainsKey(Owner) && preview.ContainsKey(Probe), "glyph preview contains complete scene placement inventory");
            Check(NativePoseGeometry.Same(preview[Owner], Pose(source)), "glyph render-only hover lift affects no unrelated native body");
        }
        private static void StaleOtherOwner()
        {
            var source = Pair();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            source.Placements.Set(Other, new Placement(.36, .2, .03, -.2));
            Check(!draft.Matches(source), "obstacle owner motion invalidates frozen whole-document drop review");
            Reject(() => Accept(draft, source), "drop cannot overwrite newer unrelated-owner placement");
            Near(Pose(source, Other).X, .36, "stale drop refusal retains newer obstacle pose");
        }
    }
}
