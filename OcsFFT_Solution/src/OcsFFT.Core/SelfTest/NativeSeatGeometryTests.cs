using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeSeatGeometryTests
    {
        public static void Run()
        {
            AxialHeight();
            RadialHeight();
            InlineHeight();
            HoleWorldCoordinates();
            RotatedBoard();
            TerminalAnchor();
            InteriorTerminalAnchor();
            ExactVersusNear();
            ApertureIdentity();
            HeightIdentity();
            InvalidGeometry();
            DifferentBoard();
        }
        private static void AxialHeight()
        {
            var f = Footprint(Native());
            Near(NativeSeatGeometry.BodyHeight(f, 2), Math.Max(.002, f.BodyHeightM / 2 + .0007), "two-terminal axial supported height includes underside clearance");
            var small = new PartFootprint("small.axial", FootprintStyle.Axial, .002, .001, .001, .00508, .0004);
            Near(NativeSeatGeometry.BodyHeight(small, 2), .002, "short axial body still has minimum bench insertion height");
        }
        private static void RadialHeight()
        {
            var f = ExteriorMeshFixture.Footprint(FootprintStyle.RadialBox, height: .01);
            Near(NativeSeatGeometry.BodyStandOff(f), .0025, "10 mm radial body receives a visible 2.5 mm mounting stand-off");
            Near(NativeSeatGeometry.BodyHeight(f, 2), .0075, "radial body has package-proportional bottom lead stand-off");
            var can = ExteriorMeshFixture.Footprint(FootprintStyle.RadialCan, height: .02);
            Near(NativeSeatGeometry.BodyStandOff(can), .0030, "large capacitor can uses the bounded 3 mm stand-off");
            Near(NativeSeatGeometry.BodyHeight(can, 2), .0130, "taller capacitor can receives a longer visible insertion leg");
        }
        private static void InlineHeight()
        {
            var f = ExteriorMeshFixture.Footprint();
            Near(NativeSeatGeometry.BodyHeight(f, 3), f.BodyHeightM / 2 + NativeSeatGeometry.BodyStandOff(f), "three-terminal inline body uses the same package-proportional stand-off");
            Near(NativeSeatGeometry.BodyHeight(f, 4), f.BodyHeightM / 2 + NativeSeatGeometry.BodyStandOff(f), "four-terminal inline body uses the same declared stand-off");
            Near(NativeSeatGeometry.BodyHeight(f, 64), f.BodyHeightM / 2 + NativeSeatGeometry.BodyStandOff(f), "maximum bounded inventory retains declared body height");
        }
        private static void HoleWorldCoordinates()
        {
            var source = Native();
            var hole = Hole(source, 20, 2);
            var board = Board(source);
            var point = NativeSeatGeometry.HoleCentre(board, hole);
            Check(board.Definition.TryGetHolePosition(hole, out var x, out var y), "authored hole belongs to board definition");
            Near(point.X, x + board.Placement.X, "unrotated hole world x");
            Near(point.Y, y + board.Placement.Y, "unrotated hole world y");
            Near(point.Z, board.Placement.Z, "hole centre is board plane, not component body plane");
            Check(NativeSeatGeometry.TryExactHole(board, point, out var actual) && actual.Equals(hole), "hole centre roundtrips exact aperture identity");
        }
        private static void RotatedBoard()
        {
            var source = Native();
            var board = Board(source);
            var hole = Hole(source, 25, 3);
            board.SetPlacement(new Placement(.12, -.07, .04, .61));
            board.Definition.TryGetHolePosition(hole, out var x, out var y);
            var point = NativeSeatGeometry.HoleCentre(board, hole);
            Near(point.X, .12 + x * Math.Cos(.61) - y * Math.Sin(.61), "hole centre follows actual board rotation x");
            Near(point.Y, -.07 + x * Math.Sin(.61) + y * Math.Cos(.61), "hole centre follows actual board rotation y");
            Near(point.Z, .04, "raised board hole retains board altitude");
            Check(NativeSeatGeometry.TryExactHole(board, point, out var actual) && actual.Equals(hole), "rotated hole roundtrip retains original board id and strip");
        }
        private static void TerminalAnchor()
        {
            var source = Native();
            var board = Board(source);
            var f = Footprint(source);
            var hole = Hole(source, 20, 2);
            foreach(double angle in new[] {0.0, .7, Math.PI / 2, Math.PI, -Math.PI / 2})
            {
                var pose = NativeSeatGeometry.AtTerminal(board, f, 2, 0, hole, angle);
                var point = NativePoseGeometry.Terminal(pose, f, 0, 2);
                var expected = NativeSeatGeometry.HoleCentre(board, hole);
                Near(point.X, expected.X, "anchored first terminal exact world x at every requested heading");
                Near(point.Y, expected.Y, "anchored first terminal exact world y at every requested heading");
                Check(NativeSeatGeometry.IsAtInsertionHeight(board, f, 2, pose), "terminal-anchored body uses supported insertion altitude");
                Near(pose.RotationRadians, NativePoseGeometry.Normalize(angle), "anchor keeps requested absolute heading");
            }
        }
        private static void InteriorTerminalAnchor()
        {
            var source = Native("potentiometer.rotary.educational");
            var board = Board(source);
            var f = Footprint(source);
            var hole = Hole(source, 22, 2);
            var pose = NativeSeatGeometry.AtTerminal(board, f, 3, 1, hole, .8);
            var expected = NativeSeatGeometry.HoleCentre(board, hole);
            Near(pose.X, expected.X, "middle terminal anchor is package centre x");
            Near(pose.Y, expected.Y, "middle terminal anchor is package centre y");
            var last = NativeSeatGeometry.AtTerminal(board, f, 3, 2, hole, .8);
            var tip = NativePoseGeometry.Terminal(last, f, 2, 3);
            Near(tip.X, expected.X, "last terminal anchor uses last index rather than first");
            Near(tip.Y, expected.Y, "last terminal anchor retains correct local end");
        }
        private static void ExactVersusNear()
        {
            var source = Native();
            var board = Board(source);
            var centre = NativeSeatGeometry.HoleCentre(board, Hole(source, 20, 2));
            var near = new ExteriorPoint(centre.X + board.Definition.HoleToleranceM / 2, centre.Y, centre.Z);
            Check(board.TryGetContactLocationFromWorld(near.X, near.Y, out _), "legacy hole resolver permits mechanical tolerance around centre");
            Check(!NativeSeatGeometry.TryExactHole(board, near, out _), "exact pose explanation does not confuse aperture tolerance with exact requested axis");
            Check(NativeSeatGeometry.TryExactHole(board, centre, out _), "exact centre remains accepted");
        }
        private static void ApertureIdentity()
        {
            var source = Native();
            var hole = Hole(source, 20, 2);
            Check(NativeSeatGeometry.SameAperture(source.Breadboards, hole, hole), "existing same board aperture compares identical");
            Check(!NativeSeatGeometry.SameAperture(source.Breadboards, hole, Hole(source, 20, 3)), "neighboring aperture is not interchangeable");
            var fake = new BreadboardContactLocation(new BoardId("missing.board"), hole.StripId, hole.Position, hole.Kind);
            Check(!NativeSeatGeometry.SameAperture(source.Breadboards, fake, fake), "identical ids on nonexistent board cannot certify actual aperture");
        }
        private static void HeightIdentity()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            Check(NativeSeatGeometry.IsAtInsertionHeight(Board(source), Footprint(source), 2, pose), "saved native seat has supported body altitude");
            pose.Z += .0001;
            Check(!NativeSeatGeometry.IsAtInsertionHeight(Board(source), Footprint(source), 2, pose), "raised package cannot certify inserted altitude");
            pose.Z -= .0002;
            Check(!NativeSeatGeometry.IsAtInsertionHeight(Board(source), Footprint(source), 2, pose), "sunken package cannot certify inserted altitude");

            var tall=Native("capacitor.electrolytic.generic");
            var tallBoard=Board(tall);
            var tallFootprint=Footprint(tall);
            tall.Placements.TryGet(Owner,out var tallPose);
            int count=tall.Graph.Component(Owner).Pins.Count;
            var oldSavedPose=new Placement(tallPose.X,tallPose.Y,
                tallBoard.Placement.Z+NativeSeatGeometry.LegacyBodyHeight(tallFootprint,count),
                tallPose.RotationRadians);
            var newPose=new Placement(tallPose.X,tallPose.Y,
                tallBoard.Placement.Z+NativeSeatGeometry.BodyHeight(tallFootprint,count),
                tallPose.RotationRadians);
            Check(NativeSeatGeometry.IsAtInsertionHeight(tallBoard,tallFootprint,count,oldSavedPose),
                "previously saved electrolytic insertion height remains valid after stand-off improvement");
            Check(NativeSeatGeometry.IsAtInsertionHeight(tallBoard,tallFootprint,count,newPose),
                "new electrolytic insertion uses the longer package-proportional stand-off");
        }
        private static void InvalidGeometry()
        {
            var source = Native();
            Reject(() => NativeSeatGeometry.BodyHeight(null, 2), "missing footprint height");
            Reject(() => NativeSeatGeometry.BodyHeight(Footprint(source), 1), "single-terminal marker height is not native insertion");
            Reject(() => NativeSeatGeometry.BodyHeight(Footprint(source), 65), "unbounded native inventory height");
            Reject(() => NativeSeatGeometry.HoleCentre(null, Hole(source)), "missing board hole transform");
            Reject(() => NativeSeatGeometry.AtTerminal(Board(source), Footprint(source), 2, 0, Hole(source), double.NaN), "nonfinite anchor heading");
            Reject(() => NativeSeatGeometry.AtTerminal(Board(source), Footprint(source), 2, 2, Hole(source), 0), "out-of-inventory anchor index");
        }
        private static void DifferentBoard()
        {
            var source = Native();
            var hole = Hole(source, 20, 2);
            var other = new BreadboardInstance(new BoardId("other.board"), "Other board", Board(source).Definition,
                Board(source).Placement, BreadboardElectricalProfile.CreateGenericEstimate());
            Reject(() => NativeSeatGeometry.HoleCentre(other, hole), "same local coordinates do not erase board identity");
            Reject(() => NativeSeatGeometry.AtTerminal(other, Footprint(source), 2, 0, hole, 0), "terminal anchor cannot borrow another board's aperture");
        }
    }
}
