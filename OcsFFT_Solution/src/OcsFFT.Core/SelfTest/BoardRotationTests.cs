using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardRotationTests
    {
        public static void Run()
        {
            QuarterTurns();
            NonCardinalTurns();
            OriginalRotatedFrame();
            FixedBoardCentre();
            ReverseRoundTrip();
            FullTurnsAreNoOp();
            RetainedRotation();
            RigidDistances();
            RotationWithoutTranslation();
        }
        private static void QuarterTurns()
        {
            foreach(double turn in new[] {-Math.PI,-Math.PI/2,Math.PI/2,Math.PI})
            {
                var source=Native();
                var old=Pose(source);
                var draft=Draft(source,0,0,turn);
                var next=draft.Candidate();
                Near(Pose(next).X,old.X*Math.Cos(turn)-old.Y*Math.Sin(turn),"quarter turn maps native X about board origin");
                Near(Pose(next).Y,old.X*Math.Sin(turn)+old.Y*Math.Cos(turn),"quarter turn maps native Y about board origin");
                Near(PhysicalMountGeometry.AngleDifference(Pose(next).RotationRadians,old.RotationRadians+turn),0,"quarter turn changes package heading rigidly");
                Near(Pose(next).Z,old.Z,"board turn preserves native seat depth");
                Contacts(source,next);
                Check(draft.MovingOwners.Count==1,"quarter turn carries selected board owner once");
            }
        }
        private static void NonCardinalTurns()
        {
            foreach(double angle in new[] {-.73,-.2,.17,.63,1.2})
            {
                var source=Legacy();
                var draft=Draft(source,.08,-.04,angle);
                var next=draft.Candidate();
                foreach(var id in new[] {Owner,Other})
                {
                    var old=Pose(source,id);
                    Near(Pose(next,id).X,.08+old.X*Math.Cos(angle)-old.Y*Math.Sin(angle),"noncardinal rigid transform X");
                    Near(Pose(next,id).Y,-.04+old.X*Math.Sin(angle)+old.Y*Math.Cos(angle),"noncardinal rigid transform Y");
                    Near(PhysicalMountGeometry.AngleDifference(Pose(next,id).RotationRadians,old.RotationRadians+angle),0,"noncardinal native heading follows board frame");
                }
                Check(next.BreadboardSeats.Count==0,"noncardinal legacy turn does not infer physical seating");
                Contacts(source,next);
            }
        }
        private static void OriginalRotatedFrame()
        {
            var source=Draft(Native(),.08,-.04,.63).Candidate();
            var oldBoard=Board(source).Clone();
            var proposed=Target(source,.03,.02,-.2);
            var expectedBoard=oldBoard.Clone();
            expectedBoard.SetPlacement(proposed);
            var expected=BreadboardAssembly.Transform(Pose(source),oldBoard,expectedBoard);
            var next=BoardMotionDraft.Prepare(source,Main,proposed).Candidate();
            SamePose(Pose(next),expected,"rotation from pre-rotated original uses old local frame");
            Contacts(source,next);
            SamePose(Board(next).Placement,proposed,"pre-rotated board retains exact requested new frame");
        }
        private static void FixedBoardCentre()
        {
            var source=Draft(Legacy(),.08,-.04).Candidate();
            var next=BoardMotionDraft.Rotate(source,Main,Math.PI/2).Candidate();
            Near(Board(next).Placement.X,.08,"rotation fixes translated board centre X");
            Near(Board(next).Placement.Y,-.04,"rotation fixes translated board centre Y");
            Near(Board(next).Placement.Z,Board(source).Placement.Z,"rotation fixes support elevation");
            foreach(var id in new[] {Owner,Other})
            {
                double x=Pose(source,id).X-.08;
                double y=Pose(source,id).Y+.04;
                Near(Pose(next,id).X,.08-y,"owner rotates about translated centre, not world zero X");
                Near(Pose(next,id).Y,-.04+x,"owner rotates about translated centre, not world zero Y");
            }
        }
        private static void ReverseRoundTrip()
        {
            var source=Native();
            var forward=Draft(source,.08,-.04,.63).Candidate();
            var back=BoardMotionDraft.Prepare(forward,Main,Board(source).Placement).Candidate();
            SamePose(Board(back).Placement,Board(source).Placement,"reverse transform restores board frame");
            SamePose(Pose(back),Pose(source),"reverse transform restores native mechanical pose");
            Contacts(source,back);
            SameSection(source,back,"values");
        }
        private static void FullTurnsAreNoOp()
        {
            foreach(var source in new[] {Empty(),Native(),Retained(),Legacy()})
            foreach(double turn in new[] {-2*Math.PI,0,2*Math.PI})
            {
                var draft=BoardMotionDraft.Rotate(source,Main,turn);
                Check(!draft.ChangesDocument,"whole board turn is exact document no-op");
                Same(draft.Candidate(),source,"whole turn does not normalize owner headings or route anchors");
                Check(draft.Changes.Sections.Count==0,"whole turn has no hidden section edits");
            }
        }
        private static void RetainedRotation()
        {
            var source=Retained();
            var old=Pose(source);
            var next=Draft(source,.08,-.04,Math.PI/2).Candidate();
            Near(Pose(next).X,.08-old.Y,"retained package/carrier rotates rigidly X");
            Near(Pose(next).Y,-.04+old.X,"retained package/carrier rotates rigidly Y");
            Near(Pose(next).Z,old.Z,"retained header depth remains fixed during board turn");
            SameSection(source,next,"physicalNetwork");
            Contacts(source,next);
        }
        private static void RigidDistances()
        {
            var source=Legacy();
            var next=Draft(source,.12,.06,.9).Candidate();
            double oldDistance=PhysicalMountGeometry.PlanarDistance(Pose(source),Pose(source,Other));
            double newDistance=PhysicalMountGeometry.PlanarDistance(Pose(next),Pose(next,Other));
            Near(newDistance,oldDistance,"assembly rotation preserves inter-owner distance");
            Near(PhysicalMountGeometry.AngleDifference(Pose(next).RotationRadians,Pose(next,Other).RotationRadians),0,"assembly rotation preserves relative package heading");
            Near(Pose(next).Z-Pose(next,Other).Z,Pose(source).Z-Pose(source,Other).Z,"assembly rotation preserves relative support height");
        }
        private static void RotationWithoutTranslation()
        {
            var source=Native();
            var plan=BoardMotionDraft.Rotate(source,Main,.4);
            Near(plan.Requested.X,plan.Original.X,"Rotate API never translates board X to find fit");
            Near(plan.Requested.Y,plan.Original.Y,"Rotate API never translates board Y to find fit");
            Near(plan.Requested.Z,plan.Original.Z,"Rotate API never changes support Z to find fit");
            Check(plan.Publication().MatchesAfter(plan.Candidate()),"rotation publication binds exact accepted geometry");
        }
    }
}
