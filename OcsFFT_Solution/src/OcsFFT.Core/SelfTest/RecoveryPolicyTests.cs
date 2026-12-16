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
    internal static class RecoveryPolicyTests
    {
        public static void Run()
        {
            UnrestrictedTarget();
            EmptySectionPolicy();
            ExactSectionPolicy();
            MissingSectionPolicy();
            CaseSensitivePolicy();
            NullSectionMeansUnrestricted();
            DuplicateSection();
            InvalidSectionNames();
            ExcessSectionBudget();
            LazySectionBudget();
            PolicyCopiesSource();
            ReadOnlyAllowedSections();
            SortedAllowedSections();
            NoLossRefusesConsent();
            NoLossAllowsProposalOnly();
            NoLossAllowsConvergence();
            PlacementOnlyAcceptsMovement();
            PlacementOnlyRefusesMetadata();
            PlacementOnlyRefusesDeletion();
            PreserveRecordsRefusesReferenceChange();
            PreserveRecordsAllowsNewOwner();
            PreserveRecordsNotPlacementPreservation();
            WholeTargetNeverBlended();
            NullDraft();
            ApprovalStoresPolicy();
            ExplicitPolicyAtConsent();
            RejectedPolicyDoesNotPublish();
            PolicyScopeDescription();
        }
        private static void UnrestrictedTarget()
        {
            ProjectRecoveryPolicy.WholeDocument.RequireAllowed(new Three().Draft());
            Check(!ProjectRecoveryPolicy.WholeDocument.RestrictsSections,"whole-document policy explicitly unrestricted, not empty-section restriction");
        }
        private static void EmptySectionPolicy()
        {
            var policy=new ProjectRecoveryPolicy(Array.Empty<string>());
            Reject(()=>policy.RequireAllowed(new Three().Draft()),"explicit empty section list refuses every document change");
        }
        private static void ExactSectionPolicy()
        {
            var policy=new ProjectRecoveryPolicy(new[] {"title","placements"});
            policy.RequireAllowed(new Three().Draft());
            Check(policy.RestrictsSections,"explicit named section contract active");
        }
        private static void MissingSectionPolicy()
        {
            var policy=new ProjectRecoveryPolicy(new[] {"placements"});
            Reject(()=>policy.RequireAllowed(new Three().Draft()),"placement permission cannot erase newer title edit");
        }
        private static void CaseSensitivePolicy()
        {
            var policy=new ProjectRecoveryPolicy(new[] {"Title","placements"});
            Reject(()=>policy.RequireAllowed(new Three().Draft()),"policy section names case-sensitive");
        }
        private static void NullSectionMeansUnrestricted()
        {
            var policy=new ProjectRecoveryPolicy(null);
            Check(!policy.RestrictsSections&&policy.AllowedChangedSections.Count==0,"null section list represented separately from restricted empty list");
        }
        private static void DuplicateSection()
        {
            Reject(()=>new ProjectRecoveryPolicy(new[] {"title","title"}),"duplicate allowed section names refused");
        }
        private static void InvalidSectionNames()
        {
            foreach(string name in new[] {null,""," ",new string('x',161)})
                Reject(()=>new ProjectRecoveryPolicy(new[] {name}),"invalid recovery policy section name refused");
        }
        private static void ExcessSectionBudget()
        {
            var names=Enumerable.Range(0,65).Select(i=>"section"+i);
            Reject(()=>new ProjectRecoveryPolicy(names),"allowed section input bounded");
        }
        private static void LazySectionBudget()
        {
            int produced=0;
            IEnumerable<string> Names()
            {
                for(int index=0;index<1000;index++) { produced++; yield return "section"+index; }
            }
            Reject(()=>new ProjectRecoveryPolicy(Names()),"lazy policy input cannot exhaust unbounded producer");
            Check(produced==65,"policy input stops at first excessive name");
        }
        private static void PolicyCopiesSource()
        {
            var names=new List<string> {"title","placements"};
            var policy=new ProjectRecoveryPolicy(names);
            names.Clear();
            policy.RequireAllowed(new Three().Draft());
            Check(policy.AllowedChangedSections.Count==2,"caller list mutation cannot loosen or erase captured policy");
        }
        private static void ReadOnlyAllowedSections()
        {
            var policy=new ProjectRecoveryPolicy(new[] {"title"});
            var names=(IList<string>)policy.AllowedChangedSections;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>names.Add("placements"),"captured policy cannot be expanded through returned collection");
        }
        private static void SortedAllowedSections()
        {
            var policy=new ProjectRecoveryPolicy(new[] {"title","placements","nets"});
            Check(policy.AllowedChangedSections.SequenceEqual(new[] {"nets","placements","title"}),"policy display deterministic ordinal section order");
        }
        private static void NoLossRefusesConsent()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            Invalid(()=>draft.Approve(fixture.Actual,draft.WorkspaceEditsReplaced,ProjectRecoveryPolicy.NoWorkspaceEditLoss),"explicit loss consent cannot override stronger no-loss policy");
        }
        private static void NoLossAllowsProposalOnly()
        {
            var source=Project(Primitive());
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,Moved(source),source),ProjectRecoveryChoice.UseProposal);
            ProjectRecoveryPolicy.NoWorkspaceEditLoss.RequireAllowed(draft);
            Check(draft.ChangesDocument,"no-loss policy allows proposal-only edit of untouched current workspace");
        }
        private static void NoLossAllowsConvergence()
        {
            var review=Titles("old","new","new");
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            ProjectRecoveryPolicy.NoWorkspaceEditLoss.RequireAllowed(draft);
            Check(!draft.ChangesDocument,"converged result satisfies no-loss guard");
        }
        private static void PlacementOnlyAcceptsMovement()
        {
            var source=Project(Primitive());
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,Moved(source),source),ProjectRecoveryChoice.UseProposal);
            ProjectRecoveryPolicy.PlacementRecordsOnly.RequireAllowed(draft);
            Check(draft.Changes.OnlyPlacementRecordsChanged,"placement-only guard evaluates actual whole-target change inventory");
        }
        private static void PlacementOnlyRefusesMetadata()
        {
            Reject(()=>ProjectRecoveryPolicy.PlacementRecordsOnly.RequireAllowed(new Three().Draft()),"placement-only policy refuses whole-target title replacement");
        }
        private static void PlacementOnlyRefusesDeletion()
        {
            var source=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(source,Owner);
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,removed,source),ProjectRecoveryChoice.UseProposal);
            Reject(()=>ProjectRecoveryPolicy.PlacementRecordsOnly.RequireAllowed(draft),"placement-only policy refuses graph and retained-construction deletion");
        }
        private static void PreserveRecordsRefusesReferenceChange()
        {
            var source=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Copy(source);
            proposed.Graph.Component(Owner).Reference="Rnew";
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            var policy=new ProjectRecoveryPolicy(preserveExistingComponentRecords:true);
            Invalid(()=>policy.RequireAllowed(draft),"conservative existing component record guard includes reference identity");
        }
        private static void PreserveRecordsAllowsNewOwner()
        {
            var source=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Add(source,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            new ProjectRecoveryPolicy(preserveExistingComponentRecords:true).RequireAllowed(draft);
            Check(draft.Changes.AddedOwners.Count==1,"preserving existing component records does not prohibit independent added owner records");
        }
        private static void PreserveRecordsNotPlacementPreservation()
        {
            var source=Project(Primitive());
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,Moved(source),source),ProjectRecoveryChoice.UseProposal);
            new ProjectRecoveryPolicy(preserveExistingComponentRecords:true).RequireAllowed(draft);
            Check(draft.Changes.ChangedPlacements.Count==1,"component record guard does not claim to preserve separate placement map");
        }
        private static void WholeTargetNeverBlended()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            Reject(()=>new ProjectRecoveryPolicy(new[] {"placements"}).RequireAllowed(draft),"policy refuses entire target rather than extracting movement section");
            Equal(draft.Target(),fixture.Proposed,"policy refusal cannot synthesize a partially merged target");
        }
        private static void NullDraft()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectRecoveryPolicy.WholeDocument.RequireAllowed(null),"recovery constraint evaluation requires a draft");
        }
        private static void ApprovalStoresPolicy()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var policy=new ProjectRecoveryPolicy(new[] {"title","placements"});
            var consent=draft.Approve(fixture.Actual,draft.WorkspaceEditsReplaced,policy);
            Check(consent.PolicyDescription==policy.Describe(),"one-attempt consent captures applied policy description");
        }
        private static void ExplicitPolicyAtConsent()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            Reject(()=>draft.Approve(fixture.Actual,draft.WorkspaceEditsReplaced,ProjectRecoveryPolicy.PlacementRecordsOnly),"optional strict policy checked before consent token is created");
        }
        private static void RejectedPolicyDoesNotPublish()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var draft=fixture.Draft();
            Invalid(()=>draft.Approve(workspace.Current,draft.WorkspaceEditsReplaced,ProjectRecoveryPolicy.NoWorkspaceEditLoss),"no-loss approval refused");
            Check(workspace.Publications==0&&!draft.IsPublishing,"rejected policy cannot invoke external publication or leave draft busy");
        }
        private static void PolicyScopeDescription()
        {
            string text=ProjectRecoveryPolicy.PlacementRecordsOnly.Describe();
            Check(text.Contains("never merge allowed fields"),"policy report explicitly whole-target rejection, not field-level merge");
            Check(text.Contains("electrical independence"),"section contract does not masquerade as electrical safety acceptance");
        }
    }
}
