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
    internal static class NativeRecoveryIntegrationTests
    {
        public static void Run()
        {
            SeatedProposal();
            ProposalSeatScope();
            ProposalNetDetails();
            WorkspaceTitleLoss();
            RecoverSeatsTogether();
            UndoSeatsTogether();
            RedoSeatsTogether();
            FailedSceneKeepsUnseatedActual();
            FailedRollbackNotPartialSuccess();
            KnownBodyPreparationNotPublication();
            NoLossPolicyRefusesNewerMetadata();
            PureNativeProposalNoLoss();
            SeatMapIsAtomicSection();
            MechanicalParentIsAtomicSection();
            ExistingTerminalNetPreserved();
            DeliberateShortStillExplicit();
            UnapprovedShortHasNoRecoveryTarget();
            InlineFourContactRecovery();
            InlineFourContactUndo();
            CandidateCopyCannotChangeRecovery();
            UnrelatedRetainedOwnerPreserved();
        }
        private static ProjectDocumentConflictReview Review(out LabProject source,out LabProject proposed,out LabProject actual)
        {
            source=NativeSource();
            proposed=NativePrepared(source).Candidate();
            actual=ProjectPhysicalEdits.Copy(source);
            actual.Title="newer actual metadata";
            return ProjectDocumentConflictReview.Inspect(source,proposed,actual);
        }
        private static void SeatedProposal()
        {
            var review=Review(out var source,out var proposed,out var actual);
            Check(source.BreadboardSeats.Count==0&&proposed.BreadboardSeats.Count==2&&actual.BreadboardSeats.Count==0,"native comparison keeps source/proposal/actual contacts distinct");
            Check(!review.ProposalMatchesWorkspace,"seated proposal differs from unseated newer actual");
        }
        private static void ProposalSeatScope()
        {
            var review=Review(out _,out _,out _);
            Disposition(Section(review,"breadboardSeats"),ProjectConflictDisposition.ProposalOnly,"proposed native physical seating");
            Disposition(Section(review,"boardMounts"),ProjectConflictDisposition.ProposalOnly,"proposed native mechanical parent");
        }
        private static void ProposalNetDetails()
        {
            var review=Review(out _,out _,out _);
            var nets=review.Details.Where(r=>r.Section=="nets").ToArray();
            Check(nets.Length==2&&nets.All(r=>r.Disposition==ProjectConflictDisposition.ProposalOnly),"native terminal net creation represented by actual keyed net rows");
        }
        private static void WorkspaceTitleLoss()
        {
            var review=Review(out _,out _,out _);
            Check(review.OverwrittenWorkspaceSections.SequenceEqual(new[] {"title"}),"newer actual title loss remains visible alongside proposed contacts");
        }
        private static void RecoverSeatsTogether()
        {
            var review=Review(out _,out var proposed,out var actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            var workspace=new Workspace(actual);
            var result=Publish(draft,workspace);
            Check(result.Accepted&&workspace.Current.BreadboardSeats.Count==2,"explicit recovery publishes full two-terminal seating");
            Equal(workspace.Current,proposed,"native recovery applies one exact complete staged document, not selected maps");
        }
        private static void UndoSeatsTogether()
        {
            var review=Review(out _,out _,out var actual);
            var workspace=new Workspace(actual);
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,actual,"native recovery undo restores newer title and original unseated contacts together");
        }
        private static void RedoSeatsTogether()
        {
            var review=Review(out _,out var proposed,out var actual);
            var workspace=new Workspace(actual);
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish);
            result.Journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,proposed,"native recovery redo restores nets, mounts and both contacts together");
        }
        private static void FailedSceneKeepsUnseatedActual()
        {
            var review=Review(out _,out _,out var actual);
            var workspace=new Workspace(actual);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("seated scene cannot publish");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            Check(!result.Accepted&&!result.RequiresAuthoritativeRecovery,"failed native recovery with verified actual rollback not accepted");
            Equal(workspace.Current,actual,"failed native scene recovery cannot leave one physical lead or generated net behind");
        }
        private static void FailedRollbackNotPartialSuccess()
        {
            var review=Review(out _,out _,out var actual);
            var workspace=new Workspace(actual);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("all native callbacks failed");
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            Check(!result.Accepted&&result.RequiresAuthoritativeRecovery&&result.Journal==null,"failed native rollback never exposed as partially accepted recovery history");
        }
        private static void KnownBodyPreparationNotPublication()
        {
            var source=NativeSource();
            var prepared=NativePrepared(source);
            var review=ProjectDocumentConflictReview.Inspect(source,prepared.Candidate(),source);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            Check(prepared.Evidence.Ready&&draft.ChangesDocument,"native preparation evidence still only proposes recovery target");
            Check(source.BreadboardSeats.Count==0,"conflict review and recovery draft cannot create actual source contacts");
        }
        private static void NoLossPolicyRefusesNewerMetadata()
        {
            var review=Review(out _,out _,out var actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            Invalid(()=>draft.Approve(actual,draft.WorkspaceEditsReplaced,ProjectRecoveryPolicy.NoWorkspaceEditLoss),"valid native geometry cannot bypass no-workspace-loss metadata guard");
        }
        private static void PureNativeProposalNoLoss()
        {
            var source=NativeSource();
            var proposed=NativePrepared(source).Candidate();
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            draft.Approve(source,Array.Empty<string>(),ProjectRecoveryPolicy.NoWorkspaceEditLoss);
            Check(draft.WorkspaceEditsReplaced.Count==0,"untouched actual native source needs no fictitious overwrite consent");
        }
        private static void SeatMapIsAtomicSection()
        {
            var review=Review(out _,out _,out _);
            Check(review.Sections.Any(r=>r.Section=="breadboardSeats")&&!review.Details.Any(r=>r.Section=="breadboardSeats"),"seat map deliberately atomic in conflict inspection, not falsely independent per pin");
        }
        private static void MechanicalParentIsAtomicSection()
        {
            var review=Review(out _,out _,out _);
            Check(review.Sections.Any(r=>r.Section=="boardMounts")&&!review.Details.Any(r=>r.Section=="boardMounts"),"mount map atomic scope explicitly separate from keyed placement details");
        }
        private static void ExistingTerminalNetPreserved()
        {
            var source=NativeSource();
            var net=new NetId("existing.logical.net");
            source.Graph.AddNet(net,false);
            source.Graph.Connect(PinId.Of(Owner,"1"),net);
            var proposed=NativePrepared(source).Candidate();
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,source),ProjectRecoveryChoice.UseProposal);
            var workspace=new Workspace(source);
            var result=Publish(draft,workspace);
            Check(workspace.Current.Graph.NetOf(PinId.Of(Owner,"1"))==net,"explicit native recovery preserves existing logical terminal identity");
            result.Journal.Undo(workspace.Read,workspace.Publish);
            Equal(workspace.Current,source,"native recovery undo restores existing logical terminal net exactly");
        }
        private static void DeliberateShortStillExplicit()
        {
            var source=NativeSource();
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.00889,.003,Math.PI*.5),true);
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,prepared.Candidate(),source),ProjectRecoveryChoice.UseProposal);
            Check(prepared.Evidence.ShuntApproved&&prepared.Evidence.ShuntsComponent,"native preparation required explicit deliberate-short permission before producing recovery target");
            var workspace=new Workspace(source);
            Check(Publish(draft,workspace).Accepted,"separately consented whole-document recovery can publish deliberately prepared short target");
        }
        private static void UnapprovedShortHasNoRecoveryTarget()
        {
            var source=NativeSource();
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.00889,.003,Math.PI*.5));
            Invalid(()=>prepared.Candidate(),"recovery cannot extract candidate from unapproved native short preparation");
        }
        private static ProjectDocumentConflictReview Inline()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("led.rgb.common-cathode.educational"));
            var source=MixedBodyFixture.AddNative(new LabProject(),Owner,new Placement(.2,.1,.03,0),template);
            var poses=new Dictionary<ComponentInstanceId,Placement>();
            foreach(var id in source.Placements.Ids)
                if(source.Placements.TryGet(id,out var pose)) poses[id]=pose;
            bool found=BreadboardInsertion.FindFreePlacement(source.Graph,poses,source.Breadboards,source.BreadboardSeats,
                Owner,BreadboardWorkspace.MainBoardId,out var plan,values:source.Values);
            Check(found,"inline recovery fixture finds full four-contact destination");
            if(!found) throw new InvalidOperationException("Inline recovery fixture has no destination.");
            var proposed=NativeProjectInsertion.Prepare(source,Owner,plan.Placement).Candidate();
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Title="newer inline title";
            return ProjectDocumentConflictReview.Inspect(source,proposed,actual);
        }
        private static void InlineFourContactRecovery()
        {
            var review=Inline();
            var workspace=new Workspace(review.Workspace());
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            Check(result.Accepted&&workspace.Current.BreadboardSeats.Count==4,"whole-document recovery never truncates inline package to two contacts");
        }
        private static void InlineFourContactUndo()
        {
            var review=Inline();
            var workspace=new Workspace(review.Workspace());
            var result=Publish(ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,review.Workspace(),"inline recovery undo restores all original named pin assignments and newer title");
        }
        private static void CandidateCopyCannotChangeRecovery()
        {
            var review=Review(out _,out var proposed,out var actual);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            proposed.BreadboardSeats.RemoveComponent(Owner);
            var workspace=new Workspace(actual);
            Publish(draft,workspace);
            Check(workspace.Current.BreadboardSeats.Count==2,"later mutation of caller-owned prepared candidate cannot remove captured recovery contacts");
        }
        private static void UnrelatedRetainedOwnerPreserved()
        {
            var source=MixedBodyFixture.AddRetained(NativeSource(),"retained.far",new Placement(-.2,-.2,.03,0));
            var proposed=NativePrepared(source).Candidate();
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Title="new actual title";
            var draft=ProjectDocumentRecovery.Prepare(ProjectDocumentConflictReview.Inspect(source,proposed,actual),ProjectRecoveryChoice.UseProposal);
            var workspace=new Workspace(actual);
            var result=Publish(draft,workspace);
            Check(workspace.Current.PhysicalParts.Require(new ComponentInstanceId("retained.far"))!=null,"mixed recovery retains original unrelated retained construction");
            result.Journal.Undo(workspace.Read,workspace.Publish);
            Equal(workspace.Current,actual,"mixed recovery undo preserves complete original retained and native records");
        }
    }
}
