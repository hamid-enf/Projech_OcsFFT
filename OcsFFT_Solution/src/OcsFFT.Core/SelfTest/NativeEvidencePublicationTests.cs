using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeEvidencePublicationTests
    {
        public static void Run()
        {
            EvidenceNotAcknowledgement();
            SuccessfulPublication();
            FailedPreflight();
            FailedPublication();
            FailedRecovery();
            ExternalDrift();
            UndoDoesNotRewriteEvidence();
            RedoDoesNotRewriteEvidence();
            ResetDoesNotRewriteEvidence();
            NoJournalAuthority();
            MutatedLegacyPlanCannotRedirectPublish();
            MutatedLegacyResultCannotAvoidStaleRefusal();
            EvidenceCannotApproveShunt();
            RepeatedEvidenceAccess();
        }
        private static void EvidenceNotAcknowledgement()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            prepared.Evidence.RequireReady();
            Check(workspace.Publications==0,"ready evidence invokes no external document publisher");
            Check(workspace.Current.BreadboardSeats.Count==0,"ready evidence does not create actual authoritative contacts");
            Check(!prepared.Publication().MatchesAfter(workspace.Current),"ready evidence does not mean workspace equals accepted target");
        }
        private static void SuccessfulPublication()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            var plan=prepared.Publication();
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.Applied,"evidence-associated document publication");
            Check(plan.MatchesAfter(workspace.Current),"actual readback matches evidence-associated target");
            Check(workspace.Current.BreadboardSeats.Count==prepared.Evidence.Contacts.Count,"actual seat inventory matches prepared evidence after publication only");
        }
        private static void FailedPreflight()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("external scene refusal"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"ready evidence with refused scene preflight");
            Check(prepared.Evidence.Ready&&!receipt.Accepted,"preparation readiness and publication acknowledgement remain independent");
            Check(workspace.Publications==0,"ready evidence cannot bypass failed external preflight");
        }
        private static void FailedPublication()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            string report=prepared.Evidence.Describe();
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("scene publication failed");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"native evidence publication recovery");
            Check(prepared.Evidence.Describe()==report,"publication failure does not rewrite historic preparation evidence");
            Check(workspace.Current.BreadboardSeats.Count==0,"recovered authority not confused with prepared contact inventory");
        }
        private static void FailedRecovery()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("publication and recovery failed");
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RecoveryFailed,"unverified native recovery despite ready preparation evidence");
            Check(prepared.Evidence.Ready&&!receipt.Accepted,"ready proposal cannot downgrade failed recovery to successful publication");
            Check(receipt.RecoveryAttempted,"failed recovery retains explicit acknowledgement status");
        }
        private static void ExternalDrift()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            workspace.Current.Title="new authoritative title";
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"stale prepared evidence");
            Check(workspace.Publications==0&&workspace.Current.Title=="new authoritative title","ready evidence cannot overwrite newer metadata");
        }
        private static void UndoDoesNotRewriteEvidence()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            var prepared=NativePrepared(workspace.Current);
            string report=prepared.Evidence.Describe();
            journal.Apply("native",workspace.Current,p=>prepared.Candidate(),workspace.Read,workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(prepared.Evidence.Describe()==report,"undo changes authority, not original immutable preparation report");
            Check(workspace.Current.BreadboardSeats.Count==0&&prepared.Evidence.Contacts.Count==2,"historical planned contacts not presented as current seat inventory");
        }
        private static void RedoDoesNotRewriteEvidence()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            var prepared=NativePrepared(workspace.Current);
            string fingerprint=prepared.Evidence.AfterFingerprint;
            journal.Apply("native",workspace.Current,p=>prepared.Candidate(),workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish);
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(prepared.Evidence.AfterFingerprint==fingerprint,"redo retains original preparation target identity");
            Check(prepared.Publication().MatchesAfter(workspace.Current),"redo exact target agrees with original immutable evidence");
        }
        private static void ResetDoesNotRewriteEvidence()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            var prepared=NativePrepared(workspace.Current);
            journal.Apply("native",workspace.Current,p=>prepared.Candidate(),workspace.Read,workspace.Publish);
            journal.Reset(workspace.Current);
            Check(journal.UndoCount==0&&prepared.Evidence.Ready,"new journal baseline does not erase independent preparation evidence");
            Check(prepared.Evidence.BeforeFingerprint!=prepared.Evidence.AfterFingerprint,"historic evidence retains original before/after distinction after reset");
        }
        private static void NoJournalAuthority()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            var prepared=NativePrepared(workspace.Current);
            prepared.Evidence.RequireReady();
            Check(journal.Revision==0&&journal.LastReceipt==null,"inspection cannot create accepted publication receipt or journal revision");
            Check(!journal.CanUndo&&!journal.CanRedo,"evidence inspection creates no actionable undo or redo entries");
        }
        private static void MutatedLegacyPlanCannotRedirectPublish()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            var target=prepared.Candidate();
            var dto=prepared.Plan;
            dto.Board=default(BoardId);
            dto.Component=Other;
            dto.Placement=new Placement(-.2,-.2,.03,0);
            dto.LeadContacts=Array.Empty<BreadboardContactLocation>();
            new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,target,"corrupted diagnostic plan cannot redirect actual native insertion publication");
        }
        private static void MutatedLegacyResultCannotAvoidStaleRefusal()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=NativePrepared(workspace.Current);
            workspace.Current.Title="new title";
            prepared.Result.Ok=true;
            prepared.Result.Detail="pretend already published";
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish);
            Check(!receipt.Accepted&&workspace.Publications==0,"caller diagnostic mutation cannot satisfy stale document precondition");
        }
        private static void EvidenceCannotApproveShunt()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.00889,.003,Math.PI*.5));
            prepared.Plan.ShuntsComponent=false;
            prepared.Result.Ok=true;
            Invalid(()=>prepared.Evidence.RequireReady(),"mutable DTOs cannot approve deliberate short");
            Invalid(()=>prepared.Publication(),"mutable DTOs cannot create publication for unapproved short");
            Check(prepared.Evidence.ShuntsComponent&&!prepared.Evidence.ShuntApproved,"original diagnostic evidence preserves explicit missing short approval");
        }
        private static void RepeatedEvidenceAccess()
        {
            var prepared=NativePrepared(NativeSource());
            var evidence=prepared.Evidence;
            Check(ReferenceEquals(evidence,prepared.Evidence),"immutable evidence stable object identity across repeated reads");
            string before=evidence.BeforeFingerprint;
            string after=evidence.AfterFingerprint;
            for(int index=0;index<8;index++)
            {
                prepared.Candidate();
                prepared.Publication("review "+index);
                Check(evidence.BeforeFingerprint==before&&evidence.AfterFingerprint==after,"publication labels cannot rewrite evidence endpoint identity "+index);
            }
        }
    }
}
