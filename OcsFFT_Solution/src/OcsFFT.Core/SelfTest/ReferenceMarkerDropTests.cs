using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceMarkerDropTests
    {
        public static void Run()
        {
            ActualTarget();
            NamedDatumNet();
            NoSourceMutation();
            SameAperture();
            NearbyPointer();
            RadiusLimit();
            FarPointer();
            WrongBoard();
            NonDatumOwner();
            NullSource();
            InvalidPose();
            FrozenEndpoint();
            StaleReview();
        }
        private static void ActualTarget()
        {
            var source = Datum();
            var target = DatumTarget(source);
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, target);
            Check(draft.Owner == DatumOwner && draft.Board == Board(source).Id, "datum drop freezes explicit owner and chosen board");
            Check(draft.Hole.Equals(Hole(source, 22, 2)), "datum drop resolves actual chosen aperture");
            Check(NativePoseGeometry.Same(draft.Destination, target), "datum drop uses canonical actual-hole glyph placement");
            Near(draft.SnapDistance, 0, "exact datum aperture centre has zero snap distance");
            Check(draft.ChangesDocument, "different datum hole creates explicit document delta");
        }
        private static void NamedDatumNet()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            var next = draft.Authorize(source).After();
            SameNets(source, next, DatumOwner);
            Check(source.Graph.Ground.Id == next.Graph.Ground.Id, "datum drop cannot replace logical reference root");
            Check(next.BreadboardSeats.Seats.Count == 1, "datum drop retains exactly one physical datum terminal");
            Check(Contact(next, DatumOwner).Equals(draft.Hole), "authorized datum candidate uses reviewed actual aperture");
        }
        private static void NoSourceMutation()
        {
            var source = Datum();
            Unchanged(source, () => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source)), "datum drop preparation cannot move original contact");
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            Unchanged(source, () => draft.Authorize(source), "datum authorization remains private until external publication");
        }
        private static void SameAperture()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, Pose(source, DatumOwner));
            Check(!draft.ChangesDocument, "datum release over original actual aperture is no-op");
            PublicationFixture.Equal(draft.Authorize(source).After(), source, "same-aperture datum release retains complete document");
            Check(draft.Hole.Equals(Contact(source, DatumOwner)), "same-aperture release retains actual board-contact identity");
        }
        private static void NearbyPointer()
        {
            var source = Datum();
            var target = DatumTarget(source);
            var pointer = target;
            pointer.X += .0002;
            pointer.Y -= .0001;
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, pointer);
            Check(draft.Hole.Equals(Hole(source, 22, 2)), "bounded nearby pointer discovers actual aperture rather than storing non-hole XY");
            Near(draft.SnapDistance, Math.Sqrt(5e-8), "datum review discloses real pointer-to-aperture distance");
            Check(NativePoseGeometry.Same(draft.Destination, target), "snapped datum destination is exact canonical aperture pose");
            Check(NativePoseGeometry.Same(draft.Proposed, pointer), "review retains separate unsnapped pointer proposal");
        }
        private static void RadiusLimit()
        {
            var source = Datum();
            foreach(double invalid in new[] {0.0, -.1, 1.01, double.NaN, double.PositiveInfinity})
                Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source), invalid), "datum radius must be explicit finite positive at-most-one-pitch fraction");
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source), .25);
            Near(draft.MaximumDistance, Board(source).Definition.PitchM * .25, "datum radius uses actual selected board pitch");
        }
        private static void FarPointer()
        {
            var source = Datum();
            var far = new Placement(.3, .2, .004, 0);
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, far), "datum release cannot perform distant nearest-board teleport");
            Check(Contact(source, DatumOwner).Equals(Hole(source, 20, 2)), "far-pointer refusal preserves original actual datum aperture");
        }
        private static void WrongBoard()
        {
            var source = Datum();
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, new BoardId("missing.datum.board"), DatumTarget(source)), "missing chosen board cannot fall back to main board");
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, default(BoardId), DatumTarget(source)), "empty chosen board is not implicit main board");
        }
        private static void NonDatumOwner()
        {
            var source = Free();
            Reject(() => ReferenceMarkerDrop.Prepare(source, Owner, Board(source).Id, Destination(source)), "native electronic part cannot use one-contact datum shortcut");
            var overlay = Overlay();
            Reject(() => ReferenceMarkerDrop.Prepare(overlay, Probe, Board(overlay).Id, new Placement(0, 0, .004, 0)), "measurement overlay cannot become voltage datum by movement");
        }
        private static void NullSource()
        {
            Reject(() => ReferenceMarkerDrop.Prepare(null, DatumOwner, default(BoardId), default(Placement)), "null datum drop source");
        }
        private static void InvalidPose()
        {
            var source = Datum();
            var pose = DatumTarget(source);
            pose.Z = double.NaN;
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, pose), "nonfinite datum pointer altitude");
            pose = DatumTarget(source);
            pose.RotationRadians = double.PositiveInfinity;
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, pose), "nonfinite datum pointer heading");
        }
        private static void FrozenEndpoint()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            var copy = draft.Authorize(source).After();
            copy.BreadboardSeats.RemoveComponent(DatumOwner);
            Check(draft.Authorize(source).After().BreadboardSeats.ContainsOwner(DatumOwner), "datum authorized endpoint accessor cannot mutate frozen contact map");
            var original = draft.Original();
            original.Placements.Remove(DatumOwner);
            PublicationFixture.Equal(draft.Original(), source, "datum original snapshot accessor is detached");
        }
        private static void StaleReview()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            source.AmbientCelsius += 1;
            Reject(() => draft.Authorize(source), "datum frozen review cannot overwrite newer document input");
            Check(draft.Describe().Contains(DatumOwner.Value), "datum explanation retains exact moved owner");
        }
    }
}
