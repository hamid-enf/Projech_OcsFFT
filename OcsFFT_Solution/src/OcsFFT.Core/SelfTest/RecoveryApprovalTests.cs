using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoveryApprovalTests
    {
        public static void Run()
        {
            CorrectConsent();
            MissingConsent();
            ExtraConsent();
            WrongCaseConsent();
            DuplicateConsent();
            NullConsent();
            NullName();
            EmptyName();
            BlankName();
            OversizedName();
            LazyBudget();
            SingleEnumeration();
            NullAuthority();
            StaleAuthority();
            DetachedAuthority();
            FingerprintsBound();
            NotInitiallyConsumed();
            ConsumedAfterSuccess();
            ConsumedAfterRefusal();
            ReuseRefused();
            OtherDraftRefused();
            OtherDraftCannotConsume();
            FreshConsentAfterRefusal();
            KeepWorkspaceNeedsNoLossConsent();
            BaselineChoiceAcknowledgesActualEdits();
            EmptyLossSetStillNeedsExplicitList();
            ConvergenceNoLossConsent();
            ConsentNoPublication();
            ConsentDoesNotMutateActual();
            ConsentProducerCannotMutateAuthority();
            InvalidChoice();
            NullReview();
        }
        private static void CorrectConsent()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=draft.Approve(fixture.Actual,new[] {"title"});
            Check(approval!=null&&draft.WorkspaceEditsReplaced.SequenceEqual(new[] {"title"}),"consent explicitly names newer workspace title replacement");
        }
        private static void MissingConsent()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,Array.Empty<string>()),"missing title-loss consent cannot authorize full-document replacement");
        }
        private static void ExtraConsent()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new[] {"title","placements"}),"consent must match loss inventory exactly, not broad wildcard-like extras");
        }
        private static void WrongCaseConsent()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new[] {"Title"}),"consent section identity case-sensitive");
        }
        private static void DuplicateConsent()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new[] {"title","title"}),"duplicate loss names refused rather than silently deduplicated");
        }
        private static void NullConsent()
        {
            var fixture=new Three();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>fixture.Draft().Approve(fixture.Actual,null),"null consent list never means all losses approved");
        }
        private static void NullName()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new string[] {null}),"null section name not accepted");
        }
        private static void EmptyName()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new[] {""}),"empty section name not accepted");
        }
        private static void BlankName()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new[] {" \t"}),"blank section name not accepted");
        }
        private static void OversizedName()
        {
            var fixture=new Three();
            Reject(()=>fixture.Draft().Approve(fixture.Actual,new[] {new string('x',161)}),"consent section name bounded");
        }
        private static void LazyBudget()
        {
            var fixture=new Three();
            int produced=0;
            IEnumerable<string> Produce()
            {
                for(int index=0;index<1000;index++) { produced++; yield return "name"+index; }
            }
            Reject(()=>fixture.Draft().Approve(fixture.Actual,Produce()),"lazy consent producer bounded before exhausting input");
            Check(produced==65,"consent stops at first excess section name");
        }
        private static void SingleEnumeration()
        {
            var fixture=new Three();
            int calls=0;
            IEnumerable<string> Produce()
            {
                calls++;
                if(calls>1) throw new InvalidOperationException("one-shot consent");
                yield return "title";
            }
            fixture.Draft().Approve(fixture.Actual,Produce());
            Check(calls==1,"consent producer is enumerated only once");
        }
        private static void NullAuthority()
        {
            var draft=new Three().Draft();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>draft.Approve(null,new[] {"title"}),"missing authority cannot be supplied from cached review");
        }
        private static void StaleAuthority()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            fixture.Actual.Title="changed after review";
            Invalid(()=>draft.Approve(fixture.Actual,new[] {"title"}),"consent cannot approve different actual document");
        }
        private static void DetachedAuthority()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var copy=ProjectPhysicalEdits.Copy(fixture.Actual);
            Check(draft.Approve(copy,new[] {"title"})!=null,"consent matches canonical content, not document object reference");
        }
        private static void FingerprintsBound()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            Check(approval.WorkspaceFingerprint==draft.BeforeFingerprint&&approval.TargetFingerprint==draft.TargetFingerprint,"consent records both exact before and target fingerprints");
        }
        private static void NotInitiallyConsumed()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            Check(!Consent(draft,fixture.Actual).Consumed,"review consent unconsumed until publication attempt");
        }
        private static void ConsumedAfterSuccess()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            draft.Publish(approval,workspace.Read,workspace.Publish);
            Check(approval.Consumed,"accepted publication consumes one-attempt consent");
        }
        private static void ConsumedAfterRefusal()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            draft.Publish(approval,workspace.Read,workspace.Publish,p=>throw new ArgumentException("preflight refuses"));
            Check(approval.Consumed,"failed preflight still consumes that publication attempt consent");
        }
        private static void ReuseRefused()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            var approval=Consent(draft,workspace.Current);
            draft.Publish(approval,workspace.Read,workspace.Publish,p=>throw new ArgumentException("preflight refuses"));
            Invalid(()=>draft.Publish(approval,workspace.Read,workspace.Publish),"old approval cannot be reused to retry without fresh consent");
            Check(workspace.Publications==0,"consent reuse refusal invokes no publisher");
        }
        private static void OtherDraftRefused()
        {
            var fixture=new Three();
            var first=fixture.Draft();
            var second=fixture.Draft();
            var approval=Consent(first,fixture.Actual);
            var workspace=new Workspace(fixture.Actual);
            Invalid(()=>second.Publish(approval,workspace.Read,workspace.Publish),"equal fingerprints do not transfer consent between separate recovery drafts");
        }
        private static void OtherDraftCannotConsume()
        {
            var fixture=new Three();
            var first=fixture.Draft();
            var second=fixture.Draft();
            var approval=Consent(first,fixture.Actual);
            var workspace=new Workspace(fixture.Actual);
            Invalid(()=>second.Publish(approval,workspace.Read,workspace.Publish),"foreign draft rejects approval");
            Check(!approval.Consumed,"foreign draft cannot consume rightful owner's consent");
            Check(first.Publish(approval,workspace.Read,workspace.Publish).Accepted,"rightful draft can still use consent after foreign refusal");
        }
        private static void FreshConsentAfterRefusal()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var workspace=new Workspace(fixture.Actual);
            draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("temporary refusal"));
            var second=Consent(draft,workspace.Current);
            Check(draft.Publish(second,workspace.Read,workspace.Publish).Accepted,"unchanged actual document permits newly explicit consent after refused attempt");
        }
        private static void KeepWorkspaceNeedsNoLossConsent()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            Check(draft.WorkspaceEditsReplaced.Count==0&&!draft.ChangesDocument,"keep choice replaces no edits even when proposal differs");
            draft.Approve(fixture.Actual,Array.Empty<string>());
        }
        private static void BaselineChoiceAcknowledgesActualEdits()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.UseComparisonBaseline);
            Check(draft.WorkspaceEditsReplaced.SequenceEqual(new[] {"title"}),"baseline recovery still acknowledges newer workspace metadata loss");
            draft.Approve(fixture.Actual,new[] {"title"});
        }
        private static void EmptyLossSetStillNeedsExplicitList()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>draft.Approve(fixture.Actual,null),"empty-loss no-op still requires explicit consent-list API call");
        }
        private static void ConvergenceNoLossConsent()
        {
            var review=Titles("old","new","new");
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            draft.Approve(review.Workspace(),Array.Empty<string>());
            Check(draft.WorkspaceEditsReplaced.Count==0&&!draft.ChangesDocument,"converged target requires no imaginary loss consent");
        }
        private static void ConsentNoPublication()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            Consent(fixture.Draft(),workspace.Current);
            Check(workspace.Publications==0&&workspace.Reads==0,"creating consent does not call external readback or publication");
        }
        private static void ConsentDoesNotMutateActual()
        {
            var fixture=new Three();
            string before=fixture.Actual.ToJson();
            Consent(fixture.Draft(),fixture.Actual);
            Check(fixture.Actual.ToJson()==before,"consent never applies target document to caller-owned actual object");
        }
        private static void ConsentProducerCannotMutateAuthority()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            IEnumerable<string> Names()
            {
                yield return "title";
                fixture.Actual.Title="changed while enumerating consent";
            }
            Invalid(()=>draft.Approve(fixture.Actual,Names()),"consent producer cannot mutate actual after initial equality check and obtain stale consent");
            Check(!draft.IsPublishing&&!draft.MatchesBefore(fixture.Actual),"side-effecting consent enumeration invokes no publication and leaves new actual edit visible");
            Equal(draft.Target(),fixture.Proposed,"side-effecting consent producer cannot rewrite frozen recovery target");
        }
        private static void InvalidChoice()
        {
            Reject(()=>ProjectDocumentRecovery.Prepare(new Three().Review(),(ProjectRecoveryChoice)99),"unsupported recovery choice not treated as proposal fallback");
        }
        private static void NullReview()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentRecovery.Prepare(null,ProjectRecoveryChoice.UseProposal),"recovery requires a completed three-document review");
        }
    }
}
