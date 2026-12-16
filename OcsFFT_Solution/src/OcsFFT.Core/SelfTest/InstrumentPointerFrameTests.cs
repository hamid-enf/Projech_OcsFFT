using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentPointerFrameTests
    {
        public static void Run()
        {
            CameraReturnRequiresNewSample();
            OutsideReturnRequiresNewSample();
            ChangedFov();
            ChangedCameraUp();
            DifferentPlaneHeight();
            PoleCameraWithRotatedUp();
            LastReleaseNotPenultimate();
            ExactDeskBodyBoundary();
            RefusedFrameKeepsOriginalRestoration();
        }
        private static void CameraReturnRequiresNewSample()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(!drag.Propose(Frame(elevation:1.2),400,200),"camera mismatch refuses instrument sample");
            Check(!drag.CanPrepare,"camera mismatch does not leave old publication permission live");
            Check(Move(drag,source,-.145,.45),"explicit new sample in restored original frame can resume active gesture");
            Check(drag.Failure==null&&drag.CanPrepare,"new original-frame sample clears mismatch and authorizes only new pose");
            Near(drag.Prepare(source).After().InstrumentLayout.Y(Scope),.45,"camera-return release uses newly sampled destination");
        }
        private static void OutsideReturnRequiresNewSample()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(!drag.Propose(Frame(),-1,200),"outside captured sample refused");
            Check(!drag.CanPrepare,"outside sample removes old release permission");
            Check(Move(drag,source,-.145,.42),"reentered pointer explicitly resumes gesture");
            Check(drag.CanPrepare,"reentry permission depends on new valid world sample");
            Near(drag.Prepare(source).After().InstrumentLayout.Y(Scope),.42,"reentered release uses newest destination");
        }
        private static void ChangedFov()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1.035),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(0,1,0),60,800,600,out var zoomed),"different FOV frame exists");
            Check(!drag.Propose(zoomed,400,200),"FOV change invalidates original pointer ray mapping");
            Check(!drag.CanPrepare,"FOV change cannot authorize stale release");
            Bad(()=>drag.Prepare(source),"FOV mismatch release refused");
            Near(source.InstrumentLayout.Y(Scope),.132,"FOV refusal does not move authoritative body");
        }
        private static void ChangedCameraUp()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1.035),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(1,0,0),90,800,600,out var rolled),"different camera-up frame exists");
            Check(!drag.Propose(rolled,400,200),"pole camera-up change cannot rotate original drag basis silently");
            Check(!drag.CanPrepare,"rolled camera revokes accepted destination");
            Layout(drag.OriginalLayout(),source.InstrumentLayout,"rolled-camera refusal preserves original layout for cancellation");
            drag.Cancel();
            Check(drag.State==BenchInstrumentDragState.Cancelled,"rolled-camera gesture can be safely cancelled");
        }
        private static void DifferentPlaneHeight()
        {
            var source=Source();
            var frame=Frame(elevation:2.035);
            var drag=new BenchInstrumentDragSession(source,Scope,frame,400,300);
            Check(drag.Propose(frame,400,246.4),"higher camera requires proportionally smaller screen travel for same world move");
            Near(drag.ProposedY,.4,"instrument drag projects onto instrument .035 m plane, not world zero");
            Near(drag.ProposedX,-.145,"higher camera retains body X for vertical screen movement");
            var plan=drag.Prepare(source);
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"height-aware release persists correct body centre");
            OnlyLayout(plan,"camera height aware body drag");
        }
        private static void PoleCameraWithRotatedUp()
        {
            var source=Source();
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1.035),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(-1,0,0),90,800,600,out var frame),"rotated-up pole frame exists");
            var drag=new BenchInstrumentDragSession(source,Scope,frame,400,300);
            // Right on screen points along world +Y for this camera azimuth.
            Check(drag.Propose(frame,507.2,300),"rotated pole basis accepts horizontal screen movement");
            Near(drag.ProposedY,.4,"rotated pole screen X maps to correct world Y");
            Near(drag.ProposedX,-.145,"rotated pole screen X does not invent world X displacement");
            Near(drag.Prepare(source).After().InstrumentLayout.Y(Scope),.4,"rotated pole release retains true world body pose");
        }
        private static void LastReleaseNotPenultimate()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var first=drag.PreviewLayout();
            Check(Move(drag,source,-.12,.46),"explicit final release sample accepted");
            var plan=drag.Prepare(source);
            Near(first.Y(Scope),.4,"previous exported preview remains a stable old value");
            Near(plan.After().InstrumentLayout.X(Scope),-.12,"final release uses newest X");
            Near(plan.After().InstrumentLayout.Y(Scope),.46,"final release uses newest Y");
            Near(source.InstrumentLayout.X(Scope),-.145,"final release preparation does not mutate source X");
            Near(source.InstrumentLayout.Y(Scope),.132,"final release preparation does not mutate source Y");
        }
        private static void ExactDeskBodyBoundary()
        {
            var source=Source();
            var drag=Drag(source);
            double top=.67-source.InstrumentLayout.HalfY(Scope);
            Check(Move(drag,source,-.145,top),"exact complete-body desk boundary is a valid pointer destination");
            Check(drag.CanPrepare,"exact body boundary authorizes release");
            Near(drag.PreviewLayout().Y(Scope),top,"boundary preview retains exact requested body centre");
            var plan=drag.Prepare(source);
            Near(plan.After().InstrumentLayout.Y(Scope),top,"boundary release does not pull body inward by a hidden tolerance");
            var refused=Drag(source);
            Check(!Move(refused,source,-.145,top+1e-5),"body just beyond desk boundary refused despite in-viewport pointer");
            Check(refused.LastOutcome==WorkbenchDragSampleOutcome.Accepted,"desk refusal is geometric, not a failed pointer projection");
            Check(!refused.CanPrepare,"geometric refusal blocks valid pointer from publishing");
        }
        private static void RefusedFrameKeepsOriginalRestoration()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var original=drag.OriginalLayout();
            Check(!drag.Propose(null,400,200),"missing frame refused after accepted preview");
            Layout(drag.OriginalLayout(),original,"missing frame does not corrupt cancellation layout");
            Bad(()=>drag.Prepare(source),"missing-frame final release cannot publish old sample");
            Layout(drag.OriginalLayout(),source.InstrumentLayout,"refused terminal state still exports exact original layout for UI rollback");
            Check(drag.State==BenchInstrumentDragState.Refused,"missing-frame prepare has explicit refusal terminal state");
            Check(!drag.CanPrepare,"terminal refusal cannot regain publication permission");
        }
    }
}
