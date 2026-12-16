using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeInlineEvidenceTests
    {
        private sealed class Fixture
        {
            internal LabProject Source;
            internal Placement Destination;
            internal NativeProjectInsertion Prepared;
            internal Fixture(bool anode=false)
            {
                var template=PartLibrary.Find(new ComponentDefinitionId(anode
                    ?"led.rgb.common-anode.educational":"led.rgb.common-cathode.educational"));
                Source=MixedBodyFixture.AddNative(new LabProject(),Owner,new Placement(.2,.1,.03,0),template);
                var poses=new Dictionary<ComponentInstanceId,Placement>();
                foreach(var id in Source.Placements.Ids)
                    if(Source.Placements.TryGet(id,out var pose)) poses[id]=pose;
                bool found=BreadboardInsertion.FindFreePlacement(Source.Graph,poses,Source.Breadboards,
                    Source.BreadboardSeats,Owner,BreadboardWorkspace.MainBoardId,out var plan,values:Source.Values);
                Check(found,"inline evidence fixture finds all four actual lead contacts");
                if(!found) throw new InvalidOperationException("Inline evidence fixture has no valid destination.");
                Destination=plan.Placement;
                Prepared=NativeProjectInsertion.Prepare(Source,Owner,Destination);
                Check(Prepared.Ready,"inline evidence fixture stages complete insertion");
            }
        }
        public static void Run()
        {
            FourContacts();
            ContactArrayCopies();
            ContactArrayElementsDetached();
            ReadOnlyEvidenceContacts();
            CommonAnode();
            CandidatePreservesNamedPins();
            SourceUnchanged();
            EvidenceAfterCopyMutation();
            AtomicPublication();
            UndoAllFour();
            RedoAllFour();
            ArchiveAllFour();
            ArchiveReplayAllFour();
            FailedPublicationNoPartialSeat();
            CompletePolicy();
            UnknownCoverageRefusal();
            CompoundReview();
            InlineContract();
            DetachedContactListReplacement();
            RepeatedPlanMutation();
        }
        private static void FourContacts()
        {
            var fixture=new Fixture();
            Check(fixture.Prepared.Plan.LeadContacts!=null&&fixture.Prepared.Plan.LeadContacts.Length==4,"inline plan has explicit four-element lead array");
            Check(fixture.Prepared.Evidence.Contacts.Count==4,"immutable evidence retains more than legacy first/second pair");
        }
        private static void ContactArrayCopies()
        {
            var prepared=new Fixture().Prepared;
            var first=prepared.Plan.LeadContacts;
            var second=prepared.Plan.LeadContacts;
            Check(!ReferenceEquals(first,second),"inline contact array cloned on each legacy plan access");
        }
        private static void ContactArrayElementsDetached()
        {
            var prepared=new Fixture().Prepared;
            var expected=prepared.Plan.LeadContacts[2];
            var plan=prepared.Plan;
            plan.LeadContacts[2]=default(BreadboardContactLocation);
            Check(prepared.Plan.LeadContacts[2].Equals(expected),"mutating interior inline contact cannot rewrite private planned contact array");
        }
        private static void ReadOnlyEvidenceContacts()
        {
            var prepared=new Fixture().Prepared;
            var contacts=(IList<BreadboardContactLocation>)prepared.Evidence.Contacts;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>contacts.RemoveAt(2),"cannot remove interior inline contact from immutable evidence");
            Check(contacts.Count==4,"failed mutation preserves all four contacts");
        }
        private static void CommonAnode()
        {
            var prepared=new Fixture(true).Prepared;
            Check(prepared.Ready&&prepared.Evidence.Contacts.Count==4,"common-anode package uses four actual contacts rather than two-terminal substitute");
        }
        private static void CandidatePreservesNamedPins()
        {
            var candidate=new Fixture().Prepared.Candidate();
            foreach(string name in new[] {"red","common","green","blue"})
            {
                var pin=PinId.Of(Owner,name);
                Check(!candidate.Graph.NetOf(pin).IsEmpty,"inline candidate retains named terminal net "+name);
            }
            Check(candidate.Graph.Component(Owner).Pins.Count==4,"inline candidate keeps exact original named pin inventory");
        }
        private static void SourceUnchanged()
        {
            var fixture=new Fixture();
            Check(fixture.Source.BreadboardSeats.Count==0,"inline preparation leaves source physical contacts empty");
            Check(fixture.Source.Graph.NetOf(PinId.Of(Owner,"common")).IsEmpty,"inline preparation does not create source logical terminal net");
        }
        private static void EvidenceAfterCopyMutation()
        {
            var prepared=new Fixture().Prepared;
            string text=prepared.Evidence.Describe();
            var plan=prepared.Plan;
            for(int index=0;index<plan.LeadContacts.Length;index++) plan.LeadContacts[index]=default(BreadboardContactLocation);
            Check(prepared.Evidence.Describe()==text,"inline evidence survives mutation of every returned array element");
        }
        private static void AtomicPublication()
        {
            var fixture=new Fixture();
            var workspace=new Workspace(fixture.Source);
            new ProjectDocumentPublisher().Publish(fixture.Prepared.Publication(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.BreadboardSeats.Count==4&&workspace.Publications==1,"four-contact insertion published as one whole document");
        }
        private static void UndoAllFour()
        {
            var fixture=new Fixture();
            var workspace=new Workspace(fixture.Source);
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("inline",workspace.Current,p=>fixture.Prepared.Candidate(),workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Source,"inline undo restores complete original, including absence of four created terminal nets");
        }
        private static void RedoAllFour()
        {
            var fixture=new Fixture();
            var workspace=new Workspace(fixture.Source);
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("inline",workspace.Current,p=>fixture.Prepared.Candidate(),workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish);
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.BreadboardSeats.Count==4,"inline redo never truncates array to legacy first/second pair");
        }
        private static void ArchiveAllFour()
        {
            var fixture=new Fixture();
            var workspace=new Workspace(fixture.Source);
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("inline",workspace.Current,p=>fixture.Prepared.Candidate(),workspace.Read,workspace.Publish);
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Current).ToJson());
            Check(archive.Current().BreadboardSeats.Count==4,"archive current preserves complete inline seat inventory");
            Check(archive.Entries[0].After().BreadboardSeats.Count==4,"archive target preserves complete inline seat inventory");
        }
        private static void ArchiveReplayAllFour()
        {
            var fixture=new Fixture();
            var workspace=new Workspace(fixture.Source);
            var journal=new ProjectPublicationJournal(workspace.Current);
            journal.Apply("inline",workspace.Current,p=>fixture.Prepared.Candidate(),workspace.Read,workspace.Publish);
            journal.Undo(workspace.Read,workspace.Publish);
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Current).ToJson());
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Current);
            restored.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.BreadboardSeats.Count==4,"restored inline redo seats all four exact leads");
        }
        private static void FailedPublicationNoPartialSeat()
        {
            var fixture=new Fixture();
            var workspace=new Workspace(fixture.Source);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("inline scene failure");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=new ProjectDocumentPublisher().Publish(fixture.Prepared.Publication(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"inline publication failure recovery");
            Equal(workspace.Current,fixture.Source,"inline recovery does not leave interior common or color contact seated");
        }
        private static void CompletePolicy()
        {
            var fixture=new Fixture();
            var prepared=NativeProjectInsertion.Prepare(fixture.Source,Owner,fixture.Destination,false,
                NativeInsertionBodyPolicy.CompleteInventory);
            prepared.Evidence.RequireCompleteBodyReview();
            Check(prepared.Evidence.Contacts.Count==4,"strict review does not collapse multi-lead evidence");
        }
        private static void UnknownCoverageRefusal()
        {
            var fixture=new Fixture();
            var source=MixedBodyFixture.Unknown(fixture.Source);
            var prepared=NativeProjectInsertion.Prepare(source,Owner,fixture.Destination,false,
                NativeInsertionBodyPolicy.CompleteInventory);
            Check(!prepared.Ready&&prepared.Evidence.Contacts.Count==4,"strict refusal retains diagnostic full four-contact plan");
            Check(source.BreadboardSeats.Count==0,"strict inline refusal leaves all four actual source contacts unseated");
        }
        private static void CompoundReview()
        {
            var fixture=new Fixture();
            var target=fixture.Prepared.Candidate();
            var plans=new[] {fixture.Prepared.Publication(),new ProjectPublicationPlan("return",target,fixture.Source)};
            var archive=new ProjectHistoryArchive(plans,2,2,fixture.Source);
            var review=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,2);
            Check(!review.NetChanges.HasChanges&&review.AnyIntermediateRuntimeInvalidation,"inline seat/unseat cancellation still invalidates intermediate runtime records");
        }
        private static void InlineContract()
        {
            var prepared=new Fixture().Prepared;
            prepared.Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats"});
            Check(prepared.Evidence.BeforeFingerprint==prepared.Publication().BeforeFingerprint,"inline evidence binds actual four-terminal original document");
        }
        private static void DetachedContactListReplacement()
        {
            var prepared=new Fixture().Prepared;
            var dto=prepared.Plan;
            dto.LeadContacts=new[] {dto.First,dto.Second};
            Check(prepared.Plan.LeadContacts.Length==4&&prepared.Evidence.Contacts.Count==4,"caller cannot truncate original inline lead map by replacing returned array");
        }
        private static void RepeatedPlanMutation()
        {
            var prepared=new Fixture().Prepared;
            string target=prepared.Publication().AfterFingerprint;
            for(int index=0;index<4;index++)
            {
                var plan=prepared.Plan;
                plan.LeadContacts[index]=default(BreadboardContactLocation);
                Check(prepared.Publication().AfterFingerprint==target,"interior contact tamper cannot change frozen candidate endpoint "+index);
            }
        }
    }
}
