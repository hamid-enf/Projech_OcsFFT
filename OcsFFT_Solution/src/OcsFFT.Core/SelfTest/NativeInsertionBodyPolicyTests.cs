using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeInsertionBodyPolicyTests
    {
        public static void Run()
        {
            DefaultPolicy();
            ExplicitKnownPolicy();
            ExplicitCompletePolicy();
            InvalidPolicy();
            NativeOnlyReview();
            NativeOnlyUnknownVisible();
            NativeOnlyCompleteRefusal();
            NativeOnlyFarObstacle();
            NativeOnlyFarComplete();
            RetainedFarComplete();
            RetainedUnknownCompleteRefusal();
            CompleteRefusalKeepsSource();
            CompleteRefusalNoCandidate();
            CompleteRefusalHasDiagnosticPlan();
            KnownPolicyEvidence();
            CompletePolicyEvidence();
            EvidencePolicyStable();
            OffBoardDoesNotReview();
            UnapprovedShuntDoesNotReview();
            ApprovedShuntStillReviews();
            ApprovedShuntDoesNotBypassCoverage();
            KnownPolicyNotCompletePermission();
            CandidateContractUnderCompletePolicy();
            PublicationUnderCompletePolicy();
            PolicyDoesNotChangeAcceptedPose();
            PolicyDoesNotChangeAcceptedDocument();
        }
        private static NativeProjectInsertion Complete(LabProject source,bool allowShunt=false)
        {
            return NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.005,.003,0),allowShunt,
                NativeInsertionBodyPolicy.CompleteInventory);
        }
        private static void DefaultPolicy()
        {
            var prepared=NativePrepared(NativeSource());
            Check(prepared.BodyPolicy==NativeInsertionBodyPolicy.KnownBodies,"default native policy remains named known-body interaction permission");
        }
        private static void ExplicitKnownPolicy()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.005,.003,0),false,
                NativeInsertionBodyPolicy.KnownBodies);
            Check(prepared.Ready&&prepared.BodyReview!=null,"explicit known-body policy produces review even with no retained owners");
        }
        private static void ExplicitCompletePolicy()
        {
            var prepared=Complete(NativeSource());
            prepared.Evidence.RequireCompleteBodyReview();
            Check(prepared.Ready&&prepared.BodyPolicy==NativeInsertionBodyPolicy.CompleteInventory,"explicit complete-body policy accepted for fully supported scene");
        }
        private static void InvalidPolicy()
        {
            Reject(()=>NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.005,.003,0),false,
                (NativeInsertionBodyPolicy)99),"unknown body policy not treated as permissive default");
        }
        private static void NativeOnlyReview()
        {
            var prepared=NativePrepared(NativeSource());
            Check(prepared.BodyReview.Clear&&prepared.BodyReview.Complete,"single-owner native scene review complete within declared-body scope");
            Check(prepared.BodyReview.CheckedRetainedOwners==0&&prepared.BodyReview.CheckedNativeOwners==0,"candidate is not double counted as its own obstacle");
        }
        private static void NativeOnlyUnknownVisible()
        {
            var prepared=NativePrepared(MixedBodyFixture.Unknown(NativeSource()));
            Check(prepared.Ready&&prepared.BodyReview.Unresolved.Count==1,"unsupported obstacle exposed without artificial retained owner triggering review");
            Check(!prepared.Evidence.BodyCoverageComplete&&prepared.Evidence.UnresolvedOwners==1,"native-only unresolved coverage visible in immutable evidence");
        }
        private static void NativeOnlyCompleteRefusal()
        {
            var prepared=Complete(MixedBodyFixture.Unknown(NativeSource()));
            Check(!prepared.Ready&&prepared.BodyReview!=null&&!prepared.BodyReview.Complete,"strict native-only review refuses unsupported obstacle");
            Check(prepared.Result.Remedy.Contains("native.unknown"),"strict refusal attributes unsupported owner rather than generic missing geometry");
        }
        private static void NativeOnlyFarObstacle()
        {
            var source=MixedBodyFixture.AddNative(NativeSource(),Other,new Placement(-.2,-.2,.03,0));
            var prepared=NativePrepared(source);
            Check(prepared.Ready&&prepared.BodyReview.CheckedNativeOwners==1,"far native body is explicitly reviewed, not skipped because retained map empty");
        }
        private static void NativeOnlyFarComplete()
        {
            var source=MixedBodyFixture.AddNative(NativeSource(),Other,new Placement(-.2,-.2,.03,0));
            var prepared=Complete(source);
            Check(prepared.Ready&&prepared.Evidence.CheckedNativeOwners==1,"complete native inventory counts supported obstacle");
            prepared.Evidence.RequireCompleteBodyReview();
        }
        private static void RetainedFarComplete()
        {
            var source=MixedBodyFixture.AddRetained(NativeSource(),"far.retained",new Placement(-.2,-.2,.03,0));
            var prepared=Complete(source);
            Check(prepared.Ready&&prepared.BodyReview.CheckedRetainedOwners==1,"complete mixed inventory counts far retained owner");
        }
        private static void RetainedUnknownCompleteRefusal()
        {
            var source=MixedBodyFixture.AddRetained(MixedBodyFixture.Unknown(NativeSource()),"far.retained",new Placement(-.2,-.2,.03,0));
            var prepared=Complete(source);
            Check(!prepared.Ready&&prepared.Evidence.BodyReviewPerformed,"complete mixed-body refusal retains performed-review attribution");
            Check(prepared.Evidence.CheckedRetainedOwners==1&&prepared.Evidence.UnresolvedOwners==1,"refusal preserves separate checked and unresolved inventory counts");
        }
        private static void CompleteRefusalKeepsSource()
        {
            var source=MixedBodyFixture.Unknown(NativeSource());
            string before=source.ToJson();
            Complete(source);
            Check(source.ToJson()==before,"complete-body refusal cannot mutate source graph or contacts");
        }
        private static void CompleteRefusalNoCandidate()
        {
            var prepared=Complete(MixedBodyFixture.Unknown(NativeSource()));
            Invalid(()=>prepared.Candidate(),"incomplete strict policy cannot expose candidate");
            Invalid(()=>prepared.Publication(),"incomplete strict policy cannot expose publication plan");
            Check(prepared.Changes==null,"strict coverage refusal cannot expose accepted change inventory");
        }
        private static void CompleteRefusalHasDiagnosticPlan()
        {
            var prepared=Complete(MixedBodyFixture.Unknown(NativeSource()));
            Check(prepared.Plan!=null&&prepared.Evidence.HasPlan,"strict coverage refusal retains geometric plan for diagnostics");
            Check(!prepared.Evidence.Ready&&prepared.Evidence.Contacts.Count==2,"diagnostic contacts are not accepted contacts");
        }
        private static void KnownPolicyEvidence()
        {
            var prepared=NativePrepared(MixedBodyFixture.Unknown(NativeSource()));
            Check(prepared.Evidence.BodyPolicy==NativeInsertionBodyPolicy.KnownBodies,"evidence names permissive policy independently of coverage result");
            Check(prepared.Evidence.Describe().Contains("Body policy: KnownBodies"),"report names actual policy used");
        }
        private static void CompletePolicyEvidence()
        {
            var prepared=Complete(NativeSource());
            Check(prepared.Evidence.BodyPolicy==NativeInsertionBodyPolicy.CompleteInventory,"evidence names explicit strict policy");
            Check(prepared.Evidence.Describe().Contains("Body policy: CompleteInventory"),"strict report names actual policy used");
        }
        private static void EvidencePolicyStable()
        {
            var prepared=Complete(NativeSource());
            prepared.Result.Ok=false;
            prepared.Plan.LeadContacts=Array.Empty<BreadboardContactLocation>();
            Check(prepared.Evidence.BodyPolicy==prepared.BodyPolicy&&prepared.Evidence.Ready,"legacy DTO mutation cannot rewrite chosen policy evidence");
        }
        private static void OffBoardDoesNotReview()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(.3,.3,.03,0),false,
                NativeInsertionBodyPolicy.CompleteInventory);
            Check(!prepared.Ready&&!prepared.Evidence.BodyReviewPerformed,"no snap plan means no claimed body review");
            Check(prepared.Evidence.BodyPolicy==NativeInsertionBodyPolicy.CompleteInventory,"early refusal still records requested policy");
        }
        private static void UnapprovedShuntDoesNotReview()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.00889,.003,Math.PI*.5),false,
                NativeInsertionBodyPolicy.CompleteInventory);
            Check(!prepared.Ready&&!prepared.Evidence.BodyReviewPerformed,"missing deliberate-short approval refuses before body review");
        }
        private static void ApprovedShuntStillReviews()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.00889,.003,Math.PI*.5),true,
                NativeInsertionBodyPolicy.CompleteInventory);
            Check(prepared.Ready&&prepared.Evidence.BodyReviewPerformed&&prepared.Evidence.ShuntsComponent,"explicit short approval still requires actual body review");
        }
        private static void ApprovedShuntDoesNotBypassCoverage()
        {
            var source=MixedBodyFixture.Unknown(NativeSource());
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.00889,.003,Math.PI*.5),true,
                NativeInsertionBodyPolicy.CompleteInventory);
            Check(!prepared.Ready&&prepared.Evidence.ShuntApproved&&!prepared.Evidence.BodyCoverageComplete,"short permission never substitutes for complete-body permission");
        }
        private static void KnownPolicyNotCompletePermission()
        {
            var prepared=NativePrepared(MixedBodyFixture.Unknown(NativeSource()));
            prepared.Evidence.RequireReady();
            Invalid(()=>prepared.Evidence.RequireCompleteBodyReview(),"ready known-body proposal cannot grant stronger complete-body permission");
        }
        private static void CandidateContractUnderCompletePolicy()
        {
            var prepared=Complete(NativeSource());
            prepared.Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats"});
            Check(!prepared.Changes.ChangedOwnerRecords.GetEnumerator().MoveNext(),"strict policy does not rewrite component definitions");
        }
        private static void PublicationUnderCompletePolicy()
        {
            var workspace=new Workspace(NativeSource());
            var prepared=Complete(workspace.Current);
            new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.BreadboardSeats.Count==2,"strict policy candidate still requires acknowledged complete document publication");
        }
        private static void PolicyDoesNotChangeAcceptedPose()
        {
            var source=NativeSource();
            var known=NativePrepared(source);
            var complete=Complete(source);
            Check(known.Plan.Placement.Equals(complete.Plan.Placement),"policy choice does not silently move body to avoid coverage refusal");
        }
        private static void PolicyDoesNotChangeAcceptedDocument()
        {
            var source=NativeSource();
            Equal(NativePrepared(source).Candidate(),Complete(source).Candidate(),"strict and known policies produce identical candidate when both authorize same scene");
        }
    }
}
