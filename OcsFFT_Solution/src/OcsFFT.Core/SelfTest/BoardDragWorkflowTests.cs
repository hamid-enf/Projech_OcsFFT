using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardDragWorkflowTests
    {
        public static void Run()
        {
            MultiSampleRelease();
            CancelledFinalRelease();
            NewGestureAfterUndo();
            RefusedNewerWorkspace();
        }
        private static void MultiSampleRelease()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var drag=Drag(source);
            Check(!drag.Propose(Frame(),401,301),"workflow begins with harmless board pointer jitter");
            Check(!drag.HasMotion,"workflow jitter is not accepted movement");
            Check(Move(drag,.10,.08),"workflow accepts first clear assembly preview");
            Check(!Move(drag,.49,0),"workflow refuses whole-outline boundary crossing");
            Check(!drag.CanPrepare,"workflow outline failure cannot release previous good preview");
            Check(Move(drag,.12,.06),"workflow can resume after mechanical refusal");
            Check(!drag.Propose(Frame(),801,200),"workflow classifies outside captured pointer");
            Check(!drag.CanPrepare,"workflow outside pointer blocks publication");
            Check(Move(drag,.11,.05),"workflow can reenter unchanged viewport");
            Check(!drag.Propose(Frame(1.1),440,268),"workflow refuses changed camera mapping");
            Check(!drag.CanPrepare,"workflow changed frame revokes release permission");
            Check(Move(drag,.13,.07),"workflow explicitly resamples original camera frame");
            var plan=drag.Prepare(workspace.Read());
            Near(Board(plan.After()).Placement.X,.13,"workflow freezes latest release X");
            Near(Board(plan.After()).Placement.Y,.07,"workflow freezes latest release Y");
            Same(workspace.Current,source,"workflow preparation remains unpublished");
            journal.Apply(plan.Label,workspace.Read(),p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Publications==1,"many pointer samples produce one whole assembly publication");
            Check(journal.UndoCount==1&&journal.Revision==1,"many pointer samples produce one reversible history operation");
            Contacts(source,workspace.Current);
            Near(workspace.Current.WireRoutes.Routes[0].ControlPoints[0].X,.13,"route anchor and board publish at same final release");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"workflow Undo restores original frame, routes and children");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,plan.After(),"workflow Redo restores exact frozen assembly candidate");
            Check(journal.Matches(workspace.Read()),"workflow finishes with aligned authoritative document and journal");
        }
        private static void CancelledFinalRelease()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            long revision=journal.Revision;
            int publications=workspace.Publications;
            var drag=Drag(workspace.Read());
            Move(drag,.12,.06);
            Check(!drag.Propose(Frame(),-1,200),"cancel workflow ends with outside pointer");
            drag.Cancel();
            Check(journal.Revision==revision,"cancel workflow creates no history revision");
            Check(workspace.Publications==publications,"cancel workflow invokes no publisher");
            Check(journal.RedoCount==1,"cancel workflow preserves preexisting assembly redo branch");
            Same(workspace.Current,source,"cancel workflow retains exact authoritative original");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"cancel workflow does not replace original redo destination");
        }
        private static void NewGestureAfterUndo()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var drag=Drag(workspace.Read());
            Move(drag,-.10,-.08);
            var plan=drag.Prepare(workspace.Read());
            journal.Apply(plan.Label,workspace.Read(),p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==1&&journal.RedoCount==0,"new completed gesture replaces redo branch only on acceptance");
            Near(Board(workspace.Current).Placement.X,-.1,"new completed gesture retains own signed world destination");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"new branch Undo returns exact original assembly");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,-.1,"new branch Redo does not resurrect discarded positive move");
        }
        private static void RefusedNewerWorkspace()
        {
            var source=WithRoute(Legacy());
            var drag=Drag(source);
            Move(drag);
            source.Title="newer authoring edit";
            string newer=source.ToJson();
            Bad(()=>drag.Prepare(source),"workflow refuses newer workspace at final release");
            Check(source.ToJson()==newer,"workflow never repairs or overwrites newer document");
            Check(drag.State==BoardDragState.Refused,"workflow records terminal stale-source refusal");
            Closed(()=>Move(drag),"workflow cannot reuse old gesture after stale-source refusal");
            Near(Board(drag.OriginalDocument()).Placement.X,0,"workflow retains original restoration document for inspection");
        }
    }
}
