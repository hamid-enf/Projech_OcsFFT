using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardDragLifecycleTests
    {
        public static void Run()
        {
            ClickCannotPrepare();
            CompletionCloses();
            CancelArmed();
            CancelMoving();
            CancelAfterRefusalSample();
            FailedPrepareCloses();
            LatestReleaseWins();
            NoOpReleaseCloses();
            IndependentSessions();
        }
        private static void ClickCannotPrepare()
        {
            var source=Native();
            var drag=Drag(source);
            Bad(()=>drag.Prepare(source),"board click alone cannot prepare assembly motion");
            Check(drag.State==BoardDragState.Refused,"click preparation has explicit refusal state");
            Check(drag.Failure!=null,"click preparation records refusal detail");
            Closed(()=>Move(drag),"refused click cannot be reopened by later pointer");
            Same(drag.OriginalDocument(),source,"refused click preserves complete original document");
        }
        private static void CompletionCloses()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            var plan=drag.Prepare(source);
            Check(drag.State==BoardDragState.Prepared,"valid board release has explicit prepared terminal state");
            Check(!drag.CanPrepare,"prepared gesture cannot authorize another publication");
            Closed(()=>drag.Prepare(source),"board gesture cannot prepare twice");
            Closed(()=>Move(drag),"prepared gesture cannot accept pointer event");
            Closed(()=>drag.Review(),"prepared gesture cannot create a new mechanical review");
            Closed(()=>drag.Preview(),"prepared gesture cannot be reused for active preview");
            Closed(()=>drag.Cancel(),"prepared gesture cannot be relabelled cancelled");
            Same(plan.Before(),source,"terminal lifecycle operations do not alter Undo source");
            Near(Board(plan.After()).Placement.X,.10,"terminal lifecycle operations do not alter frozen release");
        }
        private static void CancelArmed()
        {
            var source=Empty();
            var drag=Drag(source);
            drag.Cancel();
            Check(drag.State==BoardDragState.Cancelled,"armed gesture can be cancelled before movement");
            Check(!drag.CanPrepare&&!drag.HasMotion,"cancelled click has no release candidate");
            drag.Cancel();
            Check(drag.State==BoardDragState.Cancelled,"repeated lost-capture cancellation is idempotent");
            Closed(()=>drag.Prepare(source),"cancelled click cannot become a document move");
            Same(drag.OriginalDocument(),source,"armed cancellation retains exact source");
        }
        private static void CancelMoving()
        {
            var source=WithRoute(Legacy());
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            Move(drag);
            drag.Cancel();
            Check(drag.State==BoardDragState.Cancelled,"moving board cancellation closes gesture");
            Check(!drag.CanPrepare,"cancelled moving board cannot publish");
            SamePose(drag.Proposed,drag.Original,"cancellation resets proposed board pose to original");
            Same(source,saved,"cancellation changes no authoritative route, body or board");
            Same(drag.OriginalDocument(),source,"cancelled board keeps complete restoration source");
            Closed(()=>Move(drag),"cancelled gesture cannot follow another mouse move");
            Closed(()=>drag.Preview(),"cancelled gesture does not advertise an active preview");
        }
        private static void CancelAfterRefusalSample()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            Check(!Move(drag,.49,0),"workflow has refused mechanical destination");
            drag.Cancel();
            Check(drag.State==BoardDragState.Cancelled,"refused sample remains cancellable before preparation");
            SamePose(drag.Proposed,Board(source).Placement,"cancel after refused sample restores original proposal");
            Same(drag.OriginalDocument(),source,"cancel after refused sample retains original contact record");
            Contacts(source,drag.OriginalDocument());
        }
        private static void FailedPrepareCloses()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            source.Title="newer document";
            Bad(()=>drag.Prepare(source),"newer document refuses original board release");
            Check(drag.State==BoardDragState.Refused,"stale preparation has terminal refusal state");
            Closed(()=>drag.Prepare(drag.OriginalDocument()),"restoring original document does not reopen consumed stale gesture");
            Closed(()=>Move(drag),"refused gesture cannot resume pointer sampling");
            Closed(()=>drag.Cancel(),"refused gesture is not overwritten as cancelled");
            Check(source.Title=="newer document","terminal refusal leaves newer authoritative edit intact");
        }
        private static void LatestReleaseWins()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag,.10,.08);
            var earlier=drag.Preview();
            Check(Move(drag,.13,.06),"final explicit release sample accepted");
            var plan=drag.Prepare(source);
            Near(Board(earlier).Placement.X,.10,"previous preview export remains frozen at earlier position");
            Near(Board(plan.After()).Placement.X,.13,"release uses newest X rather than penultimate MouseMove");
            Near(Board(plan.After()).Placement.Y,.06,"release uses newest Y rather than penultimate MouseMove");
            Near(Pose(plan.After()).X,Pose(source).X+.13,"owner follows same actual release as board");
            Contacts(source,plan.After());
        }
        private static void NoOpReleaseCloses()
        {
            var source=Native();
            var drag=Drag(source);
            Move(drag);
            drag.Propose(Frame(),400,300);
            var plan=drag.Prepare(source);
            Check(!plan.ChangesDocument,"round-trip board release is no-op");
            Check(drag.State==BoardDragState.Prepared,"no-op release still consumes one gesture");
            Closed(()=>drag.Prepare(source),"no-op release cannot be reused for later body movement");
            Same(plan.After(),source,"no-op release preserves exact contact and board documents");
        }
        private static void IndependentSessions()
        {
            var source=Native();
            var first=Drag(source);
            var second=Drag(source);
            Move(first,.1,.08);
            Move(second,-.1,-.08);
            first.Cancel();
            Check(second.CanPrepare,"cancelling one board gesture does not close another private baseline");
            Near(second.Proposed.X,-.1,"second gesture keeps independent proposal");
            var plan=second.Prepare(source);
            Near(Board(plan.After()).Placement.X,-.1,"independent second release uses its own destination");
            Same(source,first.OriginalDocument(),"independent gestures never mutate shared source reference");
        }
    }
}
