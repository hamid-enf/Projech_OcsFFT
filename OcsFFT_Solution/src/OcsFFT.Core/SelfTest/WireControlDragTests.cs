using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WireControlDragTests
    {
        public static void Run()
        {
            Threshold();
            AbsoluteSamples();
            OffsetAnchor();
            ElevatedPlane();
            ReturnToOrigin();
            PrivateExports();
            IndexValidation();
            FinalRelease();
        }
        internal static WorkbenchProjectionFrame Frame(double height=1)=>BoardMotionFixture.Frame(height);
        internal static WireControlDragSession Drag(LabProject source=null,int index=0,double x=400,double y=300)
            =>new WireControlDragSession(source??Source(),Id,index,Frame(),x,y);
        internal static bool Move(WireControlDragSession drag,double dx=.1,double dy=.08)
        {
            double height=1-drag.Original.Z;
            return drag.Propose(Frame(),400+dx*400/height,300-dy*400/height);
        }
        private static void Threshold()
        {
            var source=Source();
            var drag=Drag(source);
            Check(!drag.Propose(Frame(),401,301),"control click jitter remains below movement threshold");
            Check(!drag.HasMotion&&!drag.CanPrepare,"below-threshold control sample cannot release");
            Check(drag.LastOutcome==WorkbenchDragSampleOutcome.BelowThreshold,"control jitter has explicit sample classification");
            Same(drag.Preview(),source,"control jitter preview remains exact original");
            Check(Move(drag),"clear control movement accepted");
            Check(drag.HasMotion&&drag.CanPrepare,"accepted control sample permits release");
            Point(drag.Proposed,P(.1,.10,.01),"control displacement adds to authored point instead of snapping centre under pointer");
        }
        private static void AbsoluteSamples()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag,.02,.03);
            Move(drag,.06,.05);
            Move(drag,.10,.08);
            Point(drag.Proposed,P(.1,.1,.01),"control samples resolve against frozen pointer-down, not previous preview");
            for(int i=0;i<20;i++) Move(drag,.10,.08);
            Point(drag.Proposed,P(.1,.1,.01),"repeated identical samples never integrate drift");
            Point(Route(drag.Preview()).ControlPoints[1],Route(source).ControlPoints[1],"drag leaves unselected authored controls fixed");
            Identity(Route(source),Route(drag.Preview()));
        }
        private static void OffsetAnchor()
        {
            var source=Source();
            var drag=Drag(source,0,420,310);
            double height=1-drag.Original.Z;
            Check(drag.Propose(Frame(),420+.1*400/height,310-.08*400/height),"off-centre authored control grab accepts displacement");
            Point(drag.Proposed,P(.1,.1,.01),"off-centre grab retains exact original grab offset");
            Near(drag.Original.X,0,"off-centre grab does not rewrite frozen control origin");
            Near(drag.Original.Y,.02,"off-centre grab preserves original authored Y");
        }
        private static void ElevatedPlane()
        {
            var source=Controls(P(.02,.03,.2),P(-.02));
            var drag=Drag(source);
            Check(Move(drag,.10,.08),"elevated control uses its own frozen plane");
            Point(drag.Proposed,P(.12,.11,.2),"elevated control preserves exact Z while translating XY");
            var plan=drag.Prepare(source);
            Point(Route(plan.After()).ControlPoints[0],P(.12,.11,.2),"elevated control release retains frozen plane, not active board plane");
            Sections(source,plan.After());
        }
        private static void ReturnToOrigin()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            Check(drag.Propose(Frame(),400,300),"return to down point after threshold is valid final sample");
            Check(drag.CanPrepare,"return-to-origin is accepted no-op release, not click-jitter refusal");
            var plan=drag.Prepare(source);
            Check(!plan.ChangesDocument,"return-to-origin control drag freezes exact no-op");
            Same(plan.After(),source,"return-to-origin preserves exact original control representation");
        }
        private static void PrivateExports()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            var export=drag.Preview();
            export.Title="mutated preview";
            export.WireRoutes.Remove(Id);
            Check(drag.Preview().Title!="mutated preview","drag preview metadata export remains private");
            Check(Route(drag.Preview()).ControlPoints.Count==2,"drag preview route export remains private");
            Check(drag.Matches(source),"private preview mutation cannot make unchanged original stale");
        }
        private static void IndexValidation()
        {
            var source=Source();
            Bad(()=>Drag(source,-1),"negative control index cannot select start pin");
            Bad(()=>Drag(source,2),"count index cannot select end pin");
            Bad(()=>Drag(Controls(),0),"route with no authored controls cannot create pin drag");
            Bad(()=>new WireControlDragSession(source,Id,0,null,400,300),"missing camera frame refused");
            Bad(()=>Drag(Controls(P(.6)),0),"unsupported imported control cannot become implicit clamped drag baseline");
        }
        private static void FinalRelease()
        {
            var source=Source();
            var drag=Drag(source,1);
            Move(drag,.03,-.04);
            var plan=drag.Prepare(source);
            Check(drag.State==WireControlDragState.Prepared&&!drag.CanPrepare,"control release closes drag");
            Point(Route(plan.After()).ControlPoints[1],P(.04,-.02,.01),"control release updates only selected authored index");
            Point(Route(plan.After()).ControlPoints[0],Route(source).ControlPoints[0],"control release retains first control");
            Sections(source,plan.After());
        }
    }
}
