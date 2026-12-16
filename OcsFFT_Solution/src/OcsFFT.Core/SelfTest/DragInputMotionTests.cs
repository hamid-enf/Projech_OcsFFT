using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DragInputMotionTests
    {
        public static void Run()
        {
            HorizontalThreshold();
            VerticalThreshold();
            DiagonalThreshold();
            AbsoluteOffsets();
            PreserveMechanicalPose();
            ReturnToOrigin();
            FailedProjection();
            LeaveAndReenter();
            Resize();
            PlaneTolerance();
        }
        private static void HorizontalThreshold()
        {
            foreach(double sign in new[] {-1d,1d})
            {
                var input=Input();
                Check(Move(input,.3,.2,200+sign*3.499,150)==WorkbenchDragSampleOutcome.BelowThreshold,"subthreshold horizontal motion ignored");
                Pose(input.Proposed,Original,"large world motion cannot bypass screen threshold");
                Check(input.State==WorkbenchDragInputState.Armed,"horizontal jitter stays armed");
                Check(Move(input,.01,0,200+sign*3.5,150)==WorkbenchDragSampleOutcome.Accepted,"exact horizontal threshold starts drag");
                Near(input.OffsetX,.01,"threshold does not subtract a world dead zone");
                Near(input.OffsetY,0,"horizontal sample has no invented Y offset");
                Check(input.CanComplete,"threshold crossing enables release");
            }
        }
        private static void VerticalThreshold()
        {
            foreach(double sign in new[] {-1d,1d})
            {
                var input=Input();
                Check(Move(input,0,.3,200,150+sign*3.499)==WorkbenchDragSampleOutcome.BelowThreshold,"subthreshold vertical motion ignored");
                Check(!input.HasAcceptedSample,"vertical jitter has not accepted a world offset");
                Check(Move(input,0,-.02,200,150+sign*3.5)==WorkbenchDragSampleOutcome.Accepted,"exact vertical threshold starts drag");
                Near(input.OffsetX,0,"vertical sample has no invented X offset");
                Near(input.OffsetY,-.02,"world direction is not inferred from screen sign");
            }
        }
        private static void DiagonalThreshold()
        {
            var input=Input(5);
            Check(Move(input,.01,.01,202.999,154)==WorkbenchDragSampleOutcome.BelowThreshold,"Euclidean threshold rejects point inside radius");
            Check(Move(input,.01,.01,203,154)==WorkbenchDragSampleOutcome.Accepted,"3-4-5 diagonal reaches threshold");
            Check(input.State==WorkbenchDragInputState.Moving,"diagonal crossing starts motion");
            var diagonal=Input();
            Check(Move(diagonal,.02,.03,202.5,152.5)==WorkbenchDragSampleOutcome.Accepted,"diagonal can cross radius before either component reaches threshold");
            Near(diagonal.OffsetX,.02,"diagonal X comes from projection");
            Near(diagonal.OffsetY,.03,"diagonal Y comes from projection");
        }
        private static void AbsoluteOffsets()
        {
            var input=Input();
            Move(input,.01,.02);
            for(int i=0;i<1000;i++) Move(input,.01,.02);
            Near(input.OffsetX,.01,"repeated pointer events do not integrate X drift");
            Near(input.OffsetY,.02,"repeated pointer events do not integrate Y drift");
            Move(input,-.03,.04,250,220);
            Near(input.Proposed.X,Original.X-.03,"new sample is relative to frozen grab point");
            Near(input.Proposed.Y,Original.Y+.04,"new sample is not relative to previous preview");
            Move(input,.01,.02);
            Near(input.OffsetX,.01,"returning to previous sample returns exact absolute X");
            Near(input.OffsetY,.02,"returning to previous sample returns exact absolute Y");
            Near(input.Anchor.X,Anchor.X,"motion never rewrites anchor X");
            Near(input.Anchor.Y,Anchor.Y,"motion never rewrites anchor Y");
        }
        private static void PreserveMechanicalPose()
        {
            foreach(double heading in new[] {-Math.PI,0,.7,Math.PI,2*Math.PI})
            foreach(double z in new[] {-.03,0,.03})
            {
                var original=new Placement(.12,-.08,z,heading);
                var input=new WorkbenchDragInput(original,200,150,800,600,Anchor);
                Move(input,-.015,.025);
                Near(input.Proposed.Z,z,"pointer motion never persists visual preview lift");
                Near(input.Proposed.RotationRadians,heading,"translation never normalizes or rotates mechanical heading");
                Pose(input.Original,original,"input origin is immutable across translation");
                var completed=input.Complete();
                Near(completed.Z,z,"release does not introduce a lift");
                Near(completed.RotationRadians,heading,"release preserves authored heading");
            }
        }
        private static void ReturnToOrigin()
        {
            var input=Input();
            Move(input,.04,-.03);
            Check(Move(input,0,0,200,150)==WorkbenchDragSampleOutcome.Accepted,"moving gesture can return inside initial dead zone");
            Check(input.CanComplete,"return to origin is a valid explicit no-op release");
            Pose(input.Complete(),Original,"round trip returns exact original placement");
            var near=Input();
            Move(near,.04,-.03);
            Move(near,.00001,-.00001,201,151);
            Near(near.OffsetX,.00001,"threshold is not reapplied after crossing");
            Near(near.OffsetY,-.00001,"fine final adjustment remains possible");
        }
        private static void FailedProjection()
        {
            var input=Input();
            Check(input.Sample(210,160,800,600,false,default(ExteriorPoint))==WorkbenchDragSampleOutcome.ProjectionUnavailable,"initial projection failure typed");
            Check(input.State==WorkbenchDragInputState.Armed,"projection failure cannot start motion");
            Check(!input.CanComplete,"projection failure cannot authorize release");
            Move(input);
            var last=input.Proposed;
            Check(input.Sample(220,170,800,600,false,default(ExteriorPoint))==WorkbenchDragSampleOutcome.ProjectionUnavailable,"later projection failure typed");
            Pose(input.Proposed,last,"projection failure leaves last visual preview intact");
            Check(input.HasAcceptedSample,"projection failure retains historical accepted-sample evidence");
            Check(!input.CanComplete,"historical preview cannot authorize release on missing ray");
            Closed(()=>input.Complete(),"missing release ray cannot complete previous sample");
            Move(input,.03,.04,230,180);
            Check(input.CanComplete,"good later projection resumes open gesture");
            Near(input.Complete().X,Original.X+.03,"resumed gesture uses latest accepted world coordinate");
        }
        private static void LeaveAndReenter()
        {
            var input=Input();
            Move(input);
            var last=input.Proposed;
            Check(Move(input,.5,.5,-10,50)==WorkbenchDragSampleOutcome.OutsideViewport,"captured pointer can leave viewport without accepting world pose");
            Pose(input.Proposed,last,"outside sample preserves last preview");
            Check(!input.CanComplete,"outside release cannot drop onto stale preview");
            Closed(()=>input.Complete(),"outside release refused");
            Check(Move(input,.02,-.01,250,180)==WorkbenchDragSampleOutcome.Accepted,"reentry resumes motion");
            Near(input.OffsetX,.02,"reentry displacement uses original anchor");
            Near(input.OffsetY,-.01,"reentry does not use outside sample as anchor");
            input.Complete();
            Check(input.State==WorkbenchDragInputState.Completed,"reentered release completes normally");
        }
        private static void Resize()
        {
            var input=Input();
            Check(input.MatchesViewport(800,600),"original viewport matches");
            Check(!input.MatchesViewport(800.00001,600),"fractional width resize detected");
            Check(!input.MatchesViewport(800,600.00001),"fractional height resize detected");
            Check(!input.MatchesViewport(600,800),"viewport aspect swap detected");
            Bad(()=>input.Sample(210,160,801,600,true,World(.01,.02)),"width resize rejects pointer sample");
            Bad(()=>input.Sample(210,160,800,601,true,World(.01,.02)),"height resize rejects pointer sample");
            Check(!input.HasAcceptedSample,"resized samples never accepted");
            Pose(input.Proposed,Original,"resize cannot translate package");
            Move(input);
            Check(input.CanComplete,"original unchanged frame can still produce an explicit sample");
        }
        private static void PlaneTolerance()
        {
            var input=Input();
            Check(input.Sample(210,160,800,600,true,World(.01,.02,1e-9))==WorkbenchDragSampleOutcome.Accepted,"tiny plane arithmetic noise tolerated");
            Near(input.Proposed.Z,Original.Z,"projection plane noise does not alter stored Z");
            Bad(()=>input.Sample(220,170,800,600,true,World(.03,.04,1e-6)),"different projection plane rejected");
            Bad(()=>input.Sample(220,170,800,600,true,World(.03,.04,-1e-6)),"different lower projection plane rejected");
            var elevated=new WorkbenchDragInput(Original,200,150,800,600,new ExteriorPoint(.02,-.01,.035));
            Check(elevated.Sample(210,160,800,600,true,new ExteriorPoint(.03,.01,.035))==WorkbenchDragSampleOutcome.Accepted,"nonzero frozen plane is supported");
            Near(elevated.OffsetX,.01,"elevated plane X offset");
            Near(elevated.OffsetY,.02,"elevated plane Y offset");
            Near(elevated.Proposed.Z,Original.Z,"projection plane elevation is not mechanical elevation");
        }
    }
}
