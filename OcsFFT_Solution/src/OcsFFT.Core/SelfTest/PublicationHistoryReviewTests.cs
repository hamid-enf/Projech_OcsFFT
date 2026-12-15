using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationHistoryReviewTests
    {
        public static void Run()
        {
            EmptyUndo();
            EmptyRedo();
            UndoEndpoints();
            RedoEndpoints();
            ReviewNoPublication();
            ReviewNoRevision();
            ReviewNoCursorChange();
            DetachedReviewSnapshots();
            ReviewAfterBranch();
            ReviewAfterNoOp();
            ReviewAfterFailedBranch();
            LongReverseLabel();
            ReviewPoisonedJournal();
            ReviewInsideEdit();
            ReviewInsidePublisher();
            ResetEndsReviewTimeline();
            ReviewedPlanMatchesReplay();
            ReviewNativeChanges();
        }
        private static void EmptyUndo()
        {
            var journal=new ProjectPublicationJournal(Project(Primitive()));
            Invalid(()=>journal.ReviewUndo(),"empty history cannot invent undo plan");
        }
        private static void EmptyRedo()
        {
            var journal=new ProjectPublicationJournal(Project(Primitive()));
            Invalid(()=>journal.ReviewRedo(),"empty history cannot invent redo plan");
        }
        private static void UndoEndpoints()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            Apply(journal,workspace,"move once");
            var review=journal.ReviewUndo();
            Check(review.MatchesBefore(workspace.Current),"reviewed undo expects exact current accepted document");
            Equal(review.After(),original,"reviewed undo target exact original document");
            Check(review.Label=="Undo move once","reviewed undo label explicitly reverse operation");
        }
        private static void RedoEndpoints()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            Apply(journal,workspace,"move once");
            var target=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish);
            var review=journal.ReviewRedo();
            Check(review.MatchesBefore(workspace.Current),"reviewed redo expects current undone document");
            Equal(review.After(),target,"reviewed redo target exact prior accepted result");
            Check(review.Label=="move once","redo keeps original edit identity");
        }
        private static void ReviewNoPublication()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            int calls=workspace.Publications;
            journal.ReviewUndo().InspectChanges().Describe();
            Check(workspace.Publications==calls,"undo review never invokes external publisher");
        }
        private static void ReviewNoRevision()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            long revision=journal.Revision;
            journal.ReviewUndo();
            journal.ReviewUndo();
            Check(journal.Revision==revision,"repeated review does not create accepted revisions");
        }
        private static void ReviewNoCursorChange()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            journal.ReviewRedo();
            Check(journal.UndoCount==0&&journal.RedoCount==1,"redo inspection preserves replay cursor");
            Check(journal.LastReceipt.Accepted,"inspection does not replace actual last publication receipt");
        }
        private static void DetachedReviewSnapshots()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var review=journal.ReviewUndo();
            var target=review.After();
            target.Graph.Component(Owner).Reference="changed review copy";
            Check(journal.ReviewUndo().After().Graph.Component(Owner).Reference!="changed review copy","review getter cannot mutate retained undo target");
        }
        private static void ReviewAfterBranch()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace,"first");
            Apply(journal,workspace,"abandoned");
            journal.Undo(workspace.Read,workspace.Publish);
            Apply(journal,workspace,"branch",-.01);
            Check(journal.ReviewUndo().Label=="Undo branch","review follows accepted branch not abandoned redo");
            Invalid(()=>journal.ReviewRedo(),"branch no longer exposes stale redo plan");
        }
        private static void ReviewAfterNoOp()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace,"kept");
            journal.Undo(workspace.Read,workspace.Publish);
            var fingerprint=journal.ReviewRedo().AfterFingerprint;
            journal.Apply("no-op",workspace.Read(),p=>p,workspace.Read,workspace.Publish);
            Check(journal.ReviewRedo().AfterFingerprint==fingerprint,"no-op does not replace reviewed redo target");
        }
        private static void ReviewAfterFailedBranch()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace,"kept");
            journal.Undo(workspace.Read,workspace.Publish);
            var fingerprint=journal.ReviewRedo().AfterFingerprint;
            journal.Apply("refused",workspace.Read(),p=>Moved(p),workspace.Read,workspace.Publish,
                p=>throw new InvalidOperationException("preflight"));
            Check(journal.ReviewRedo().AfterFingerprint==fingerprint,"failed branch leaves exact reviewed redo target intact");
        }
        private static void LongReverseLabel()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace,new string('a',300));
            Check(journal.ReviewUndo().Label.Length==300,"reverse review label bounded independently of retained original label");
            Check(journal.UndoLabel.Length==300,"bounded reverse label does not truncate retained history label");
        }
        private static void ReviewPoisonedJournal()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("double failure");
            journal.Undo(workspace.Read,workspace.Publish);
            Invalid(()=>journal.ReviewUndo(),"unknown workspace recovery cannot offer undo review as actionable plan");
            Invalid(()=>journal.ReviewRedo(),"unknown workspace recovery cannot offer redo review");
        }
        private static void ReviewInsideEdit()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Apply("next",workspace.Read(),p=>
            {
                Invalid(()=>journal.ReviewUndo(),"edit cannot obtain concurrent replay plan");
                return Moved(p);
            },workspace.Read,workspace.Publish).RequireAccepted();
        }
        private static void ReviewInsidePublisher()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>journal.ReviewUndo(),"publisher callback cannot inspect actionable history while cursor unacknowledged");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Apply(journal,workspace).RequireAccepted();
            Check(journal.UndoCount==2,"handled recursive review refusal does not duplicate accepted edits");
        }
        private static void ResetEndsReviewTimeline()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Reset(workspace.Read());
            Invalid(()=>journal.ReviewUndo(),"explicit new baseline ends prior undo review timeline");
            Invalid(()=>journal.ReviewRedo(),"explicit new baseline ends prior redo timeline");
        }
        private static void ReviewedPlanMatchesReplay()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var reviewed=journal.ReviewUndo();
            journal.Undo(workspace.Read,workspace.Publish);
            Check(reviewed.MatchesAfter(workspace.Current),"actual accepted undo matches pre-inspected frozen target");
        }
        private static void ReviewNativeChanges()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Seat(journal,workspace);
            var changes=journal.ReviewUndo().InspectChanges();
            changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats"});
            Check(!changes.OnlyPlacementRecordsChanged,"native insertion undo review exposes contact and terminal-net changes, not just body movement");
        }
    }
}
