using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoverySnapshotBoundaryTests
    {
        public static void Run()
        {
            OversizedBaseline();
            OversizedProposal();
            OversizedActual();
            InvalidBaseline();
            InvalidProposal();
            InvalidActual();
            ApprovalUnaffectedByReturnedTarget();
            ApprovalUnaffectedByReturnedBefore();
            TargetUnaffectedByCallerMutation();
            BeforeUnaffectedByCallerMutation();
            IndependentDrafts();
            PolicyMaximumNames();
            NoOpEmptyPolicy();
            BaselineRecoveryLossInventory();
            ProposalRecoveryLossInventory();
            KeepChoiceLossInventory();
            DefaultPolicyDescription();
            ApprovalDoesNotFreezeExternalAuthority();
            ResultReceiptStableAfterUndo();
        }
        private static LabProject Oversized()
        {
            var source=Project(Primitive());
            source.Title=new string('x',ProjectPublicationPlan.MaximumDocumentCharacters+1);
            return source;
        }
        private static void OversizedBaseline()
        {
            var source=Project(Primitive());
            Reject(()=>ProjectDocumentConflictReview.Inspect(Oversized(),source,source),"oversized comparison baseline refused before report capture");
        }
        private static void OversizedProposal()
        {
            var source=Project(Primitive());
            Reject(()=>ProjectDocumentConflictReview.Inspect(source,Oversized(),source),"oversized recovery proposal refused before approval");
        }
        private static void OversizedActual()
        {
            var source=Project(Primitive());
            Reject(()=>ProjectDocumentConflictReview.Inspect(source,source,Oversized()),"oversized actual cannot be retained as recovery undo baseline");
        }
        private static LabProject InvalidDocument()
        {
            var source=Project(Primitive());
            var pose=new Placement(.2,.1,.03,0);
            pose.X=double.NaN;
            source.Placements.Set(Owner,pose);
            return source;
        }
        private static void InvalidBaseline()
        {
            var source=Project(Primitive());
            Reject(()=>ProjectDocumentConflictReview.Inspect(InvalidDocument(),source,source),"nonfinite baseline geometry cannot enter conflict evidence");
        }
        private static void InvalidProposal()
        {
            var source=Project(Primitive());
            Reject(()=>ProjectDocumentConflictReview.Inspect(source,InvalidDocument(),source),"nonfinite proposed geometry cannot become recovery target");
        }
        private static void InvalidActual()
        {
            var source=Project(Primitive());
            Reject(()=>ProjectDocumentConflictReview.Inspect(source,source,InvalidDocument()),"nonfinite actual geometry cannot be claimed as verified recovery baseline");
        }
        private static void ApprovalUnaffectedByReturnedTarget()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            draft.Target().Title="changed returned copy";
            Check(approval.TargetFingerprint==draft.TargetFingerprint,"returned mutable target cannot rewrite consent endpoint identity");
        }
        private static void ApprovalUnaffectedByReturnedBefore()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            draft.Before().Title="changed returned copy";
            Check(approval.WorkspaceFingerprint==draft.BeforeFingerprint,"returned before document cannot rewrite consent source identity");
        }
        private static void TargetUnaffectedByCallerMutation()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            string digest=draft.TargetFingerprint;
            fixture.Proposed.Title="changed source proposal";
            Check(draft.TargetFingerprint==digest&&draft.Target().Title!="changed source proposal","draft target privately captured before later caller mutation");
        }
        private static void BeforeUnaffectedByCallerMutation()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            fixture.Actual.Title="changed source actual";
            Check(draft.Before().Title=="newer workspace title","draft undo baseline privately captured at review, not read lazily from mutable caller");
        }
        private static void IndependentDrafts()
        {
            var fixture=new Three();
            var first=fixture.Draft();
            var second=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            var workspace=new Workspace(fixture.Actual);
            Publish(first,workspace);
            Check(!second.IsPublishing&&!second.ChangesDocument,"separate draft lifecycle not mutated by first recovery attempt");
            Check(!second.MatchesBefore(workspace.Current),"independent old draft cannot pretend to match newly recovered authority");
        }
        private static void PolicyMaximumNames()
        {
            var names=Enumerable.Range(0,64).Select(i=>"section"+i).ToArray();
            var policy=new ProjectRecoveryPolicy(names);
            Check(policy.AllowedChangedSections.Count==64,"policy accepts exact supported name budget without truncation");
        }
        private static void NoOpEmptyPolicy()
        {
            var fixture=new Three();
            var draft=fixture.Draft(ProjectRecoveryChoice.KeepWorkspace);
            var consent=draft.Approve(fixture.Actual,Array.Empty<string>(),new ProjectRecoveryPolicy(Array.Empty<string>()));
            Check(!consent.Consumed&&!draft.Changes.HasChanges,"explicit empty change policy permits verified no-op target");
        }
        private static void BaselineRecoveryLossInventory()
        {
            var source=Project(Primitive());
            var proposed=Moved(source,.01);
            var actual=Moved(source,-.01);
            actual.Title="new title";
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseComparisonBaseline);
            Check(draft.WorkspaceEditsReplaced.SequenceEqual(new[] {"placements","title"}),"baseline recovery loss inventory computed against chosen target, not borrowed from proposal choice");
        }
        private static void ProposalRecoveryLossInventory()
        {
            var source=Project(Primitive());
            var actual=Moved(source,.01);
            var review=ProjectDocumentConflictReview.Inspect(source,actual,actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.Count==0,"converged proposal has no loss despite both sides changing from baseline");
        }
        private static void KeepChoiceLossInventory()
        {
            var source=Project(Primitive());
            var actual=Moved(source,.01);
            actual.Title="new actual title";
            var review=ProjectDocumentConflictReview.Inspect(source,source,actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.KeepWorkspace);
            Check(draft.WorkspaceEditsReplaced.Count==0,"keep-workspace loss inventory based on selected unchanged actual, not older proposed baseline");
        }
        private static void DefaultPolicyDescription()
        {
            var fixture=new Three();
            var approval=Consent(fixture.Draft(),fixture.Actual);
            Check(approval.PolicyDescription.Contains("unrestricted"),"default whole-document consent explicitly reports absence of optional strict section restriction");
        }
        private static void ApprovalDoesNotFreezeExternalAuthority()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            fixture.Actual.Title="still editable external authority";
            Check(!draft.MatchesBefore(fixture.Actual)&&!approval.Consumed,"approval freezes identities, not caller-owned workspace object or editing ability");
        }
        private static void ResultReceiptStableAfterUndo()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            var original=result.Receipt;
            result.Journal.Undo(workspace.Read,workspace.Publish);
            Check(result.Receipt==original&&result.Receipt.Outcome==ProjectPublicationOutcome.Applied,"historic recovery result remains recovery acknowledgement after journal advances independently");
            Check(result.Journal.LastReceipt!=original,"subsequent undo receipt belongs to journal, not rewritten original result");
        }
    }
}
