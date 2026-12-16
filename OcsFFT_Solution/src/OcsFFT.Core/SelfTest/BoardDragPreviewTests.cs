using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardDragPreviewTests
    {
        public static void Run()
        {
            InitialPreview();
            AbsolutePointer();
            DeadZone();
            NoDrift();
            NativeSeatsDuringPreview();
            RetainedSeatsDuringPreview();
            RoutePreview();
            RaisedPlane();
            OffCentreGrab();
            ReviewIsNotPreparation();
            ReturnToOrigin();
        }
        private static void InitialPreview()
        {
            var source=Native();
            var drag=Drag(source);
            Check(drag.State==BoardDragState.Active,"new board gesture starts active");
            Check(drag.Board==Main,"new board gesture binds selected identity");
            Check(!drag.HasMotion&&!drag.CanPrepare,"new board gesture is not a release candidate");
            Check(drag.Failure==null,"new board gesture has no refusal");
            SamePose(drag.Original,Board(source).Placement,"new board gesture freezes original frame");
            SamePose(drag.Proposed,Board(source).Placement,"new board gesture starts without hidden motion");
            Same(drag.Preview(),source,"initial board preview is exact original document");
            Check(drag.Matches(source),"new board gesture matches authoritative original");
        }
        private static void AbsolutePointer()
        {
            var source=Native();
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            Check(Move(drag,.10,.08),"clear board pointer sample accepted");
            SamePose(Board(drag.Preview()).Placement,Target(source),"board preview uses exact original-relative pointer displacement");
            Check(Move(drag,.12,.06),"second absolute board pointer accepted");
            Near(Board(drag.Preview()).Placement.X,.12,"second preview is not integrated into first board X");
            Near(Board(drag.Preview()).Placement.Y,.06,"second preview is not integrated into first board Y");
            Same(source,saved,"multiple previews never mutate live board/assembly");
        }
        private static void DeadZone()
        {
            var source=Empty();
            var drag=Drag(source);
            Check(!drag.Propose(Frame(),403.499,300),"subthreshold pointer jitter has no board preview");
            Check(drag.LastOutcome==WorkbenchDragSampleOutcome.BelowThreshold,"jitter retains exact input outcome");
            Check(!drag.HasMotion&&!drag.CanPrepare,"jitter creates no accepted release");
            Check(drag.Failure==null,"jitter is not a geometric refusal");
            Check(drag.Propose(Frame(),403.5,300),"exact board threshold starts motion");
            Near(drag.Proposed.X,.00875,"threshold is screen-space and is not subtracted from world displacement");
            Check(drag.CanPrepare,"threshold crossing enables exact valid destination");
        }
        private static void NoDrift()
        {
            var source=Native();
            var drag=Drag(source);
            for(int n=0;n<128;n++) Check(Move(drag,.10,.08),"identical board sample stays valid");
            Near(drag.Proposed.X,.10,"repeated board previews do not accumulate X drift");
            Near(drag.Proposed.Y,.08,"repeated board previews do not accumulate Y drift");
            Near(Pose(drag.Preview()).X,Pose(source).X+.10,"native package is not repeatedly transformed from previous preview");
            SamePose(drag.Original,Board(source).Placement,"repeated preview never updates original anchor frame");
        }
        private static void NativeSeatsDuringPreview()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var preview=drag.Preview();
            Contacts(source,preview);
            Check(preview.BreadboardSeats.ContainsOwner(Owner),"board preview retains actual seats at moved board apertures");
            Near(Pose(preview).Z,Pose(source).Z,"board preview never adds component visual lift to actual candidate");
            Near(Board(source).Placement.X,0,"authoritative native board stays fixed during preview");
        }
        private static void RetainedSeatsDuringPreview()
        {
            var source=Retained();
            var drag=Drag(source);
            Move(drag);
            var preview=drag.Preview();
            Contacts(source,preview);
            SameSection(source,preview,"physicalNetwork");
            Near(Pose(preview).X,Pose(source).X+.1,"retained body/carrier preview follows board once");
            Near(Pose(preview).Z,Pose(source).Z,"retained preview preserves header penetration");
        }
        private static void RoutePreview()
        {
            var source=WithRoute(Legacy());
            var drag=Drag(source);
            Move(drag);
            var preview=drag.Preview();
            Check(preview.WireRoutes.Routes[0].ControlPoints.Count==2,"board preview retains authored route anchor count");
            Near(preview.WireRoutes.Routes[0].ControlPoints[0].X,.1,"internal route preview travels in assembly frame");
            Near(source.WireRoutes.Routes[0].ControlPoints[0].X,0,"original route remains in authoritative frame");
            SameSection(source,preview,"nets");
        }
        private static void RaisedPlane()
        {
            var source=Empty();
            Board(source).SetPlacement(new Placement(.02,-.03,.12,.4));
            var drag=Drag(source);
            Move(drag,.10,.08);
            Near(drag.Proposed.X,.12,"raised board uses original plane height for X projection");
            Near(drag.Proposed.Y,.05,"raised board uses original plane height for Y projection");
            Near(drag.Proposed.Z,.12,"raised board preview never falls to world plane zero");
            Near(drag.Proposed.RotationRadians,.4,"raised board translation preserves heading");
            Near(Board(drag.Preview()).Placement.Z,.12,"raised preview candidate retains support plane");
        }
        private static void OffCentreGrab()
        {
            var source=Empty();
            var drag=new BoardDragSession(source,Main,Frame(),450,320);
            Check(drag.Propose(Frame(),490,288),"off-centre board grab accepts pointer displacement");
            Near(drag.Proposed.X,.10,"off-centre grab does not snap board centre to pointer X");
            Near(drag.Proposed.Y,.08,"off-centre grab does not snap board centre to pointer Y");
            Near(drag.Proposed.Z,0,"off-centre grab never changes support height");
            SamePose(Board(source).Placement,new Placement(),"off-centre preview leaves authoritative board fixed");
        }
        private static void ReviewIsNotPreparation()
        {
            var source=Native();
            var drag=Drag(source);
            Closed(()=>drag.Review(),"no accepted sample has no mechanical destination review");
            Move(drag);
            var review=drag.Review();
            Check(review.MovingOwners.Count==1,"review exposes actual assembly ownership");
            Check(drag.State==BoardDragState.Active&&drag.CanPrepare,"review does not consume drag before release");
            Check(review.Publication().MatchesBefore(source),"review freezes exact original source");
            Check(Move(drag,.12,.06),"review does not prevent a newer pointer proposal");
            Near(Board(review.Candidate()).Placement.X,.10,"old exported review remains frozen after newer proposal");
        }
        private static void ReturnToOrigin()
        {
            var source=WithRoute(Legacy());
            var drag=Drag(source);
            Move(drag);
            Check(drag.Propose(Frame(),400,300),"moving board can return inside original threshold");
            Check(drag.HasMotion&&drag.CanPrepare,"return-to-origin is explicit valid no-op release");
            Same(drag.Preview(),source,"return-to-origin restores exact original routes and poses");
            Check(!drag.Prepare(source).ChangesDocument,"round-trip pointer release creates no document edit");
        }
    }
}
