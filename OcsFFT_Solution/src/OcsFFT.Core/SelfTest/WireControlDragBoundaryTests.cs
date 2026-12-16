using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;
using static Enf.OcsFFT.Core.WireControlDragTests;

namespace Enf.OcsFFT.Core
{
    internal static class WireControlDragBoundaryTests
    {
        public static void Run()
        {
            OutsideViewport();
            ChangedCamera();
            ChangedViewport();
            WorkspaceRefusal();
            InvalidFinalRelease();
            StaleRelease();
            NullRelease();
        }
        private static void OutsideViewport()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            var good=drag.Preview();
            Check(!drag.Propose(Frame(),801,200),"outside captured viewport cannot drag control");
            Check(drag.LastOutcome==WorkbenchDragSampleOutcome.OutsideViewport,"outside control sample classified");
            Check(!drag.CanPrepare,"outside sample revokes previous valid release permission");
            Same(drag.Preview(),good,"outside sample retains drawable last preview only");
            Check(Move(drag,.02,.03),"pointer can reenter unchanged frozen frame");
            Check(drag.CanPrepare,"valid reentry restores control release permission");
        }
        private static void ChangedCamera()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            Check(!drag.Propose(Frame(1.1),440,268),"changed camera invalidates control pointer mapping");
            Check(!drag.CanPrepare&&drag.Failure.Contains("Camera"),"changed camera revokes control release with explicit reason");
            Check(Move(drag,.03,.04),"explicit original-frame sample can resume private control gesture");
            Point(drag.Proposed,P(.03,.06,.01),"resumed gesture retains original world scale");
        }
        private static void ChangedViewport()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            Check(WorkbenchProjectionFrame.TryCreate(new Lab.Domain.ExteriorPoint(0,0,1),new Lab.Domain.ExteriorPoint(0,0,-1),
                new Lab.Domain.ExteriorPoint(0,1,0),90,1600,1200,out var larger),"resized camera frame constructed");
            Check(!drag.Propose(larger,880,536),"resized control gesture cannot reinterpret original DIP offset");
            Check(!drag.CanPrepare,"resized frame revokes control release");
            Bad(()=>drag.Prepare(source),"resized final sample cannot publish old valid control candidate");
            Check(drag.State==WireControlDragState.Refused,"resized final release is explicit terminal refusal");
        }
        private static void WorkspaceRefusal()
        {
            var source=Controls(P(.49,.02,.01));
            var drag=Drag(source);
            Move(drag,-.02,.02);
            var good=drag.Preview();
            Check(!Move(drag,.02,.02),"control projection crossing workspace boundary refused");
            Check(!drag.CanPrepare,"mechanical control refusal revokes release permission");
            Same(drag.Preview(),good,"mechanical control refusal leaves last preview drawable, not publishable");
            Check(Move(drag,-.03,.01),"control can recover with valid in-domain sample");
            Point(Route(drag.Prepare(source).After()).ControlPoints[0],P(.46,.03,.01),"recovered control release uses latest valid destination");
        }
        private static void InvalidFinalRelease()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            drag.Propose(Frame(),-1,300);
            Bad(()=>drag.Prepare(source),"outside final release never publishes previous good control sample");
            Check(drag.State==WireControlDragState.Refused,"outside final release closes drag refused");
            Point(Route(source).ControlPoints[0],P(0,.02,.01),"outside release leaves authoritative control at original");
        }
        private static void StaleRelease()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            source.Title="newer independent authoring";
            Check(!drag.Matches(source),"newer independent document edit invalidates control release");
            Bad(()=>drag.Prepare(source),"stale control drag cannot restore older full document");
            Check(source.Title=="newer independent authoring","stale control release preserves newer document");
            Check(drag.State==WireControlDragState.Refused,"stale control release closes drag refused");
        }
        private static void NullRelease()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            Bad(()=>drag.Prepare(null),"null authoritative document cannot authorize control release");
            Check(drag.State==WireControlDragState.Refused,"null authoritative release has explicit refused state");
            Same(drag.OriginalDocument(),source,"null release leaves frozen restoration document intact");
        }
    }
}
