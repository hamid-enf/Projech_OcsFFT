using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardPublicationTests
    {
        public static void Run()
        {
            PreviewDoesNotPublish();
            OneWholeAssemblyEntry();
            UndoAndRedo();
            NoOpKeepsRedo();
            CancelKeepsRedo();
            NewDestinationBranches();
            RotationHistory();
            UnpublishedPlanIsPrivate();
            StaleJournal();
        }
        private static void PreviewDoesNotPublish()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var drag=Drag(source);
            Move(drag);
            var plan=drag.Prepare(source);
            Check(plan.ChangesDocument,"prepared board drag contains real document change");
            Check(workspace.Publications==0,"board preview and preparation never invoke external publisher");
            Check(journal.UndoCount==0&&journal.Revision==0,"board preview and preparation create no history");
            Same(workspace.Current,source,"unpublished board plan is not live document");
            Check(!plan.MatchesAfter(workspace.Current),"unpublished board candidate differs from authoritative source");
        }
        private static void OneWholeAssemblyEntry()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.Applied,"whole assembly publication verified");
            Check(receipt.Accepted&&receipt.PublicationAttempted,"receipt records actual verified adoption");
            Check(!receipt.RecoveryAttempted,"successful board publication needs no rollback");
            Check(workspace.Publications==1,"all bodies and route anchors publish in one document callback");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"many-body board drag adds one Undo entry");
            Check(journal.Revision==1,"one board gesture advances document revision once");
            Check(journal.UndoLabel=="Board assembly transform","board history retains meaningful command label");
            Check(journal.Matches(workspace.Read()),"journal agrees with adopted board assembly");
            Contacts(source,workspace.Current);
        }
        private static void UndoAndRedo()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var accepted=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo restores exact board, children and world route anchors");
            Check(journal.UndoCount==0&&journal.RedoCount==1,"Undo exposes exactly one assembly redo");
            Check(journal.RedoLabel=="Board assembly transform","Redo keeps board command label");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,accepted,"Redo restores frozen complete assembly candidate");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"Redo consumes single assembly redo");
            Check(journal.Revision==3,"apply/Undo/Redo advance revision independently");
        }
        private static void NoOpKeepsRedo()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            int publications=workspace.Publications;
            long revision=journal.Revision;
            var receipt=Apply(journal,workspace,0,0,2*Math.PI);
            Check(receipt.Outcome==ProjectPublicationOutcome.NoChange,"whole board turn is journal no-op");
            Check(journal.Revision==revision,"whole-turn no-op does not advance revision");
            Check(workspace.Publications==publications,"whole-turn no-op does not rebuild adopted document");
            Check(journal.RedoCount==1,"whole-turn no-op preserves earlier redo branch");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"earlier redo remains executable after whole turn");
        }
        private static void CancelKeepsRedo()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var source=workspace.Read();
            var drag=Drag(source);
            Move(drag,.12,.06);
            drag.Cancel();
            Check(journal.RedoCount==1,"cancelled preview does not replace undone assembly history");
            Check(journal.Revision==2,"cancelled preview does not advance journal revision");
            Same(workspace.Current,source,"cancelled preview changes no authoritative document");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"redo uses original accepted destination, not cancelled preview");
        }
        private static void NewDestinationBranches()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Apply(journal,workspace,.12,.06).RequireAccepted();
            Check(journal.UndoCount==1&&!journal.CanRedo,"new accepted board destination replaces redo branch");
            Near(Board(workspace.Current).Placement.X,.12,"new branch adopts its own world destination");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo new branch restores exact original assembly");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.12,"Redo uses new branch, not discarded destination");
        }
        private static void RotationHistory()
        {
            var source=Retained();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var moved=workspace.Read();
            Apply(journal,workspace,0,0,Math.PI/2).RequireAccepted();
            Check(journal.UndoCount==2,"translation and rotation are distinct reversible board operations");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,moved,"Undo turn preserves earlier board translation and carrier seating");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores original retained assembly");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.RotationRadians,Math.PI/2,"two Redo operations restore board heading");
            Contacts(source,workspace.Current);
        }
        private static void UnpublishedPlanIsPrivate()
        {
            var source=Native();
            var draft=Draft(source);
            var publication=draft.Publication();
            var before=publication.Before();
            before.Title="mutated Undo export";
            var after=publication.After();
            after.Title="mutated Redo export";
            Check(publication.Before().Title!="mutated Undo export","board publication protects Undo endpoint alias");
            Check(publication.After().Title!="mutated Redo export","board publication protects Redo endpoint alias");
            Check(publication.MatchesBefore(source),"publication still binds complete authoritative original");
            Check(publication.MatchesAfter(draft.Candidate()),"publication still binds complete frozen candidate");
        }
        private static void StaleJournal()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            var stale=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Bad(()=>journal.Apply("stale board transform",stale,p=>Draft(p,.12,.06).Candidate(),workspace.Read,workspace.Publish),"journal rejects old authoritative board source");
            Check(journal.UndoCount==1,"stale board publication does not replace accepted history");
            Near(Board(workspace.Current).Placement.X,.1,"stale publication leaves accepted board destination intact");
        }
    }
}
