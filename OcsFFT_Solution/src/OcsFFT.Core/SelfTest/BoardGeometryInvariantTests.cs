using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardGeometryInvariantTests
    {
        public static void Run()
        {
            HoleLocalCoordinatesInvariant();
            OwnerLocalCoordinatesInvariant();
            IndependentTransformComposition();
            CornersRemainInsideBounds();
            RigidHeightInvariant();
            SmallMovesAreNotLatticeSnaps();
            ExactOriginalNoOp();
        }
        private static void HoleLocalCoordinatesInvariant()
        {
            foreach(double angle in new[] {-.73,0,.17,.63,Math.PI/2})
            {
                var source=Native();
                var next=Draft(source,.08,-.04,angle).Candidate();
                foreach(var seat in source.BreadboardSeats.Seats)
                {
                    var old=JumperAuthoredPath.Hole(source.Breadboards,seat.Location);
                    var moved=JumperAuthoredPath.Hole(next.Breadboards,seat.Location);
                    Board(source).WorldToLocal(old.X,old.Y,old.Z,out var ax,out var ay,out var az);
                    Board(next).WorldToLocal(moved.X,moved.Y,moved.Z,out var bx,out var by,out var bz);
                    Near(bx,ax,"world board transform preserves aperture local X");
                    Near(by,ay,"world board transform preserves aperture local Y");
                    Near(bz,az,"world board transform preserves aperture local height");
                }
            }
        }
        private static void OwnerLocalCoordinatesInvariant()
        {
            var source=WithRoute(Legacy());
            var next=Draft(source,.08,-.04,.63).Candidate();
            foreach(var id in new[] {Owner,Other})
            {
                var old=Pose(source,id);
                var moved=Pose(next,id);
                Board(source).WorldToLocal(old.X,old.Y,old.Z,out var ax,out var ay,out var az);
                Board(next).WorldToLocal(moved.X,moved.Y,moved.Z,out var bx,out var by,out var bz);
                Near(bx,ax,"mounted owner local X is invariant under board transform");
                Near(by,ay,"mounted owner local Y is invariant under board transform");
                Near(bz,az,"mounted owner local height is invariant under board transform");
                Near(PhysicalMountGeometry.AngleDifference(moved.RotationRadians-Board(next).Placement.RotationRadians,
                    old.RotationRadians-Board(source).Placement.RotationRadians),0,"mounted owner relative heading invariant");
            }
        }
        private static void IndependentTransformComposition()
        {
            var source=Legacy();
            var first=Draft(source,.08,-.04,.63).Candidate();
            var second=Draft(first,.02,.03,-.2).Candidate();
            var direct=BoardMotionDraft.Prepare(source,Main,Board(second).Placement).Candidate();
            SamePose(Board(second).Placement,Board(direct).Placement,"successive rigid board operations agree with direct final frame");
            SamePose(Pose(second),Pose(direct),"successive rigid owner operations agree with direct final frame");
            SamePose(Pose(second,Other),Pose(direct,Other),"second rigid owner also agrees with direct final frame");
            Contacts(source,second);
        }
        private static void CornersRemainInsideBounds()
        {
            var source=Empty();
            foreach(double angle in new[] {0,.17,.63,Math.PI/2,Math.PI})
            {
                var next=Draft(source,.12,.06,angle).Candidate();
                var board=Board(next);
                foreach(double x in new[] {-board.Definition.WidthM*.5,board.Definition.WidthM*.5})
                foreach(double y in new[] {-board.Definition.DepthM*.5,board.Definition.DepthM*.5})
                {
                    board.LocalToWorld(x,y,0,out var wx,out var wy,out var wz);
                    Check(Math.Abs(wx)<=.5&&Math.Abs(wy)<=.5,"accepted complete outline keeps every rotated corner inside support domain");
                    Near(wz,board.Placement.Z,"board outline corner remains on support plane");
                }
            }
        }
        private static void RigidHeightInvariant()
        {
            var source=Legacy();
            var pose=Pose(source,Other);
            source.Placements.Set(Other,new Placement(pose.X,pose.Y,.025,pose.RotationRadians));
            var next=Draft(source,.08,-.04,.63).Candidate();
            Near(Pose(next,Other).Z,.025,"raised mounted owner retains authored height during planar board turn");
            Near(Pose(next,Other).Z-Pose(next).Z,Pose(source,Other).Z-Pose(source).Z,"relative owner height invariant");
            Near(Board(next).Placement.Z,0,"raised owner does not pull support board into air");
        }
        private static void SmallMovesAreNotLatticeSnaps()
        {
            var source=Native();
            var next=Draft(source,.000123,.000217).Candidate();
            Near(Board(next).Placement.X,.000123,"board can translate arbitrary finite world offset, not only one hole pitch");
            Near(Board(next).Placement.Y,.000217,"board arbitrary world offset retained without snap");
            Near(Pose(next).X,Pose(source).X+.000123,"mounted native owner receives exact small world offset");
            Contacts(source,next);
        }
        private static void ExactOriginalNoOp()
        {
            var source=Draft(WithRoute(Legacy()),.08,-.04,.63).Candidate();
            var draft=BoardMotionDraft.Prepare(source,Main,Board(source).Placement);
            Check(!draft.ChangesDocument,"authored noncardinal exact original pose is no-op");
            Same(draft.Candidate(),source,"exact original pose never round-trips local coordinates unnecessarily");
            SameSection(source,draft.Candidate(),"wireRoutes");
        }
    }
}
