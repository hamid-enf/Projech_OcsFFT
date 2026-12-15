using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationAuthorityBoundaryTests
    {
        public static void Run()
        {
            InvalidLabelDoesNotInvokeEdit();
            NullLabelDoesNotInvokeEdit();
            PreflightCannotRewriteExpectedTarget();
            PreflightExternalMutationRefused();
            PreflightExternalMutationPoisonsJournal();
            FailedInitialReadbackDoesNotPublish();
            JournalReadbackFailureRequiresReset();
            PlanPublishedOutsideJournal();
            JournalRefusesExternalPlanOverwrite();
            MetadataChangeInvalidatesUndo();
            InstrumentLayoutChangeInvalidatesRedo();
            PreflightResetReentry();
            RecoveryReentry();
            WhitelistStopsAtBudget();
            InventoryRemainsIndependentOfAcceptance();
        }
        private static void InvalidLabelDoesNotInvokeEdit()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            bool invoked=false;
            Reject(()=>journal.Apply(new string('x',301),workspace.Current,p=>
            {
                invoked=true;
                return Moved(p);
            },workspace.Read,workspace.Publish),"oversized label refused before user edit callback");
            Check(!invoked&&workspace.Publications==0,"invalid command metadata cannot invoke edit or publication side effects");
        }
        private static void NullLabelDoesNotInvokeEdit()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            bool invoked=false;
            Reject(()=>journal.Apply(null,workspace.Current,p=> { invoked=true; return p; },workspace.Read,workspace.Publish),"null command label refused");
            Check(!invoked&&journal.Revision==0,"missing label cannot advance history or call edit");
        }
        private static void PreflightCannotRewriteExpectedTarget()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            string fingerprint=plan.AfterFingerprint;
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish,p=>
            {
                p.Title="changed preflight clone";
                p.Placements.Set(Owner,new Placement(-.2,-.2,.03,0));
            });
            Is(receipt,ProjectPublicationOutcome.Applied,"isolated preflight mutation");
            Check(plan.AfterFingerprint==fingerprint&&plan.MatchesAfter(workspace.Current),"preflight clone mutation cannot alter exact expected target");
        }
        private static void PreflightExternalMutationRefused()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish,
                p=>workspace.Current=Moved(workspace.Current,.02));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"external document changed during preflight");
            Check(workspace.Publications==0&&!receipt.RecoveryAttempted,"pre-publication conflict cannot overwrite external change with a blind rollback");
            Check(!plan.MatchesBefore(workspace.Current)&&!plan.MatchesAfter(workspace.Current),"external third document remains visible, not claimed recovered");
        }
        private static void PreflightExternalMutationPoisonsJournal()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var receipt=journal.Apply("move",workspace.Current,p=>Moved(p),workspace.Read,workspace.Publish,
                p=>workspace.Current=Moved(workspace.Current,.02));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"preflight mutation journal refusal");
            Check(journal.RequiresReset&&!journal.CanUndo&&!journal.CanRedo,"history detects authoritative drift even when publication was not attempted");
            Check(journal.Revision==0,"external preflight mutation not recorded as accepted journal edit");
        }
        private static void FailedInitialReadbackDoesNotPublish()
        {
            var workspace=new Workspace();
            var receipt=new ProjectDocumentPublisher().Publish(workspace.Plan(),()=>null,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"null authoritative readback");
            Check(workspace.Publications==0,"missing authority never replaced by prepared candidate");
        }
        private static void JournalReadbackFailureRequiresReset()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var receipt=journal.Apply("move",workspace.Current,p=>Moved(p),()=>throw new InvalidOperationException("unreadable authority"),workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"unreadable authoritative journal source");
            Check(journal.RequiresReset,"journal cannot certify alignment when post-refusal authority also unreadable");
        }
        private static void PlanPublishedOutsideJournal()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var inspected=journal.ReviewUndo();
            new ProjectDocumentPublisher().Publish(inspected,workspace.Read,workspace.Publish).RequireAccepted();
            Check(!journal.Matches(workspace.Current),"externally publishing an inspected plan does not secretly advance owning journal cursor");
            Check(journal.Revision==1&&journal.UndoCount==1,"reviewed plans do not hold mutable journal callbacks");
        }
        private static void JournalRefusesExternalPlanOverwrite()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            var inspected=journal.ReviewUndo();
            new ProjectDocumentPublisher().Publish(inspected,workspace.Read,workspace.Publish);
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RefusedBeforePublication,"journal cannot replay stale undo over externally published plan");
            Check(journal.RequiresReset,"explicit reset required after out-of-band document replacement");
        }
        private static void MetadataChangeInvalidatesUndo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            workspace.Current.Title="new user title";
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RefusedBeforePublication,"out-of-band metadata edit invalidates whole-document undo");
            Check(workspace.Current.Title=="new user title","undo does not erase newer user metadata");
        }
        private static void InstrumentLayoutChangeInvalidatesRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            Check(workspace.Current.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored newer instrument placement valid");
            Is(journal.Redo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RefusedBeforePublication,"out-of-band instrument placement invalidates redo");
            Near(workspace.Current.InstrumentLayout.Y("$scope"),.4,"stale redo cannot restore obsolete instrument layout");
        }
        private static void PreflightResetReentry()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var receipt=journal.Apply("move",workspace.Current,p=>Moved(p),workspace.Read,workspace.Publish,p=>
                Invalid(()=>journal.Reset(workspace.Current),"preflight cannot reset in-flight history"));
            Is(receipt,ProjectPublicationOutcome.Applied,"handled preflight reset refusal");
            Check(journal.Revision==1,"only actual outer publication advances revision");
        }
        private static void RecoveryReentry()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("first publication failed");
                Invalid(()=>journal.Reset(p),"recovery callback cannot reset unacknowledged history");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(Apply(journal,workspace),ProjectPublicationOutcome.FailedAndRecovered,"outer verified recovery after recursive reset refusal");
            Check(!journal.RequiresReset&&journal.Revision==0,"verified recovery leaves original healthy history");
        }
        private static void WhitelistStopsAtBudget()
        {
            var source=Project(Primitive());
            int produced=0;
            System.Collections.Generic.IEnumerable<string> Names()
            {
                for(int index=0;index<1000;index++) { produced++; yield return "placements"; }
            }
            Reject(()=>ProjectDocumentChangeInventory.Inspect(source,source).RequireOnlySections(Names()),"unbounded permission producer refused");
            Check(produced==65,"permission materialization stops at first excess item, not producer exhaustion");
        }
        private static void InventoryRemainsIndependentOfAcceptance()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish,
                p=>throw new InvalidOperationException("mesh refused"));
            Check(!receipt.Accepted&&plan.InspectChanges().HasChanges,"change inventory availability does not imply successful publication");
            Check(plan.InspectChanges().RequiresFreshRuntimeAcceptance,"failed publication report cannot approve a solver record");
        }
    }
}
