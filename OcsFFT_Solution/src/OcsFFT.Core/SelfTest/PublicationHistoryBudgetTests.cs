using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationHistoryBudgetTests
    {
        public static void Run()
        {
            DocumentLimitConstant();
            EntryLimitExact();
            PrunedUndoBoundary();
            PrunedRedoEndpoint();
            NoOpAtCapacity();
            RejectionAtCapacity();
            AcceptedBranchAfterPrune();
            ResetReleasesSnapshots();
            OneEntryAccounting();
            UndoPreservesStorage();
            RedoPreservesStorage();
            NewBranchReleasesSuffix();
            CharacterBudgetPrunes();
            OversizedOriginal();
            OversizedCandidate();
            OversizedEditPreservesRedo();
            InvalidResetPreservesCurrent();
            ReviewDoesNotAllocateRetainedHistory();
            NoOpHasNoRetainedEntry();
        }
        private static void Fill(ProjectPublicationJournal journal,Workspace workspace,int count=50)
        {
            for(int index=0;index<count;index++)
                Apply(journal,workspace,"step "+index,.0005).RequireAccepted();
        }
        private static void DocumentLimitConstant()
        {
            Check(ProjectPublicationPlan.MaximumDocumentCharacters==4194304,"publication snapshot limit remains explicit four megacharacters");
            Check(ProjectPublicationJournal.MaximumRetainedCharacters==8388608,"history limit counts retained characters, not an unmeasured working-set promise");
            Check(ProjectPublicationJournal.MaximumEntries==48,"accepted timeline entry bound explicit");
        }
        private static void EntryLimitExact()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            Check(journal.UndoCount==48&&journal.RedoCount==0,"small-document history prunes oldest entries at exact count limit");
            Check(journal.Revision==50,"pruning does not reuse accepted publication revision numbers");
            Check(journal.UndoLabel=="step 49","most recent accepted entry survives oldest-prefix pruning");
        }
        private static void PrunedUndoBoundary()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            for(int index=0;index<48;index++) journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.Placements.TryGet(Owner,out var pose),"oldest retained undo has complete placement");
            Near(pose.X,.201,"undo stops at document after evicted first two increments, not fictional original baseline");
            Check(!journal.CanUndo&&journal.RedoCount==48,"cannot replay beyond retained undo boundary");
            Invalid(()=>journal.Undo(workspace.Read,workspace.Publish),"evicted undo history unavailable explicitly");
        }
        private static void PrunedRedoEndpoint()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            var endpoint=workspace.Read();
            for(int index=0;index<48;index++) journal.Undo(workspace.Read,workspace.Publish);
            for(int index=0;index<48;index++) journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,endpoint,"redo across entire retained suffix restores exact latest accepted document");
            Check(!journal.CanRedo&&journal.UndoCount==48,"retained redo suffix consumed exactly");
        }
        private static void NoOpAtCapacity()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            long retained=journal.RetainedCharacters;
            long revision=journal.Revision;
            var receipt=journal.Apply("no-op at capacity",workspace.Current,p=>p,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.NoChange,"capacity no-op");
            Check(journal.UndoCount==48&&journal.RetainedCharacters==retained,"no-op does not evict a valid oldest history entry");
            Check(journal.Revision==revision,"no-op does not advance accepted generation");
        }
        private static void RejectionAtCapacity()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            long retained=journal.RetainedCharacters;
            var receipt=journal.Apply("refused at capacity",workspace.Current,p=>Moved(p,.0005),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("preflight refused"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"capacity refusal");
            Check(journal.UndoCount==48&&journal.RetainedCharacters==retained,"failed speculative history trim cannot evict accepted entries");
        }
        private static void AcceptedBranchAfterPrune()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish);
            Apply(journal,workspace,"new branch",-.0005);
            Check(journal.UndoCount==47&&journal.RedoCount==0,"accepted branch retains only current prefix plus new edit");
            Check(journal.UndoLabel=="new branch","accepted branch becomes next undo");
            Check(journal.Revision==53,"branch revision follows all prior accepted undo publications");
        }
        private static void ResetReleasesSnapshots()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace);
            var current=workspace.Read();
            journal.Reset(current);
            Check(journal.RetainedCharacters==0&&journal.UndoCount==0&&journal.RedoCount==0,"explicit reset releases all retained before/after history records");
            Equal(journal.Snapshot(),current,"reset preserves current authoritative document, not initial fixture");
        }
        private static void OneEntryAccounting()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var before=workspace.Read();
            Apply(journal,workspace);
            long expected=(long)ProjectPublicationPlan.Encode(before).Length+ProjectPublicationPlan.Encode(workspace.Current).Length;
            Check(journal.RetainedCharacters==expected,"one entry accounts exact canonical before plus after characters");
        }
        private static void UndoPreservesStorage()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            long retained=journal.RetainedCharacters;
            journal.Undo(workspace.Read,workspace.Publish);
            Check(journal.RetainedCharacters==retained,"undo moves cursor; redo target snapshots remain owned");
        }
        private static void RedoPreservesStorage()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            long retained=journal.RetainedCharacters;
            journal.Redo(workspace.Read,workspace.Publish);
            Check(journal.RetainedCharacters==retained,"redo moves cursor without duplicating retained snapshots");
        }
        private static void NewBranchReleasesSuffix()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Fill(journal,workspace,5);
            journal.Undo(workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish);
            long retained=journal.RetainedCharacters;
            Apply(journal,workspace,"short branch",.0005);
            Check(journal.UndoCount==3&&journal.RedoCount==0,"three abandoned entries replaced with one accepted branch");
            Check(journal.RetainedCharacters<retained,"abandoned suffix storage released only after successful branch publication");
        }
        private static void CharacterBudgetPrunes()
        {
            var source=Project(Primitive());
            source.Title=new string('x',180000);
            var workspace=new Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Fill(journal,workspace,25);
            Check(journal.UndoCount<25&&journal.UndoCount>0,"large bounded documents trigger character pruning before entry-count limit");
            Check(journal.RetainedCharacters<=ProjectPublicationJournal.MaximumRetainedCharacters,"retained character budget never exceeded");
            Check(journal.Revision==25&&journal.Matches(workspace.Current),"storage pruning preserves latest accepted authoritative state");
        }
        private static LabProject Oversized()
        {
            var source=Project(Primitive());
            source.Title=new string('x',ProjectPublicationPlan.MaximumDocumentCharacters+1);
            return source;
        }
        private static void OversizedOriginal()
        {
            var source=Project(Primitive());
            Reject(()=>new ProjectPublicationPlan("oversized original",Oversized(),source),"oversized before snapshot refused");
        }
        private static void OversizedCandidate()
        {
            var source=Project(Primitive());
            Reject(()=>new ProjectPublicationPlan("oversized target",source,Oversized()),"oversized candidate snapshot refused before publisher");
        }
        private static void OversizedEditPreservesRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            long retained=journal.RetainedCharacters;
            int calls=workspace.Publications;
            Reject(()=>journal.Apply("oversized branch",workspace.Current,p=>Oversized(),workspace.Read,workspace.Publish),"oversized staged edit refused");
            Check(journal.RedoCount==1&&journal.RetainedCharacters==retained,"oversized edit cannot discard accepted redo records");
            Check(workspace.Publications==calls,"oversized candidate never reaches external publisher");
        }
        private static void InvalidResetPreservesCurrent()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            long revision=journal.Revision;
            Reject(()=>journal.Reset(Oversized()),"oversized authoritative reset refused");
            Check(journal.Revision==revision&&journal.UndoCount==1,"failed reset preserves prior accepted timeline");
            Check(journal.Matches(workspace.Current),"failed reset leaves accepted current document intact");
        }
        private static void ReviewDoesNotAllocateRetainedHistory()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            long retained=journal.RetainedCharacters;
            journal.ReviewUndo().InspectChanges().SectionCsv();
            Check(journal.RetainedCharacters==retained&&journal.UndoCount==1,"review/export does not add journal-owned history records");
        }
        private static void NoOpHasNoRetainedEntry()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("no-op",workspace.Current,p=>p,workspace.Read,workspace.Publish);
            Check(journal.RetainedCharacters==0&&journal.UndoCount==0,"initial no-op owns no accepted undo entry");
            Check(journal.LastReceipt.Outcome==ProjectPublicationOutcome.NoChange,"no-op receipt remains visible without fabricated history record");
        }
    }
}
