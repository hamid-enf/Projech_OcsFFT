using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardIndependentFrameTests
    {
        public static void Run()
        {
            SelectedSecondBoard();
            ActiveBoardNotGuessed();
            SelectedBoardDrag();
            OtherFrameChangeMakesStale();
            AuthoredHeading();
            ElevatedNativeFrame();
            DifferentViewportScale();
            PoleAzimuth();
        }
        private static LabProject TwoBoards()
        {
            var source=Legacy();
            MountMotionFixture.AddBoard(source,"board.remote",new Placement(-.25,-.15,.02,.3));
            return ProjectPhysicalEdits.Copy(source);
        }
        private static readonly BoardId Remote=new BoardId("board.remote");
        private static void SelectedSecondBoard()
        {
            var source=TwoBoards();
            var old=Board(source,Remote).Placement;
            var draft=BoardMotionDraft.Nudge(source,Remote,-.03,.02);
            var next=draft.Candidate();
            Near(Board(next,Remote).Placement.X,old.X-.03,"selected remote board moves in world X");
            Near(Board(next,Remote).Placement.Y,old.Y+.02,"selected remote board moves in world Y");
            Near(Board(next,Remote).Placement.Z,.02,"remote board support elevation retained");
            Near(Board(next,Remote).Placement.RotationRadians,.3,"remote board original heading retained");
            SamePose(Board(next).Placement,Board(source).Placement,"main board remains unchanged when remote board selected");
            SamePose(Pose(next),Pose(source),"main-board parented owner stays fixed");
            SamePose(Pose(next,Other),Pose(source,Other),"second main-board owner stays fixed");
        }
        private static void ActiveBoardNotGuessed()
        {
            var source=TwoBoards();
            Bad(()=>BoardMotionDraft.Nudge(source,new BoardId("not.remote"),.02,.03),"invalid requested board never falls back to main board");
            SamePose(Board(source).Placement,new Placement(),"missing identity never moves default board");
            SamePose(Board(source,Remote).Placement,new Placement(-.25,-.15,.02,.3),"missing identity never moves nearest board");
        }
        private static void SelectedBoardDrag()
        {
            var source=TwoBoards();
            var drag=Drag(source,Remote);
            Check(Move(drag,-.03,.02),"remote board drag uses original elevated plane");
            var plan=drag.Prepare(source);
            Near(Board(plan.After(),Remote).Placement.X,-.28,"remote pointer release changes selected remote X");
            Near(Board(plan.After(),Remote).Placement.Y,-.13,"remote pointer release changes selected remote Y");
            SamePose(Board(plan.After()).Placement,Board(source).Placement,"remote pointer release never dispatches by current default board");
            SamePose(Pose(plan.After()),Pose(source),"remote pointer release leaves unrelated main-board owner fixed");
        }
        private static void OtherFrameChangeMakesStale()
        {
            var source=TwoBoards();
            var drag=Drag(source);
            Move(drag);
            Board(source,Remote).SetPlacement(new Placement(-.28,-.15,.02,.3));
            Check(!drag.Matches(source),"new independent board frame invalidates complete frozen document precondition");
            Bad(()=>drag.Prepare(source),"main-board release cannot overwrite newer remote frame");
            Near(Board(source,Remote).Placement.X,-.28,"stale main-board refusal preserves remote edit");
            Near(Board(source).Placement.X,0,"stale main-board refusal leaves original main frame");
        }
        private static void AuthoredHeading()
        {
            var source=Draft(Native(),.08,-.04,.63).Candidate();
            var drag=Drag(source);
            Check(Move(drag,.04,.03),"pre-rotated board can translate from frozen view");
            var next=drag.Prepare(source).After();
            Near(Board(next).Placement.RotationRadians,.63,"pointer translation preserves authored board angle");
            Near(Pose(next).RotationRadians,Pose(source).RotationRadians,"pointer translation preserves mounted package angle");
            Near(Pose(next).X,Pose(source).X+.04,"pointer displacement is world-space, not incorrectly rotated board-local X");
            Near(Pose(next).Y,Pose(source).Y+.03,"pointer displacement is world-space, not incorrectly rotated board-local Y");
        }
        private static void ElevatedNativeFrame()
        {
            var source=MountMotionFixture.RotatedBoard();
            var drag=Drag(source);
            Check(Move(drag,.03,.02),"elevated retained/native board frame accepts drag");
            var next=drag.Prepare(source).After();
            Near(Board(next).Placement.Z,Board(source).Placement.Z,"elevated board retains original support height");
            Near(Pose(next).Z,Pose(source).Z,"elevated assembly retains insertion depth");
            Contacts(source,next);
        }
        private static void DifferentViewportScale()
        {
            var source=Empty();
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(0,1,0),90,1600,1200,out var frame),"scaled viewport frame exists");
            var drag=new BoardDragSession(source,Main,frame,800,600);
            Check(drag.Propose(frame,880,536),"scaled screen displacement accepts same world board move");
            Near(drag.Proposed.X,.10,"scaled viewport preserves metre X displacement");
            Near(drag.Proposed.Y,.08,"scaled viewport preserves metre Y displacement");
            Near(Board(drag.Prepare(source).After()).Placement.X,.10,"scaled viewport release persists world units, not pixels");
        }
        private static void PoleAzimuth()
        {
            var source=Empty();
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(-1,0,0),90,800,600,out var frame),"pole camera with authored azimuth exists");
            var drag=new BoardDragSession(source,Main,frame,400,300);
            Check(drag.Propose(frame,432,340),"rotated pole basis accepts board gesture");
            Near(drag.Proposed.X,.10,"rotated pole screen-down displacement maps to world X");
            Near(drag.Proposed.Y,.08,"rotated pole screen-right displacement maps to world Y");
            SamePose(Board(drag.Prepare(source).After()).Placement,Target(source),"rotated pole release retains same physical world destination");
        }
    }
}
