using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationJournalTests
    {
        public static void Run()
        {
            Initial();
            Apply();
            Undo();
            Redo();
            BranchDropsRedo();
            NoOpPreservesRedo();
            FailedApplyPreservesRedo();
            FailedUndoPreservesCursor();
            FailedRedoPreservesCursor();
            RecoveryFailurePoisons();
            ResetAfterFailure();
            ResetDiscardsHistory();
            StaleSource();
            DetachedSnapshot();
            LongLabelUndo();
            EmptyReplay();
            HistoryCapacity();
            Reentry();
            EditException();
        }
        private static void Initial()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Check(journal.Revision==0&&journal.UndoCount==0&&journal.RedoCount==0,"fresh journal counters");
            Check(!journal.CanUndo&&!journal.CanRedo&&!journal.RequiresReset,"fresh journal idle and healthy");
            Check(journal.UndoLabel==""&&journal.RedoLabel=="","fresh journal empty labels");
            Check(journal.LastReceipt==null&&journal.RetainedCharacters==0,"fresh journal no fabricated publication receipt");
            Equal(journal.Snapshot(),workspace.Current,"fresh journal owns original authoritative document");
        }
        private static void Apply()
        {
            var workspace=new Workspace();
            var before=workspace.Read();
            var journal=new ProjectPublicationJournal(before);
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.Applied,"journal apply");
            Check(journal.Revision==1&&journal.UndoCount==1&&journal.RedoCount==0,"accepted publication advances history once");
            Check(journal.UndoLabel=="move"&&journal.CanUndo,"accepted operation named in undo");
            Equal(journal.Snapshot(),workspace.Current,"journal matches published authoritative result");
            Check(!journal.Matches(before),"journal no longer claims old document current");
        }
        private static void Undo()
        {
            var workspace=new Workspace();
            var before=workspace.Read();
            var journal=new ProjectPublicationJournal(before);
            PublicationFixture.Apply(journal,workspace);
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.Applied,"journal undo");
            Equal(workspace.Current,before,"undo republishes full original document");
            Check(journal.Revision==2&&journal.UndoCount==0&&journal.RedoCount==1,"undo cursor moves only after readback acceptance");
            Check(journal.RedoLabel=="move"&&journal.CanRedo,"undo exposes original operation for redo");
        }
        private static void Redo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            var after=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish);
            Is(journal.Redo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.Applied,"journal redo");
            Equal(workspace.Current,after,"redo republishes full accepted target");
            Check(journal.Revision==3&&journal.UndoCount==1&&journal.RedoCount==0,"redo accepted revision and cursor");
        }
        private static void BranchDropsRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace,"first");
            PublicationFixture.Apply(journal,workspace,"second");
            journal.Undo(workspace.Read,workspace.Publish);
            PublicationFixture.Apply(journal,workspace,"branch",-.02);
            Check(journal.UndoCount==2&&journal.RedoCount==0,"new accepted branch drops abandoned redo suffix");
            Check(journal.UndoLabel=="branch","new accepted branch label");
            Check(journal.Matches(workspace.Current),"branch history matches authoritative document");
        }
        private static void NoOpPreservesRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            long revision=journal.Revision;
            int calls=workspace.Publications;
            var receipt=journal.Apply("no-op",workspace.Read(),p=>p,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.NoChange,"journal no-op");
            Check(journal.Revision==revision&&journal.RedoCount==1,"no-op does not erase valid redo or increment revision");
            Check(workspace.Publications==calls,"no-op does not invalidate runtime through external callback");
        }
        private static void FailedApplyPreservesRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            long revision=journal.Revision;
            var receipt=journal.Apply("failed branch",workspace.Read(),p=>Moved(p),workspace.Read,workspace.Publish,
                p=>throw new InvalidOperationException("preflight"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"failed new branch");
            Check(journal.RedoCount==1&&journal.UndoCount==0,"failed branch retains old redo timeline");
            Check(journal.Revision==revision&&!journal.RequiresReset,"unchanged authoritative document leaves journal healthy");
        }
        private static void FailedUndoPreservesCursor()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            var receipt=journal.Undo(workspace.Read,workspace.Publish,p=>throw new InvalidOperationException("undo preflight"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"failed undo");
            Check(journal.UndoCount==1&&journal.RedoCount==0&&journal.Revision==1,"failed undo leaves accepted timeline unchanged");
            Check(journal.Matches(workspace.Current),"failed undo leaves journal and workspace aligned");
        }
        private static void FailedRedoPreservesCursor()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            var receipt=journal.Redo(workspace.Read,workspace.Publish,p=>throw new InvalidOperationException("redo preflight"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"failed redo");
            Check(journal.UndoCount==0&&journal.RedoCount==1&&journal.Revision==2,"failed redo leaves accepted timeline unchanged");
        }
        private static void RecoveryFailurePoisons()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("publication unavailable");
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.RecoveryFailed,"journal double failure");
            Check(journal.RequiresReset&&!journal.CanUndo&&!journal.CanRedo,"unverified recovery disables history replay");
            Invalid(()=>PublicationFixture.Apply(journal,workspace),"poisoned journal cannot publish another edit");
            Invalid(()=>journal.Undo(workspace.Read,workspace.Publish),"poisoned journal cannot undo against unknown state");
        }
        private static void ResetAfterFailure()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("unavailable");
            PublicationFixture.Apply(journal,workspace);
            workspace.OnPublish=null;
            journal.Reset(workspace.Read());
            Check(!journal.RequiresReset&&journal.LastReceipt==null,"explicit authoritative reset clears poisoned state and old receipt");
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.Applied,"new timeline after reset");
        }
        private static void ResetDiscardsHistory()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Reset(workspace.Read());
            Check(journal.UndoCount==0&&journal.RedoCount==0&&journal.RetainedCharacters==0,"explicit reset releases old document timeline");
            Check(journal.Revision==2,"reset advances revision, never reuses initial generation");
            Check(journal.Matches(workspace.Current),"reset journal matches chosen authoritative document");
        }
        private static void StaleSource()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.Current=Moved(workspace.Current,.02);
            Reject(()=>PublicationFixture.Apply(journal,workspace),"journal rejects replaced external document until explicit reset");
            Check(workspace.Publications==0&&journal.Revision==0,"stale journal does not overwrite newer workspace");
        }
        private static void DetachedSnapshot()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var copy=journal.Snapshot();
            copy.Graph.Component(Owner).Reference="mutated outside";
            Check(journal.Matches(workspace.Current),"returned journal snapshot cannot alter private current document");
        }
        private static void LongLabelUndo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace,new string('x',300));
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.Applied,"maximum-length label undo");
            Check(journal.RedoLabel.Length==300,"display truncation of reverse label does not alter retained original label");
        }
        private static void EmptyReplay()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Invalid(()=>journal.Undo(workspace.Read,workspace.Publish),"empty undo refused");
            Invalid(()=>journal.Redo(workspace.Read,workspace.Publish),"empty redo refused");
            Check(workspace.Publications==0&&journal.Revision==0,"empty replay performs no external mutation");
        }
        private static void HistoryCapacity()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            for(int index=0;index<50;index++)
                PublicationFixture.Apply(journal,workspace,"step "+index,index%2==0?.001:-.001);
            Check(journal.UndoCount<=48&&journal.UndoCount>0,"accepted timeline obeys bounded entry count");
            Check(journal.RetainedCharacters<=8388608,"accepted timeline obeys bounded document storage");
            Check(journal.Revision==50,"pruning old history does not reset accepted revision counter");
        }
        private static void Reentry()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var receipt=journal.Apply("move",workspace.Read(),p=>
            {
                Invalid(()=>journal.Reset(workspace.Current),"edit cannot reset own timeline");
                Invalid(()=>PublicationFixture.Apply(journal,workspace),"edit cannot recursively apply into own timeline");
                return Moved(p);
            },workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.Applied,"outer journal edit remains valid after handled recursive refusal");
        }
        private static void EditException()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Reject(()=>journal.Apply("bad edit",workspace.Read(),p=>throw new ArgumentException("edit refused"),workspace.Read,workspace.Publish),"edit exception propagates without publication");
            Check(workspace.Publications==0&&journal.Revision==0,"throwing edit cannot create accepted history");
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.Applied,"busy guard released after edit exception");
        }
    }
}
