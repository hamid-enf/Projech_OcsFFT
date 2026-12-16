using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentDragWorkflowTests
    {
        public static void Run()
        {
            CancelledFinalRelease();
            var source=Source();
            var saved=ProjectPhysicalEdits.Copy(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var drag=Drag(source);
            Check(!drag.Propose(Frame(),401,301),"workflow begins with harmless pointer jitter");
            Check(!drag.HasMotion,"workflow jitter does not become a document edit");
            Check(MoveClear(drag,source),"workflow accepts first clear preview");
            Check(!Move(drag,source,.125,.132),"workflow rejects body collision");
            Check(!drag.CanPrepare,"workflow collision cannot silently release prior preview");
            Check(Move(drag,source,-.145,.45),"workflow can move away from collision");
            Check(!drag.Propose(Frame(),801,200),"workflow classifies outside captured pointer");
            Check(!drag.CanPrepare,"workflow outside pointer blocks publication");
            Check(Move(drag,source,-.145,.42),"workflow can reenter viewport");
            Check(!drag.Propose(Frame(elevation:1.1),400,200),"workflow rejects changed camera frame");
            Check(!drag.CanPrepare,"workflow changed camera blocks release");
            Check(Move(drag,source,-.145,.46),"workflow resamples explicitly after original camera restored");
            var plan=drag.Prepare(workspace.Read());
            Check(drag.State==BenchInstrumentDragState.Prepared,"workflow freezes final valid release once");
            Near(plan.After().InstrumentLayout.Y(Scope),.46,"workflow publishes newest accepted pose, not any earlier preview");
            Same(workspace.Current,saved,"workflow preparation remains completely unpublished");
            journal.Apply(plan.Label,workspace.Read(),p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Publications==1,"workflow emits one publication for many pointer samples");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"workflow emits one document-history entry");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.46,"workflow authoritative readback has final release pose");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,saved,"workflow Undo restores complete original source");
            var cancelled=Drag(workspace.Read());
            Check(MoveClear(cancelled,workspace.Read()),"workflow starts another preview from undone source");
            cancelled.Cancel();
            Check(journal.RedoCount==1,"workflow cancelled second preview keeps first move redo");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.46,"workflow Redo restores original accepted release, not cancelled second preview");
            Check(journal.Matches(workspace.Read()),"workflow finishes with journal and authoritative document aligned");
            Check(workspace.Current.State!=null,"workflow never drops saved runtime state for body presentation edits");
            Check(workspace.Current.State.TryGet(new StateVariableId("saved.capacitor.voltage"),out var value)&&value==.75,"workflow keeps original saved state value through preview, Undo and Redo");
        }
        private static void CancelledFinalRelease()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            int publications=workspace.Publications;
            long revision=journal.Revision;
            var drag=Drag(workspace.Read());
            Check(MoveClear(drag,workspace.Read()),"cancel-release workflow has valid intermediate preview");
            Check(!drag.Propose(Frame(),-1,200),"cancel-release workflow ends outside viewport");
            Check(!drag.CanPrepare,"cancel-release workflow cannot publish old intermediate preview");
            drag.Cancel();
            Check(drag.State==BenchInstrumentDragState.Cancelled,"invalid final release explicitly cancels gesture");
            Check(workspace.Publications==publications,"cancel-release workflow invokes no publication callback");
            Check(journal.Revision==revision,"cancel-release workflow does not advance document revision");
            Check(journal.UndoCount==0&&journal.RedoCount==1,"cancel-release workflow preserves preexisting redo branch");
            Same(workspace.Current,source,"cancel-release workflow keeps exact pregesture authoritative document");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"cancel-release workflow preserves original redo destination");
            Check(journal.Matches(workspace.Read()),"cancel-release workflow finishes with aligned document history");
        }
    }
}
