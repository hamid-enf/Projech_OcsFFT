using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentDragBoundaryTests
    {
        public static void Run()
        {
            Construction();
            ClickCannotPrepare();
            CollisionCannotReleaseLastGood();
            DeskCannotReleaseLastGood();
            OutsideCannotReleaseLastGood();
            CameraCannotReleaseLastGood();
            ResizeCannotReleaseLastGood();
            NonFinitePointer();
            CancelAfterRejectedDestination();
            ResumeAfterRejectedDestination();
        }
        private static void Construction()
        {
            var source=Source();
            Bad(()=>new BenchInstrumentDragSession(null,Scope,Frame(),400,300),"null instrument source refused");
            Bad(()=>new BenchInstrumentDragSession(source,Scope,null,400,300),"null projection frame refused");
            Bad(()=>new BenchInstrumentDragSession(source,"scope",Frame(),400,300),"unrecognized instrument body refused");
            Bad(()=>new BenchInstrumentDragSession(source,Scope,Frame(),-1,300),"outside initial pointer refused");
            Bad(()=>new BenchInstrumentDragSession(source,Scope,Frame(),400,601),"initial pointer below viewport refused");
            Bad(()=>new BenchInstrumentDragSession(source,Scope,Frame(elevation:0),400,300),"projection plane behind camera refused");
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                Bad(()=>new BenchInstrumentDragSession(source,Scope,Frame(),bad,300),"nonfinite down X refused");
                Bad(()=>new BenchInstrumentDragSession(source,Scope,Frame(),400,bad),"nonfinite down Y refused");
            }
        }
        private static void ClickCannotPrepare()
        {
            var source=Source();
            var drag=Drag(source);
            Bad(()=>drag.Prepare(source),"click does not prepare an instrument move");
            Check(drag.State==BenchInstrumentDragState.Refused,"invalid preparation has terminal refusal state");
            Check(drag.Failure!=null,"invalid preparation records actionable refusal");
            Check(!drag.CanPrepare,"refused click cannot authorize publication");
            Closed(()=>drag.Propose(Frame(),420,300),"refused click gesture cannot be reused");
            Layout(drag.OriginalLayout(),source.InstrumentLayout,"refused click preserves original restoration snapshot");
        }
        private static void CollisionCannotReleaseLastGood()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var good=drag.PreviewLayout();
            Check(!Move(drag,source,source.InstrumentLayout.X(Supply),source.InstrumentLayout.Y(Supply)),"overlapping body sample refused");
            Check(drag.HasMotion&&!drag.CanPrepare,"collision retains motion evidence but revokes release permission");
            Check(drag.Failure!=null,"collision has refusal detail");
            Layout(drag.PreviewLayout(),good,"collision leaves last good visual preview only");
            Bad(()=>drag.Prepare(source),"collision release cannot publish last good preview instead");
            Check(drag.State==BenchInstrumentDragState.Refused,"collision release closes gesture refused");
            Near(source.InstrumentLayout.Y(Scope),.132,"collision never mutates live body pose");
        }
        private static void DeskCannotReleaseLastGood()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var good=drag.PreviewLayout();
            // Top-down viewport covers +/-1 m horizontally. This pointer is
            // still inside the viewport but puts the body over the desk edge.
            Check(!Move(drag,source,-.90,.4),"whole-body desk crossing refused before publication");
            Check(!drag.CanPrepare,"desk crossing invalidates last release permission");
            Layout(drag.PreviewLayout(),good,"desk crossing cannot partially install invalid layout");
            Bad(()=>drag.Prepare(source),"desk crossing release refuses stale good preview");
            Near(source.InstrumentLayout.X(Scope),-.145,"desk refusal leaves original X");
        }
        private static void OutsideCannotReleaseLastGood()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var good=drag.PreviewLayout();
            Check(!drag.Propose(Frame(),801,300),"captured pointer outside viewport classified as refused proposal");
            Check(drag.LastOutcome==WorkbenchDragSampleOutcome.OutsideViewport,"outside release retains exact pointer failure kind");
            Check(!drag.CanPrepare,"outside release cannot authorize previous preview");
            Layout(drag.PreviewLayout(),good,"outside sample does not alter preview geometry");
            Bad(()=>drag.Prepare(source),"outside release cannot publish old body position");
        }
        private static void CameraCannotReleaseLastGood()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var good=drag.PreviewLayout();
            Check(!drag.Propose(Frame(elevation:1.135),400,200),"zoomed camera refuses old drag anchor");
            Check(!drag.CanPrepare,"camera change revokes previously accepted destination");
            Check(drag.Failure!=null,"camera mismatch reports failure");
            Layout(drag.PreviewLayout(),good,"camera mismatch does not move body under a different ray");
            Bad(()=>drag.Prepare(source),"camera mismatch cannot publish last good preview");
        }
        private static void ResizeCannotReleaseLastGood()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1.035),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(0,1,0),90,801,600,out var resized),"resized camera frame available");
            Check(!drag.Propose(resized,400,200),"viewport resize refuses old instrument anchor");
            Check(!drag.CanPrepare,"resize revokes previous accepted destination");
            Check(!drag.Propose(null,400,200),"missing camera frame also refuses old anchor");
            Check(!drag.CanPrepare,"missing frame cannot restore publication permission");
            Bad(()=>drag.Prepare(source),"missing frame cannot publish last valid preview");
        }
        private static void NonFinitePointer()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                var source=Source();
                var drag=Drag(source);
                MoveClear(drag,source);
                var good=drag.PreviewLayout();
                Bad(()=>drag.Propose(Frame(),bad,300),"nonfinite motion X refused");
                Check(!drag.CanPrepare,"throwing pointer validation revokes last release permission");
                Layout(drag.PreviewLayout(),good,"nonfinite pointer preserves last visible preview");
                Bad(()=>drag.Propose(Frame(),400,bad),"nonfinite motion Y refused");
                Check(!drag.CanPrepare,"second invalid coordinate cannot restore permission");
                drag.Cancel();
                Check(drag.State==BenchInstrumentDragState.Cancelled,"invalid pointer can be cancelled safely");
            }
        }
        private static void CancelAfterRejectedDestination()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Move(drag,source,.125,.132);
            drag.Cancel();
            Check(drag.State==BenchInstrumentDragState.Cancelled,"collision can be cancelled without publication");
            Layout(drag.OriginalLayout(),source.InstrumentLayout,"cancel after collision preserves exact original layout");
            Check(!drag.CanPrepare,"collision cancellation cannot be completed later");
            Closed(()=>drag.Prepare(source),"cancelled collision gesture rejects later prepare");
        }
        private static void ResumeAfterRejectedDestination()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Move(drag,source,.125,.132);
            Check(Move(drag,source,-.145,.45),"clear later sample recovers active collision preview");
            Check(drag.CanPrepare,"clear later sample restores release permission");
            Check(drag.Failure==null,"clear later sample clears old refusal detail");
            Near(drag.PreviewLayout().Y(Scope),.45,"resumed preview uses latest valid destination");
            Near(drag.Prepare(source).After().InstrumentLayout.Y(Scope),.45,"resumed release does not use pre-collision destination");
        }
    }
}
