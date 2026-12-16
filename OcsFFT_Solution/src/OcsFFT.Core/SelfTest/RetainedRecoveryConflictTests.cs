using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedRecoveryConflictTests
    {
        public static void Run()
        {
            RemovalProposal();
            NewerReferenceVersusRemoval();
            RemovalConsentIncludesGraph();
            RecoveryRemovalUndoRestoresActual();
            RecoveryRemovalRedo();
            CarrierProposal();
            CarrierProposalDoesNotRewritePinRecord();
            NewerCarrierVersusUnchangedProposal();
            BaselineChoiceRemovesNewerCarrier();
            KeepWorkspaceRetainsCarrier();
            CarrierRecoveryUndo();
            CarrierRecoveryRedo();
            CarrierLossCannotBePlacementOnly();
            FailedCarrierRecovery();
            AddedWorkspaceOwnerConsent();
            WorkspaceDeletionResurrectionConsent();
            AddedProposalOwnerNoWorkspaceLoss();
            ConstructionCopyIsolation();
            SeparatePhysicalAndLogicalScope();
            ReferenceGuardNotConstructionProof();
            TwoOwnerMovementNotIndependentMerge();
        }
        private static ProjectDocumentConflictReview CarrierReview(out LabProject actual)
        {
            var source=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Replace(source,Owner,source.PhysicalParts.Require(Owner).WithCarrier());
            actual=ProjectPhysicalEdits.Copy(source);
            actual.Title="new actual metadata";
            return ProjectDocumentConflictReview.Inspect(source,proposed,actual);
        }
        private static void RemovalProposal()
        {
            var source=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(source,Owner);
            var review=ProjectDocumentConflictReview.Inspect(source,removed,source);
            Disposition(Section(review,"physicalNetwork"),ProjectConflictDisposition.ProposalOnly,"retained removal physical construction section");
            Disposition(Detail(review,"components",Owner.Value),ProjectConflictDisposition.ProposalOnly,"retained removal actual owner record");
        }
        private static void NewerReferenceVersusRemoval()
        {
            var source=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(source,Owner);
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Graph.Component(Owner).Reference="Rnewer";
            var review=ProjectDocumentConflictReview.Inspect(source,removed,actual);
            Disposition(Detail(review,"components",Owner.Value),ProjectConflictDisposition.Diverged,"delete versus newer retained reference");
        }
        private static void RemovalConsentIncludesGraph()
        {
            var source=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(source,Owner);
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Graph.Component(Owner).Reference="Rnewer";
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,removed,actual),ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.Contains("components"),"newer owner reference loss explicitly named in recovery consent");
            Reject(()=>draft.Approve(actual,Array.Empty<string>()),"deleting newer retained owner cannot bypass graph-edit consent");
        }
        private static void RecoveryRemovalUndoRestoresActual()
        {
            var source=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(source,Owner);
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Graph.Component(Owner).Reference="Rnewer";
            var workspace=new Workspace(actual);
            var result=Publish(ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,removed,actual),ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,actual,"recovery undo restores newer reference and exact retained original construction");
        }
        private static void RecoveryRemovalRedo()
        {
            var source=Project(Primitive());
            var removed=ProjectPhysicalEdits.Remove(source,Owner);
            var workspace=new Workspace(source);
            var result=Publish(ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,removed,source),ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish);
            result.Journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,removed,"explicit retained removal redo restores exact accepted removed endpoint");
        }
        private static void CarrierProposal()
        {
            var review=CarrierReview(out _);
            Disposition(Section(review,"physicalNetwork"),ProjectConflictDisposition.ProposalOnly,"explicit DIP carrier proposal");
            Disposition(Section(review,"title"),ProjectConflictDisposition.WorkspaceOnly,"newer title alongside carrier proposal");
        }
        private static void CarrierProposalDoesNotRewritePinRecord()
        {
            var review=CarrierReview(out _);
            Check(!review.Details.Any(r=>r.Section=="components"),"carrier adaptation preserves actual graph owner and named pin record");
        }
        private static void NewerCarrierVersusUnchangedProposal()
        {
            var source=Project(Primitive());
            var actual=ProjectPhysicalEdits.Replace(source,Owner,source.PhysicalParts.Require(Owner).WithCarrier());
            var review=ProjectDocumentConflictReview.Inspect(source,source,actual);
            Disposition(Section(review,"physicalNetwork"),ProjectConflictDisposition.WorkspaceOnly,"proposal would remove newer explicit carrier");
        }
        private static void BaselineChoiceRemovesNewerCarrier()
        {
            var source=Project(Primitive());
            var actual=ProjectPhysicalEdits.Replace(source,Owner,source.PhysicalParts.Require(Owner).WithCarrier());
            var review=ProjectDocumentConflictReview.Inspect(source,source,actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseComparisonBaseline);
            Check(draft.WorkspaceEditsReplaced.Contains("physicalNetwork"),"comparison-baseline recovery acknowledges removing newer physical adaptation");
        }
        private static void KeepWorkspaceRetainsCarrier()
        {
            var source=Project(Primitive());
            var actual=ProjectPhysicalEdits.Replace(source,Owner,source.PhysicalParts.Require(Owner).WithCarrier());
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,source,actual),ProjectRecoveryChoice.KeepWorkspace);
            Check(!draft.ChangesDocument&&draft.Target().PhysicalParts.Require(Owner).Carrier!=null,"keep choice never strips actual carrier to match older baseline");
        }
        private static void CarrierRecoveryUndo()
        {
            var review=CarrierReview(out var actual);
            var workspace=new Workspace(actual);
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            Check(workspace.Current.PhysicalParts.Require(Owner).Carrier!=null,"explicit carrier target recovered");
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,actual,"carrier recovery undo restores newer actual metadata and unadapted package");
        }
        private static void CarrierRecoveryRedo()
        {
            var review=CarrierReview(out var actual);
            var workspace=new Workspace(actual);
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish);
            result.Journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,review.Proposal(),"carrier recovery redo uses captured exact carrier mapping rather than regenerating it");
        }
        private static void CarrierLossCannotBePlacementOnly()
        {
            var source=Project(Primitive());
            var actual=ProjectPhysicalEdits.Replace(source,Owner,source.PhysicalParts.Require(Owner).WithCarrier());
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,source,actual),ProjectRecoveryChoice.UseProposal);
            Reject(()=>ProjectRecoveryPolicy.PlacementRecordsOnly.RequireAllowed(draft),"physical carrier removal is not merely a placement edit");
        }
        private static void FailedCarrierRecovery()
        {
            var review=CarrierReview(out var actual);
            var workspace=new Workspace(actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("carrier scene refuses");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            Check(!result.Accepted&&result.Journal==null,"failed carrier replacement does not expose attempted recovery history");
            Equal(workspace.Current,actual,"failed carrier replacement preserves original newer actual workspace");
        }
        private static void AddedWorkspaceOwnerConsent()
        {
            var source=Project(Primitive());
            var actual=ProjectPhysicalEdits.Add(source,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,source,actual),ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.Contains("components")&&draft.WorkspaceEditsReplaced.Contains("physicalNetwork"),"whole-target replacement would delete newer actual owner and construction");
        }
        private static void WorkspaceDeletionResurrectionConsent()
        {
            var source=Project(Primitive());
            var actual=ProjectPhysicalEdits.Remove(source,Owner);
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,source,actual),ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.Contains("components"),"resurrecting actual-deleted owner also replaces workspace edit");
            Reject(()=>draft.Approve(actual,Array.Empty<string>()),"restoration cannot silently undo user's newer deletion");
        }
        private static void AddedProposalOwnerNoWorkspaceLoss()
        {
            var source=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Add(source,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.Count==0,"adding proposed owner to unchanged actual has no later workspace-edit loss");
        }
        private static void ConstructionCopyIsolation()
        {
            var review=CarrierReview(out var actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            draft.Target().PhysicalParts.Remove(Owner);
            Check(draft.Target().PhysicalParts.Require(Owner).Carrier!=null,"returned recovery target cannot remove frozen retained construction");
            Check(actual.PhysicalParts.Require(Owner).Carrier==null,"target snapshot mutation cannot retrofit source actual package");
        }
        private static void SeparatePhysicalAndLogicalScope()
        {
            var review=CarrierReview(out _);
            Check(review.Sections.Any(r=>r.SectionKind==ProjectDocumentSectionKind.PhysicalConstruction),"retained construction changes use physical section category");
            Check(!review.Sections.Any(r=>r.Section=="components"),"unchanged pin identities remain distinct from changed carrier construction");
        }
        private static void ReferenceGuardNotConstructionProof()
        {
            var review=CarrierReview(out _);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            new ProjectRecoveryPolicy(preserveExistingComponentRecords:true).RequireAllowed(draft);
            Check(draft.Changes.Sections.Any(s=>s.Name=="physicalNetwork"),"component record preservation alone does not claim to preserve separate retained construction");
        }
        private static void TwoOwnerMovementNotIndependentMerge()
        {
            var source=ProjectPhysicalEdits.Add(Project(Primitive()),Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var proposed=Moved(source,.01);
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Placements.Set(Other,new Placement(-.19,-.2,.03,0));
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,actual),ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.Contains("placements"),"different-owner movement still requires whole-section workspace-loss consent");
            Equal(draft.Target(),proposed,"recovery does not blend apparently independent owner movements");
        }
    }
}
