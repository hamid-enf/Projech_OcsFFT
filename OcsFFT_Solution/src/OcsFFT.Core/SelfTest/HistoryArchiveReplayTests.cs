using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryArchiveReplayTests
    {
        public static void Run()
        {
            RestoreNoPublication();
            RestoreNoReceipt();
            RestoreCursor();
            RestoreRevision();
            RestoreUndo();
            RestoreRedo();
            RestoreAllUndo();
            RestoreAllRedo();
            RestoreBranch();
            RestoreNoOp();
            RestoreFailedBranch();
            RestoreFailedUndo();
            RestoreFailedRedo();
            RestoreFailedRecovery();
            RestoreStaleAuthority();
            RestoreNullArchive();
            RestoreNullAuthority();
            ExportStaleAuthority();
            ExportPoisonedHistory();
            ExportInsideEdit();
            ExportInsidePublish();
            ExportInsidePreflight();
            ExportAfterReset();
            ExportAfterFailedReset();
            ExportDoesNotAcknowledge();
            IndependentRestores();
            OldArchiveNotUpdated();
            ExportAtZeroCursor();
            PrunedArchive();
            EmptyRestoredJournal();
            NativeArchiveReplay();
            RuntimeStateDataNotRuntimeAcceptance();
        }
        private static ProjectPublicationJournal Restore(ProjectHistoryArchive archive,Workspace workspace)
        {
            return ProjectPublicationJournal.FromArchive(ProjectHistoryArchive.FromJson(archive.ToJson()),workspace.Current);
        }
        private static void RestoreNoPublication()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            Restore(archive,workspace);
            Check(workspace.Publications==0&&workspace.Reads==0,"restoring timeline performs no external document read or publish callback");
        }
        private static void RestoreNoReceipt()
        {
            var archive=FilledArchive();
            var journal=ProjectPublicationJournal.FromArchive(archive,archive.Current());
            Check(journal.LastReceipt==null,"serialized plans never treated as new accepted publication receipts");
            Check(!journal.RequiresReset,"validated exact-matching import starts without false recovery poison");
        }
        private static void RestoreCursor()
        {
            var archive=FilledArchive(5,2);
            var journal=ProjectPublicationJournal.FromArchive(archive,archive.Current());
            Check(journal.UndoCount==3&&journal.RedoCount==2,"restore preserves both timeline sides at middle cursor");
            Check(journal.UndoLabel==archive.Entries[2].Label&&journal.RedoLabel==archive.Entries[3].Label,"restore preserves next action names");
        }
        private static void RestoreRevision()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            Check(journal.Revision==archive.Revision,"restore retains acknowledgement generation without increment");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.Revision==archive.Revision+1,"first actual replay increments retained generation exactly once");
        }
        private static void RestoreUndo()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            var expected=journal.ReviewUndo().After();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,expected,"restored undo publishes exact pre-reviewed document");
        }
        private static void RestoreRedo()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            var expected=journal.ReviewRedo().After();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,expected,"restored redo publishes exact pre-reviewed document");
        }
        private static void RestoreAllUndo()
        {
            var archive=FilledArchive(4,0);
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            while(journal.CanUndo) journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,archive.Entries[0].Before(),"restored history reaches oldest retained original exactly");
            Check(journal.RedoCount==4&&workspace.Publications==4,"undo each imported entry publishes once");
        }
        private static void RestoreAllRedo()
        {
            var archive=FilledArchive(4,4);
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            while(journal.CanRedo) journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,archive.Entries[3].After(),"restored redo reaches original latest accepted endpoint");
            Check(journal.UndoCount==4&&workspace.Publications==4,"redo each imported entry publishes once");
        }
        private static void RestoreBranch()
        {
            var archive=FilledArchive(5,3);
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            Apply(journal,workspace,"new imported branch",-.001).RequireAccepted();
            Check(journal.UndoCount==3&&journal.RedoCount==0,"accepted edit branches imported timeline normally");
            Check(archive.RedoCount==3,"branch does not mutate original immutable archive");
        }
        private static void RestoreNoOp()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            journal.Apply("unchanged",workspace.Current,p=>p,workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.RedoCount==archive.RedoCount&&journal.Revision==archive.Revision,"no-op preserves imported redo and accepted generation");
        }
        private static void RestoreFailedBranch()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            var receipt=journal.Apply("refused branch",workspace.Current,p=>Moved(p),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("scene refuses"));
            Check(!receipt.Accepted&&journal.RedoCount==archive.RedoCount,"failed branch cannot discard imported redo");
            SameArchive(journal.ExportArchive(workspace.Current),archive,"failed branch keeps exact archive state");
        }
        private static void RestoreFailedUndo()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            Is(journal.Undo(workspace.Read,workspace.Publish,p=>throw new ArgumentException("undo refuses")),
                ProjectPublicationOutcome.RefusedBeforePublication,"imported undo preflight refusal");
            SameArchive(journal.ExportArchive(workspace.Current),archive,"failed undo retains timeline");
        }
        private static void RestoreFailedRedo()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            Is(journal.Redo(workspace.Read,workspace.Publish,p=>throw new ArgumentException("redo refuses")),
                ProjectPublicationOutcome.RefusedBeforePublication,"imported redo preflight refusal");
            SameArchive(journal.ExportArchive(workspace.Current),archive,"failed redo retains timeline");
        }
        private static void RestoreFailedRecovery()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("all publishing failed");
            journal.Undo(workspace.Read,workspace.Publish);
            Check(journal.RequiresReset,"failed replay recovery poisons imported journal normally");
            Invalid(()=>journal.ExportArchive(workspace.Current),"poisoned imported journal cannot be exported as healthy history");
        }
        private static void RestoreStaleAuthority()
        {
            var archive=FilledArchive();
            var current=archive.Current();
            current.Title="different title";
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,current),"archive import cannot overwrite different authoritative document");
            Check(current.Title=="different title","refused archive import leaves caller authority unchanged");
        }
        private static void RestoreNullArchive()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPublicationJournal.FromArchive(null,Project(Primitive())),"null archive refused");
        }
        private static void RestoreNullAuthority()
        {
            var archive=FilledArchive();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPublicationJournal.FromArchive(archive,null),"null authority never replaced by archived current document");
        }
        private static void ExportStaleAuthority()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            workspace.Current.Title="newer user title";
            Reject(()=>journal.ExportArchive(workspace.Current),"export requires exact current authority rather than cached journal snapshot");
            Check(journal.UndoCount==1,"refused export does not erase accepted history");
        }
        private static void ExportPoisonedHistory()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("failure");
            Apply(journal,workspace);
            Invalid(()=>journal.ExportArchive(workspace.Current),"unverified recovery cannot be exported as healthy timeline");
        }
        private static void ExportInsideEdit()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("outer",workspace.Current,p=>
            {
                Invalid(()=>journal.ExportArchive(workspace.Current),"cannot export tentative history during edit callback");
                return Moved(p);
            },workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==1,"handled recursive export refusal preserves single outer accepted edit");
        }
        private static void ExportInsidePublish()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>journal.ExportArchive(p),"cannot export during unacknowledged publication");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Apply(journal,workspace).RequireAccepted();
        }
        private static void ExportInsidePreflight()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("outer",workspace.Current,p=>Moved(p),workspace.Read,workspace.Publish,p=>
                Invalid(()=>journal.ExportArchive(workspace.Current),"preflight cannot export timeline before acknowledgement")).RequireAccepted();
        }
        private static void ExportAfterReset()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Reset(workspace.Current);
            var archive=journal.ExportArchive(workspace.Current);
            Check(archive.Entries.Count==0&&archive.Revision==journal.Revision,"reset export has fresh baseline, retained generation and no old history");
        }
        private static void ExportAfterFailedReset()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var expected=journal.ExportArchive(workspace.Current);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>journal.Reset(null),"invalid baseline reset refused");
            SameArchive(journal.ExportArchive(workspace.Current),expected,"failed reset preserves exportable accepted history");
        }
        private static void ExportDoesNotAcknowledge()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var receipt=journal.LastReceipt;
            long revision=journal.Revision;
            int calls=workspace.Publications;
            journal.ExportArchive(workspace.Current).ToJson();
            Check(journal.LastReceipt==receipt&&journal.Revision==revision,"archive export does not mint receipts or accepted revisions");
            Check(workspace.Publications==calls,"archive export does not republish current document");
        }
        private static void IndependentRestores()
        {
            var archive=FilledArchive();
            var first=new Workspace(archive.Current());
            var second=new Workspace(archive.Current());
            var left=Restore(archive,first);
            var right=Restore(archive,second);
            left.Undo(first.Read,first.Publish);
            Check(right.UndoCount==archive.UndoCount&&right.Revision==archive.Revision,"independently restored cursors never alias");
            Check(right.Matches(second.Current),"independent restore retains its own authoritative match");
        }
        private static void OldArchiveNotUpdated()
        {
            var archive=FilledArchive();
            string text=archive.ToJson();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            Apply(journal,workspace,"new edit",.001);
            Check(archive.ToJson()==text,"new journal edits cannot mutate previously exported portable evidence");
        }
        private static void ExportAtZeroCursor()
        {
            var archive=FilledArchive(3,3);
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            SameArchive(journal.ExportArchive(workspace.Current),archive,"zero-cursor re-export");
        }
        private static void PrunedArchive()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            for(int index=0;index<51;index++) Apply(journal,workspace,"step "+index,.0001);
            var archive=journal.ExportArchive(workspace.Current);
            Check(archive.Entries.Count==48,"export keeps bounded retained suffix, not evicted entries");
            var restored=Restore(archive,workspace);
            while(restored.CanUndo) restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,archive.Entries[0].Before(),"imported pruned history stops at retained boundary, not original project");
        }
        private static void EmptyRestoredJournal()
        {
            var archive=EmptyArchive();
            var workspace=new Workspace(archive.Current());
            var journal=Restore(archive,workspace);
            Invalid(()=>journal.Undo(workspace.Read,workspace.Publish),"empty imported history has no undo");
            Apply(journal,workspace).RequireAccepted();
            Check(journal.UndoCount==1,"empty imported baseline accepts normal acknowledged edits");
        }
        private static void NativeArchiveReplay()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Seat(journal,workspace).RequireAccepted();
            var archive=journal.ExportArchive(workspace.Current);
            var restored=Restore(archive,workspace);
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.BreadboardSeats.Count==0,"portable native undo removes actual contacts");
            restored.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.BreadboardSeats.Count==2,"portable native redo restores actual contacts with exact readback");
        }
        private static void RuntimeStateDataNotRuntimeAcceptance()
        {
            var source=Project(Primitive());
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("saved.v"),.5);
            var journal=new ProjectPublicationJournal(source);
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(source).ToJson());
            Check(archive.Current().State!=null,"saved document state data survives archive format");
            Check(archive.Describe().Contains("runtime acceptance is restored"),"archive scope warns that runtime acceptance is not restored");
            Check(ProjectPublicationJournal.FromArchive(archive,source).LastReceipt==null,"saved state data does not fabricate live publication receipt");
        }
    }
}
