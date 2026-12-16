using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoveryPublicationTests
    {
        public static void Run()
        {
            AcceptedProposal();
            AcceptedBaseline();
            KeepNoOp();
            ConvergedNoOp();
            AcceptedHasJournal();
            NoOpHasEmptyJournal();
            NewJournalUndo();
            NewJournalRedo();
            OldJournalUntouched();
            NewBaselineActualNotComparison();
            RefusedPreflight();
            FailedPublishRecovered();
            FailedReadbackRecovered();
            RecoveryFailed();
            RecoveryReadbackMismatch();
            StaleAfterConsent();
            DriftDuringPreflight();
            NullReadbackResult();
            ReadbackThrows();
            NullApproval();
            NullReadback();
            NullPublisher();
            BusyFlagLifecycle();
            BusyClearedOnFailure();
            PreflightCopyIsolation();
            PublisherCopyIsolation();
            RefusedNoJournal();
            RecoveryFailureRequiresInspection();
        }
        private static void AcceptedProposal()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.Applied,"explicit proposal recovery");
            Equal(workspace.Current,fixture.Proposed,"proposal recovered as complete exact document");
        }
        private static void AcceptedBaseline()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(ProjectRecoveryChoice.UseComparisonBaseline),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.Applied,"explicit comparison baseline recovery");
            Equal(workspace.Current,fixture.Baseline,"baseline recovery does not accidentally select proposed document");
        }
        private static void KeepNoOp()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(ProjectRecoveryChoice.KeepWorkspace),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.NoChange,"explicit keep-workspace choice");
            Check(workspace.Publications==0,"keep choice never republishes current document");
            Equal(workspace.Current,fixture.Actual,"keep choice retains all newer actual edits");
        }
        private static void ConvergedNoOp()
        {
            var review=Titles("old","new","new");
            var workspace=new Workspace(review.Workspace());
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            var result=Publish(draft,workspace);
            Check(result.Accepted&&result.Receipt.Outcome==ProjectPublicationOutcome.NoChange,"equal target/current returns accepted no-change, not pretend publication");
            Check(workspace.Publications==0,"converged recovery invokes no external publisher");
        }
        private static void AcceptedHasJournal()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            Check(result.Accepted&&result.Journal!=null&&result.Journal.UndoCount==1,"successful replacement returns one-entry recovery history");
            Check(result.Journal.LastReceipt==result.Receipt,"new recovery history owns actual acknowledged receipt");
        }
        private static void NoOpHasEmptyJournal()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(ProjectRecoveryChoice.KeepWorkspace),workspace);
            Check(result.Journal!=null&&result.Journal.UndoCount==0&&result.Journal.Revision==0,"keep choice returns empty actual baseline journal without fake undo entry");
        }
        private static void NewJournalUndo()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Actual,"recovery undo restores replaced newer workspace including title");
        }
        private static void NewJournalRedo()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish);
            result.Journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Proposed,"recovery redo republishes exact approved target");
        }
        private static void OldJournalUntouched()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var old=new ProjectPublicationJournal(workspace.Current);
            Apply(old,workspace,"old edit",.001);
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(fixture.Baseline,fixture.Proposed,workspace.Current),ProjectRecoveryChoice.UseProposal);
            var oldReceipt=old.LastReceipt;
            Publish(draft,workspace);
            Check(old.UndoCount==1&&old.LastReceipt==oldReceipt,"recovery never mutates caller's previous journal object");
            Check(!old.Matches(workspace.Current),"caller must explicitly adopt returned recovery history rather than using stale old journal");
        }
        private static void NewBaselineActualNotComparison()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            Equal(result.Journal.ReviewUndo().After(),fixture.Actual,"recovery undo baseline is replaced actual workspace, not comparison ancestor");
            Check(!result.Journal.ReviewUndo().MatchesAfter(fixture.Baseline),"newer actual metadata retained in recovery undo target");
        }
        private static void RefusedPreflight()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("cannot prepare scene"));
            Is(result.Receipt,ProjectPublicationOutcome.RefusedBeforePublication,"recovery preflight refusal");
            Check(result.Journal==null&&workspace.Publications==0,"failed preflight yields no adoptable recovery history");
        }
        private static void FailedPublishRecovered()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("scene failure");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.FailedAndRecovered,"recovery publication failed but actual restored");
            Equal(workspace.Current,fixture.Actual,"failed recovery attempt rolls back to actual, not comparison baseline");
            Check(result.Journal==null&&!result.RequiresAuthoritativeRecovery,"verified rollback does not expose attempted history or require unknown recovery");
        }
        private static void FailedReadbackRecovered()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) { workspace.Current=ProjectPhysicalEdits.Copy(p); workspace.Current.Title="renderer altered document"; }
                else workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.FailedAndRecovered,"target readback differs after callback returned");
            Equal(workspace.Current,fixture.Actual,"target mismatch restored exact replaced actual document");
        }
        private static void RecoveryFailed()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("publication and rollback both fail");
            var result=Publish(fixture.Draft(),workspace);
            Is(result.Receipt,ProjectPublicationOutcome.RecoveryFailed,"unverified explicit recovery failure");
            Check(result.RequiresAuthoritativeRecovery&&result.Journal==null,"failed rollback exposes no healthy recovery history");
        }
        private static void RecoveryReadbackMismatch()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                workspace.Current.Title="neither expected endpoint";
            };
            var result=Publish(fixture.Draft(),workspace);
            Check(result.RequiresAuthoritativeRecovery&&!result.Accepted,"callback return is insufficient when both target and rollback readbacks differ");
        }
        private static void StaleAfterConsent()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            workspace.Current.Title="changed after consent";
            var result=draft.Publish(approval,workspace.Read,workspace.Publish);
            Is(result.Receipt,ProjectPublicationOutcome.RefusedBeforePublication,"stale actual after recovery consent");
            Check(workspace.Publications==0&&workspace.Current.Title=="changed after consent","approval cannot overwrite post-consent actual edits");
        }
        private static void DriftDuringPreflight()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,
                p=>workspace.Current.Title="external side effect");
            Check(!result.Accepted&&workspace.Publications==0,"preflight side effect blocks explicit recovery publication");
            Check(workspace.Current.Title=="external side effect","preflight external change not blindly overwritten with rollback");
        }
        private static void NullReadbackResult()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),()=>null,workspace.Publish);
            Check(!result.Accepted&&workspace.Publications==0,"missing authority readback cannot be substituted by reviewed workspace");
        }
        private static void ReadbackThrows()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),()=>throw new InvalidOperationException("unreadable"),workspace.Publish);
            Check(!result.Accepted&&result.Journal==null&&workspace.Publications==0,"unreadable authority prevents recovered history adoption");
        }
        private static void NullApproval()
        {
            var workspace=new Workspace();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new Three().Draft().Publish(null,workspace.Read,workspace.Publish),"missing consent refused before callbacks");
        }
        private static void NullReadback()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>draft.Publish(approval,null,p=>{}),"missing authoritative callback refused");
            Check(!approval.Consumed,"invalid API arguments do not burn consent before attempt");
        }
        private static void NullPublisher()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>draft.Publish(approval,()=>fixture.Actual,null),"missing publisher refused before consumption");
            Check(!approval.Consumed,"missing publisher does not consume consent");
        }
        private static void BusyFlagLifecycle()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            Check(!draft.IsPublishing,"draft idle before publication attempt");
            workspace.OnPublish=(p,n)=>
            {
                Check(draft.IsPublishing,"recovery busy while authoritative callback executes");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Publish(draft,workspace);
            Check(!draft.IsPublishing,"recovery busy flag cleared after acknowledgement");
        }
        private static void BusyClearedOnFailure()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("failure");
            Publish(draft,workspace);
            Check(!draft.IsPublishing,"recovery busy flag cleared even after rollback failure");
        }
        private static void PreflightCopyIsolation()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>p.Title="changed preflight copy");
            Check(result.Accepted,"preflight clone mutation does not redirect approved target");
            Equal(workspace.Current,fixture.Proposed,"exact frozen target published despite preflight copy mutation");
        }
        private static void PublisherCopyIsolation()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            LabProject retained=null;
            workspace.OnPublish=(p,n)=> { retained=p; workspace.Current=ProjectPhysicalEdits.Copy(p); };
            Publish(draft,workspace);
            retained.Title="mutated old callback argument";
            Equal(draft.Target(),fixture.Proposed,"publisher callback argument never aliases frozen recovery target");
        }
        private static void RefusedNoJournal()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("refused"));
            Check(result.Journal==null&&!result.Accepted,"refused attempts never expose tentative recovery timeline for caller adoption");
        }
        private static void RecoveryFailureRequiresInspection()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("all callbacks failed");
            var result=Publish(fixture.Draft(),workspace);
            Check(result.Receipt.Describe().Contains("Workspace recovery is unverified"),"failure report explicitly calls for authoritative inspection rather than retry reassurance");
        }
    }
}
