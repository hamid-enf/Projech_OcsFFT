using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;
using static Enf.OcsFFT.Core.WireControlDragTests;

namespace Enf.OcsFFT.Core
{
    internal static class WireControlDragLifecycleTests
    {
        public static void Run()
        {
            Prepared();
            Cancelled();
            Refused();
            OneHistoryEntry();
            CancellationPreservesRedo();
        }
        private static void Prepared()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            drag.Prepare(source);
            Closed(()=>Move(drag),"prepared control gesture cannot accept later pointer sample");
            Closed(()=>drag.Prepare(source),"prepared control gesture cannot release twice");
            Closed(()=>drag.Preview(),"prepared control gesture cannot produce new preview");
            Closed(()=>drag.Cancel(),"prepared control gesture cannot hide completed release as cancel");
            Check(drag.State==WireControlDragState.Prepared,"prepared control state remains stable after invalid lifecycle requests");
        }
        private static void Cancelled()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            drag.Cancel();
            drag.Cancel();
            Check(drag.State==WireControlDragState.Cancelled&&!drag.CanPrepare,"control cancellation idempotently closes release permission");
            Closed(()=>Move(drag),"cancelled control drag cannot restart");
            Closed(()=>drag.Prepare(source),"cancelled control drag cannot publish old preview");
            Closed(()=>drag.Preview(),"cancelled control drag cannot render new preview");
            Same(drag.OriginalDocument(),source,"cancelled control drag retains original document for restoration");
        }
        private static void Refused()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag);
            source.Title="newer";
            Bad(()=>drag.Prepare(source),"stale control gesture refuses publication");
            Closed(()=>Move(drag),"refused control gesture cannot restart after refusal");
            Closed(()=>drag.Cancel(),"refused control gesture cannot replace refusal evidence with cancellation");
            Closed(()=>drag.Prepare(drag.OriginalDocument()),"restoring old document cannot authorize already-refused control gesture");
        }
        private static void OneHistoryEntry()
        {
            var source=Source();
            var drag=Drag(source);
            Move(drag,.03,.02);
            Move(drag,.06,.04);
            Move(drag,.09,.06);
            var plan=drag.Prepare(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Publications==1&&journal.UndoCount==1,"many control pointer samples publish one complete route operation");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"one Undo restores complete original route after many control samples");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,plan.After(),"control Redo replays exact final frozen point, not pointer mapping");
        }
        private static void CancellationPreservesRedo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            long revision=journal.Revision;
            int publications=workspace.Publications;
            var drag=Drag(workspace.Read());
            Move(drag);
            drag.Cancel();
            Check(journal.RedoCount==1&&journal.Revision==revision,"cancelled control preview preserves existing document redo and revision");
            Check(workspace.Publications==publications,"cancelled control preview invokes no document publisher");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==3,"original append Redo remains available after cancelled control drag");
        }
    }
}
