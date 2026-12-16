using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardDragBoundaryTests
    {
        public static void Run()
        {
            ConstructorRefusals();
            OutsideRelease();
            CameraChange();
            ResizeChange();
            WholeOutlineRefusal();
            OtherBoardRefusal();
            BadPointer();
            ResumeAfterRefusal();
            OriginalRemainsAvailable();
        }
        private static void ConstructorRefusals()
        {
            Bad(()=>new BoardDragSession(null,Main,Frame(),400,300),"null board drag source refused");
            Bad(()=>new BoardDragSession(Empty(),Main,null,400,300),"null board camera frame refused");
            Bad(()=>new BoardDragSession(Empty(),new BoardId("absent"),Frame(),400,300),"absent board identity refused at gesture start");
            Bad(()=>new BoardDragSession(Empty(),Main,Frame(),-1,300),"outside initial pointer refused");
            Bad(()=>new BoardDragSession(Empty(),Main,Frame(),400,601),"initial pointer below viewport refused");
            Bad(()=>new BoardDragSession(Empty(),Main,Frame(-1),400,300),"board plane behind camera refused");
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                Bad(()=>new BoardDragSession(Empty(),Main,Frame(),bad,300),"nonfinite board down X refused");
                Bad(()=>new BoardDragSession(Empty(),Main,Frame(),400,bad),"nonfinite board down Y refused");
            }
        }
        private static void OutsideRelease()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var last=drag.Preview();
            Check(!drag.Propose(Frame(),801,300),"captured outside pointer is not accepted board destination");
            Check(drag.LastOutcome==WorkbenchDragSampleOutcome.OutsideViewport,"outside board release retains typed pointer failure");
            Check(drag.HasMotion&&!drag.CanPrepare,"historical preview does not authorize outside release");
            Same(drag.Preview(),last,"outside pointer leaves last preview only for drawing");
            Bad(()=>drag.Prepare(source),"outside release cannot publish last good board pose");
            Near(Board(source).Placement.X,0,"outside release never moves authoritative board");
        }
        private static void CameraChange()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var last=drag.Preview();
            Check(!drag.Propose(Frame(1.1),440,268),"changed camera invalidates frozen board input frame");
            Check(!drag.CanPrepare,"changed camera revokes accepted board release permission");
            Check(drag.Failure!=null,"camera mismatch has explicit diagnostic");
            Same(drag.Preview(),last,"camera mismatch does not move preview under new ray");
            Bad(()=>drag.Prepare(source),"changed-camera release cannot commit previous preview");
        }
        private static void ResizeChange()
        {
            var source=Empty();
            var drag=Drag(source);
            Move(drag);
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(0,1,0),90,801,600,out var frame),"resized frame constructible");
            Check(!drag.Propose(frame,440,268),"resized viewport rejects frozen board pointer basis");
            Check(!drag.CanPrepare,"resized viewport revokes destination");
            Check(!drag.Propose(null,440,268),"missing camera frame also revokes destination");
            Bad(()=>drag.Prepare(source),"missing/resized frame cannot prepare last good preview");
        }
        private static void WholeOutlineRefusal()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var last=drag.Preview();
            Check(!Move(drag,.49,0),"inside-window pointer cannot place board outline outside workspace");
            Check(drag.LastOutcome==WorkbenchDragSampleOutcome.Accepted,"outline refusal is mechanical, not missing pointer ray");
            Check(!drag.CanPrepare,"mechanical outline refusal revokes valid input release");
            Same(drag.Preview(),last,"outline refusal does not install partial candidate");
            Bad(()=>drag.Prepare(source),"outline refusal cannot publish previous valid assembly destination");
        }
        private static void OtherBoardRefusal()
        {
            var source=Empty();
            MountMotionFixture.AddBoard(source,"obstacle",new Placement(.25,0,0,0));
            var drag=Drag(source);
            Check(Move(drag,-.10,.08),"clear preview away from independent board accepted");
            var last=drag.Preview();
            Check(!Move(drag,.25,0),"preview collision with independent board refused");
            Check(!drag.CanPrepare,"board-overlap refusal revokes release permission");
            Same(drag.Preview(),last,"overlap refusal leaves previous preview unchanged");
            Bad(()=>drag.Prepare(source),"overlap release cannot commit last clear preview");
        }
        private static void BadPointer()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                var source=Empty();
                var drag=Drag(source);
                Move(drag);
                var last=drag.Preview();
                Bad(()=>drag.Propose(Frame(),bad,300),"nonfinite board motion X refused");
                Check(!drag.CanPrepare,"throwing pointer validation removes previous destination permission");
                Same(drag.Preview(),last,"nonfinite pointer cannot corrupt private board preview");
                Bad(()=>drag.Propose(Frame(),400,bad),"nonfinite board motion Y refused");
                drag.Cancel();
                Check(drag.State==BoardDragState.Cancelled,"bad pointer can be safely cancelled");
            }
        }
        private static void ResumeAfterRefusal()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            Move(drag,.49,0);
            Check(Move(drag,.12,.06),"new valid destination can resume open outline-refused gesture");
            Check(drag.Failure==null&&drag.CanPrepare,"new valid sample clears old mechanical refusal");
            Near(Board(drag.Preview()).Placement.X,.12,"resumed preview uses latest absolute pointer");
            Near(Board(drag.Prepare(source).After()).Placement.Y,.06,"resumed release does not substitute older good pose");
        }
        private static void OriginalRemainsAvailable()
        {
            var source=WithRoute(Legacy());
            var drag=Drag(source);
            Move(drag);
            Move(drag,.49,0);
            Bad(()=>drag.Prepare(source),"invalid final assembly destination refused");
            Check(drag.State==BoardDragState.Refused,"failed preparation closes gesture refused");
            Same(drag.OriginalDocument(),source,"terminal refusal keeps complete original available for restoration");
            Check(!drag.CanPrepare,"terminal refusal cannot authorize later publication");
        }
    }
}
