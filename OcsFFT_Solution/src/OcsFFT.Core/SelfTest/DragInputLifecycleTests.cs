using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DragInputLifecycleTests
    {
        public static void Run()
        {
            ClickIsNotMotion();
            CompletionCloses();
            CancellationCloses();
            CancelAfterFailedSample();
            FinalSampleWins();
            ManyIndependentGestures();
        }
        private static void ClickIsNotMotion()
        {
            var input=Input();
            Closed(()=>input.Complete(),"armed click cannot complete");
            Move(input,.02,.03,201,151);
            Closed(()=>input.Complete(),"screen jitter cannot complete");
            Check(input.State==WorkbenchDragInputState.Armed,"failed completion leaves cancellation available");
            Pose(input.Proposed,Original,"click completion refusal does not move original");
            input.Cancel();
            Check(input.State==WorkbenchDragInputState.Cancelled,"click can be explicitly cancelled");
        }
        private static void CompletionCloses()
        {
            var input=Input();
            Move(input);
            var before=input.Proposed;
            Pose(input.Complete(),before,"complete returns last accepted absolute pose");
            Check(input.State==WorkbenchDragInputState.Completed,"completion has explicit terminal state");
            Check(!input.CanComplete,"completed gesture cannot authorize second publication");
            Check(input.HasAcceptedSample,"completion preserves evidence that motion happened");
            Closed(()=>input.Complete(),"second completion refused");
            Closed(()=>Move(input,.02,.03),"completed gesture cannot receive another pointer");
            Closed(()=>input.Cancel(),"completion cannot be rewritten as cancellation");
            Pose(input.Proposed,before,"terminal operations cannot mutate completed pose");
        }
        private static void CancellationCloses()
        {
            var input=Input();
            Move(input);
            input.Cancel();
            Pose(input.Proposed,Original,"cancel restores original proposal");
            Near(input.OffsetX,0,"cancel restores horizontal offset");
            Near(input.OffsetY,0,"cancel restores vertical offset");
            Check(input.State==WorkbenchDragInputState.Cancelled,"cancel has explicit terminal state");
            Check(!input.CanComplete,"cancel cannot be published");
            input.Cancel();
            Check(input.State==WorkbenchDragInputState.Cancelled,"repeated lost capture cancellation is idempotent");
            Closed(()=>input.Complete(),"cancelled gesture cannot complete");
            Closed(()=>Move(input),"cancelled gesture cannot accept pointer event");
            Pose(input.Original,Original,"cancel never rewrites immutable origin");
        }
        private static void CancelAfterFailedSample()
        {
            foreach(bool missing in new[] {false,true})
            {
                var input=Input();
                Move(input);
                if(missing) input.Sample(250,180,800,600,false,default(ExteriorPoint));
                else Move(input,.4,.5,-1,150);
                Check(!input.CanComplete,"bad final sample blocks completion before cancellation");
                input.Cancel();
                Pose(input.Proposed,Original,"cancel restores original after bad final sample");
                Check(input.State==WorkbenchDragInputState.Cancelled,"bad sample does not block explicit cancel");
            }
        }
        private static void FinalSampleWins()
        {
            var input=Input();
            Move(input,.01,.02);
            // MouseUp can be delivered after a coalesced move stream. The
            // caller samples release explicitly instead of publishing preview.
            Move(input,.025,-.015,240,190);
            var released=input.Complete();
            Near(released.X,Original.X+.025,"release uses final X, not previous MouseMove X");
            Near(released.Y,Original.Y-.015,"release uses final Y, not previous MouseMove Y");
            Near(released.Z,Original.Z,"release sample cannot add visual lift");
            Near(released.RotationRadians,Original.RotationRadians,"release sample cannot rotate owner");
        }
        private static void ManyIndependentGestures()
        {
            var first=Input();
            var second=Input();
            Move(first,.04,.02);
            Move(second,-.03,-.01);
            first.Cancel();
            Near(second.OffsetX,-.03,"cancelling one tracker does not change another tracker X");
            Near(second.OffsetY,-.01,"cancelling one tracker does not change another tracker Y");
            Check(second.CanComplete,"independent tracker remains publishable");
            var saved=second.Complete();
            var next=new WorkbenchDragInput(saved,300,200,800,600,new ExteriorPoint(.1,.1,0));
            next.Sample(310,210,800,600,true,new ExteriorPoint(.11,.12,0));
            Near(next.OffsetX,.01,"next gesture uses its own grab point");
            Near(next.OffsetY,.02,"next gesture has no previous-event residue");
            Near(next.Complete().X,Original.X-.02,"successive gestures compose document positions, not screen pixels");
        }
    }
}
