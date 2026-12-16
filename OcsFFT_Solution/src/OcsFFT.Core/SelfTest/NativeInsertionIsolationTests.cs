using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeInsertionIsolationTests
    {
        public static void Run()
        {
            ResultCopies();
            ResultStatusMutation();
            ResultDetailMutation();
            ResultRemedyMutation();
            FailedResultMutation();
            PlanCopies();
            PlanOwnerMutation();
            PlanBoardMutation();
            PlanPlacementMutation();
            PlanContactMutation();
            PlanShuntMutation();
            PlanContactArrayMutation();
            EvidenceStableAfterMutation();
            EvidenceReady();
            EvidenceFingerprints();
            EvidenceContactInventory();
            EvidenceContactsReadOnly();
            EvidencePlacementCopy();
            EvidenceWithoutPlan();
            RefusedEvidenceCannotApprove();
            NativeOnlyReviewComplete();
            KnownClearReview();
            UnresolvedReview();
            ShuntEvidence();
            RefusedShuntEvidence();
            PublicationIndependentOfResult();
            PublicationIndependentOfPlan();
            SourceDoesNotChangeEvidence();
            CandidateDoesNotChangeEvidence();
            ReportScope();
        }
        private static NativeProjectInsertion Prepared()
        {
            var prepared=NativePrepared(NativeSource());
            Check(prepared.Ready,"isolation fixture preparation ready");
            return prepared;
        }
        private static void ResultCopies()
        {
            var prepared=Prepared();
            Check(!ReferenceEquals(prepared.Result,prepared.Result),"result getter returns detached legacy DTO each time");
        }
        private static void ResultStatusMutation()
        {
            var prepared=Prepared();
            prepared.Result.Ok=false;
            Check(prepared.Ready&&prepared.Result.Ok,"caller cannot revoke captured preparation by changing returned status");
        }
        private static void ResultDetailMutation()
        {
            var prepared=Prepared();
            string expected=prepared.Result.Detail;
            prepared.Result.Detail="caller diagnostic";
            Check(prepared.Result.Detail==expected,"result detail does not alias captured preparation result");
        }
        private static void ResultRemedyMutation()
        {
            var prepared=Prepared();
            string expected=prepared.Result.Remedy;
            prepared.Result.Remedy=null;
            Check(prepared.Result.Remedy==expected,"caller null remedy cannot corrupt diagnostic rendering");
            Check(prepared.Describe().Length>0,"diagnostic remains available after mutable DTO corruption");
        }
        private static void FailedResultMutation()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(.3,.3,.03,0));
            Check(!prepared.Ready,"off-board preparation refused");
            prepared.Result.Ok=true;
            Check(!prepared.Ready&&!prepared.Result.Ok,"caller cannot turn refusal into ready result");
            Invalid(()=>prepared.Candidate(),"result mutation cannot manufacture candidate");
        }
        private static void PlanCopies()
        {
            var prepared=Prepared();
            Check(!ReferenceEquals(prepared.Plan,prepared.Plan),"plan getter returns detached legacy DTO each time");
        }
        private static void PlanOwnerMutation()
        {
            var prepared=Prepared();
            prepared.Plan.Component=Other;
            Check(prepared.Plan.Component==Owner,"caller cannot change captured planned owner");
        }
        private static void PlanBoardMutation()
        {
            var prepared=Prepared();
            var board=prepared.Plan.Board;
            prepared.Plan.Board=default(BoardId);
            Check(prepared.Plan.Board==board,"caller cannot clear captured destination board");
        }
        private static void PlanPlacementMutation()
        {
            var prepared=Prepared();
            var pose=prepared.Plan.Placement;
            prepared.Plan.Placement=new Placement(-.2,-.2,.03,0);
            Check(prepared.Plan.Placement.Equals(pose),"caller cannot replace captured snap placement");
        }
        private static void PlanContactMutation()
        {
            var prepared=Prepared();
            var contact=prepared.Plan.First;
            prepared.Plan.First=default(BreadboardContactLocation);
            prepared.Plan.Second=default(BreadboardContactLocation);
            Check(prepared.Plan.First.Equals(contact),"caller cannot clear captured first physical contact");
        }
        private static void PlanShuntMutation()
        {
            var prepared=Prepared();
            prepared.Plan.ShuntsComponent=true;
            Check(!prepared.Plan.ShuntsComponent,"caller cannot change captured copper-shunt classification");
        }
        private static void PlanContactArrayMutation()
        {
            var prepared=Prepared();
            var expected=prepared.Plan.Contacts[0];
            prepared.Plan.LeadContacts=new[] {default(BreadboardContactLocation)};
            Check(prepared.Plan.Contacts.Count==2&&prepared.Plan.Contacts[0].Equals(expected),"replacement contact array cannot replace captured complete lead inventory");
        }
        private static void EvidenceStableAfterMutation()
        {
            var prepared=Prepared();
            string expected=prepared.Evidence.Describe();
            prepared.Result.Ok=false;
            prepared.Plan.ShuntsComponent=true;
            prepared.Plan.Placement=default(Placement);
            Check(prepared.Evidence.Describe()==expected,"immutable evidence independent of all legacy DTO access");
        }
        private static void EvidenceReady()
        {
            var prepared=Prepared();
            prepared.Evidence.RequireReady();
            Check(prepared.Evidence.Ready&&prepared.Evidence.HasPlan,"successful preparation owns ready plan evidence");
            Check(prepared.Evidence.Owner==Owner,"evidence names actual original owner");
        }
        private static void EvidenceFingerprints()
        {
            var prepared=Prepared();
            var publication=prepared.Publication();
            Check(prepared.Evidence.BeforeFingerprint==publication.BeforeFingerprint,"evidence original fingerprint agrees with publication precondition");
            Check(prepared.Evidence.AfterFingerprint==publication.AfterFingerprint,"evidence target fingerprint agrees with publication target");
            Check(prepared.Evidence.AfterFingerprint.Length==64,"evidence target is full SHA256 hexadecimal fingerprint");
        }
        private static void EvidenceContactInventory()
        {
            var prepared=Prepared();
            Check(prepared.Evidence.Contacts.Count==prepared.Plan.Contacts.Count,"evidence captures all planned lead contacts");
            for(int index=0;index<prepared.Evidence.Contacts.Count;index++)
                Check(prepared.Evidence.Contacts[index].Equals(prepared.Plan.Contacts[index]),"evidence preserves physical contact order "+index);
        }
        private static void EvidenceContactsReadOnly()
        {
            var prepared=Prepared();
            var list=(IList<BreadboardContactLocation>)prepared.Evidence.Contacts;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Clear(),"evidence contact list cannot be cleared");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list[0]=default(BreadboardContactLocation),"evidence contact cannot be rewritten");
        }
        private static void EvidencePlacementCopy()
        {
            var prepared=Prepared();
            var pose=prepared.Evidence.Placement;
            double original=pose.X;
            pose.X+=1;
            Near(prepared.Evidence.Placement.X,original,"evidence pose copied by value");
        }
        private static void EvidenceWithoutPlan()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(.3,.3,.03,0));
            var evidence=prepared.Evidence;
            Check(!evidence.Ready&&!evidence.HasPlan&&evidence.Contacts.Count==0,"off-board refusal has no invented planned contacts");
            Check(evidence.BeforeFingerprint.Length==0&&evidence.AfterFingerprint.Length==0,"refused preparation has no publication endpoint fingerprints");
            Check(!evidence.BodyReviewPerformed&&!evidence.BodyCoverageComplete,"absent review not presented as complete geometry");
        }
        private static void RefusedEvidenceCannotApprove()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(.3,.3,.03,0));
            Invalid(()=>prepared.Evidence.RequireReady(),"refused evidence cannot grant publication permission");
            Invalid(()=>prepared.Evidence.RequireCompleteBodyReview(),"refused evidence cannot grant complete body permission");
        }
        private static void NativeOnlyReviewComplete()
        {
            var prepared=Prepared();
            Check(prepared.Evidence.BodyReviewPerformed,"native-only preparation now also reviews complete scene body inventory");
            prepared.Evidence.RequireCompleteBodyReview();
            Check(prepared.Evidence.BodyCoverageComplete,"single supported native owner has complete declared body inventory");
        }
        private static void KnownClearReview()
        {
            var source=MixedBodyFixture.AddRetained(NativeSource(),"far.retained",new Placement(-.2,-.2,.03,0));
            var prepared=NativePrepared(source);
            prepared.Evidence.RequireCompleteBodyReview();
            Check(prepared.Evidence.KnownBodiesClear&&prepared.Evidence.BodyCoverageComplete,"known clear mixed-body review can be required separately");
            Check(prepared.Evidence.CheckedRetainedOwners==1,"evidence preserves checked retained owner count");
        }
        private static void UnresolvedReview()
        {
            var source=MixedBodyFixture.AddRetained(MixedBodyFixture.Unknown(NativeSource()),"far.retained",new Placement(-.2,-.2,.03,0));
            var prepared=NativePrepared(source);
            Check(prepared.Ready&&prepared.Evidence.BodyReviewPerformed,"known-body policy permits explicit incomplete review");
            Check(!prepared.Evidence.BodyCoverageComplete&&prepared.Evidence.UnresolvedOwners==1,"evidence records unsupported geometry independently of preparation permission");
            Invalid(()=>prepared.Evidence.RequireCompleteBodyReview(),"incomplete coverage cannot satisfy complete-body review");
        }
        private static void ShuntEvidence()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.00889,.003,Math.PI*.5),true);
            prepared.Evidence.RequireReady();
            Check(prepared.Evidence.ShuntsComponent&&prepared.Evidence.ShuntApproved,"deliberate copper shunt and explicit permission captured separately");
        }
        private static void RefusedShuntEvidence()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(0,.00889,.003,Math.PI*.5));
            Check(!prepared.Evidence.Ready&&prepared.Evidence.HasPlan,"unapproved shunt still retains diagnostic plan");
            Check(prepared.Evidence.ShuntsComponent&&!prepared.Evidence.ShuntApproved,"diagnostic plan cannot imply shunt permission");
        }
        private static void PublicationIndependentOfResult()
        {
            var prepared=Prepared();
            var expected=prepared.Publication();
            prepared.Result.Ok=false;
            Check(prepared.Publication().AfterFingerprint==expected.AfterFingerprint,"legacy result mutation cannot alter publication endpoints or readiness");
        }
        private static void PublicationIndependentOfPlan()
        {
            var prepared=Prepared();
            var expected=prepared.Publication();
            prepared.Plan.Placement=default(Placement);
            prepared.Plan.LeadContacts=Array.Empty<BreadboardContactLocation>();
            Check(prepared.Publication().AfterFingerprint==expected.AfterFingerprint,"legacy plan mutation cannot alter actual candidate document");
        }
        private static void SourceDoesNotChangeEvidence()
        {
            var source=NativeSource();
            var prepared=NativePrepared(source);
            string report=prepared.Evidence.Describe();
            source.Title="later source title";
            source.Placements.Set(Owner,new Placement(-.2,-.2,.03,0));
            Check(prepared.Evidence.Describe()==report,"evidence never reads caller-owned original after capture");
        }
        private static void CandidateDoesNotChangeEvidence()
        {
            var prepared=Prepared();
            string report=prepared.Evidence.Describe();
            var candidate=prepared.Candidate();
            candidate.BreadboardSeats.RemoveComponent(Owner);
            candidate.Title="later candidate edit";
            Check(prepared.Evidence.Describe()==report,"evidence never reads returned mutable candidate copy");
        }
        private static void ReportScope()
        {
            var report=Prepared().Evidence.Describe();
            Check(report.Contains("Preparation evidence only"),"report identifies preparation-only scope");
            Check(report.Contains("solver acceptance remain separate"),"report does not imply accepted solver record");
            Check(report.Contains("Before SHA256")&&report.Contains("After SHA256"),"ready report includes both publication endpoint identities");
        }
    }
}
