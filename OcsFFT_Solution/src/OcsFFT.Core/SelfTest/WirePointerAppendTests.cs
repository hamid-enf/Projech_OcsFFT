using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePointerAppendTests
    {
        public static void Run()
        {
            Centre();
            OffCentre();
            ExplicitHeight();
            OutsideViewport();
            InvalidPlane();
            BackwardPlane();
            MissingOperands();
            OneHistoryOperation();
        }
        private static WorkbenchProjectionFrame Frame()=>BoardMotionFixture.Frame();
        private static void Centre()
        {
            var source=Source();
            var draft=WirePointerAppend.Prepare(source,Id,Frame(),400,300,.01);
            Point(Route(draft.Candidate()).ControlPoints[2],P(0,0,.01),"centre pointer appends world ray intersection, not existing control offset");
            Check(Route(source).ControlPoints.Count==2,"pointer append remains private until publication");
            Identity(Route(source),Route(draft.Candidate()));
            Sections(source,draft.Candidate());
        }
        private static void OffCentre()
        {
            var source=Source();
            var draft=WirePointerAppend.Prepare(source,Id,Frame(),440,268,0);
            Point(Route(draft.Candidate()).ControlPoints[2],P(.1,.08,0),"off-centre click converts DIP coordinates into workspace metres");
            Check(draft.ControlsBefore==2&&draft.ControlsAfter==3,"pointer append review retains control counts");
            Check(draft.InstructionCount==1,"pointer append produces one explicit instruction");
        }
        private static void ExplicitHeight()
        {
            var source=Source();
            var draft=WirePointerAppend.Prepare(source,Id,Frame(),440,268,.2);
            Point(Route(draft.Candidate()).ControlPoints[2],P(.08,.064,.2),"elevated pointer plane uses correct perspective scale");
            var below=WirePointerAppend.Prepare(source,Id,Frame(),440,268,-.1);
            Point(Route(below.Candidate()).ControlPoints[2],P(.11,.088,-.1),"negative supported plane is explicit, never clamped to active board");
        }
        private static void OutsideViewport()
        {
            var source=Source();
            foreach(var pointer in new[] {P(-1,300,0),P(801,300,0),P(400,-1,0),P(400,601,0)})
                Bad(()=>WirePointerAppend.Prepare(source,Id,Frame(),pointer.X,pointer.Y,.01),"outside click cannot append by extrapolated camera ray");
            Bad(()=>WirePointerAppend.Prepare(source,Id,Frame(),double.NaN,300,.01),"nonfinite pointer X refused");
            Bad(()=>WirePointerAppend.Prepare(source,Id,Frame(),400,double.PositiveInfinity,.01),"nonfinite pointer Y refused");
            Check(Route(source).ControlPoints.Count==2,"outside pointer rejection preserves source path");
        }
        private static void InvalidPlane()
        {
            var source=Source();
            foreach(double z in new[] {double.NaN,double.PositiveInfinity,-.50001,.50001})
                Bad(()=>WirePointerAppend.Prepare(source,Id,Frame(),400,300,z),"invalid or unsupported pointer plane refused");
            Check(Route(source).ControlPoints.Count==2,"invalid plane rejection does not append to default plane");
        }
        private static void BackwardPlane()
        {
            var source=Source();
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,-.2),new ExteriorPoint(0,0,-1),new ExteriorPoint(0,1,0),90,800,600,out var frame),"backward-plane test camera exists");
            Bad(()=>WirePointerAppend.Prepare(source,Id,frame,400,300,.01),"plane behind camera cannot append control");
            Check(Route(source).ControlPoints.Count==2,"backward ray rejection preserves source control inventory");
        }
        private static void MissingOperands()
        {
            var source=Source();
            Bad(()=>WirePointerAppend.Prepare(source,Id,null,400,300,.01),"missing projection cannot append control");
            Bad(()=>WirePointerAppend.Prepare(null,Id,Frame(),400,300,.01),"missing document cannot append control");
            Bad(()=>WirePointerAppend.Prepare(source,default,Frame(),400,300,.01),"missing identity never selects first route");
            Bad(()=>WirePointerAppend.Prepare(source,new WireRouteId("absent"),Frame(),400,300,.01),"absent route cannot be created by path-edit click");
        }
        private static void OneHistoryOperation()
        {
            var source=Source();
            var draft=WirePointerAppend.Prepare(source,Id,Frame(),440,268,.01);
            var plan=draft.Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==1&&workspace.Publications==1,"one pointer bend click creates one reversible accepted operation");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"pointer bend Undo restores original exact route");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,plan.After(),"pointer bend Redo replays frozen point, not changed camera");
        }
    }
}
