using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeInsertionPublicationTests
    {
        public static void Run()
        {
            PrepareDoesNotSeatSource();
            CandidateHasAllContacts();
            DistinctTerminalNets();
            CandidateIndependent();
            OriginalInputIndependent();
            PublicationUsesFrozenSource();
            SceneFailureRestoresSource();
            StaleDocumentNotOverwritten();
            ExplicitShortRefused();
            ExplicitShortAllowed();
            OutsideBoardRefused();
            RetainedSubstitutionRefused();
            MissingOwner();
            NullSource();
            NonfinitePose();
            FailedPreparationHasNoCandidate();
            ReopenCandidate();
            PreparationReport();
        }
        private static LabProject Native()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            return MixedBodyFixture.AddNative(new LabProject(),Owner,new Placement(.2,.1,.03,0),template);
        }
        private static Placement Destination()
        {
            return new Placement(0,.005,.003,0);
        }
        private static NativeProjectInsertion Prepare(LabProject source)
        {
            return NativeProjectInsertion.Prepare(source,Owner,Destination());
        }
        private static void PrepareDoesNotSeatSource()
        {
            var source=Native();
            string original=source.ToJson();
            var prepared=Prepare(source);
            Check(prepared.Ready,"authored native insertion has complete staged candidate");
            Check(source.BreadboardSeats.Count==0,"preparation never installs actual source contacts");
            Check(source.ToJson()==original,"preparation preserves authoritative native document byte-for-byte");
            Check(prepared.Owner==Owner,"prepared insertion captures actual owner identity");
        }
        private static void CandidateHasAllContacts()
        {
            var prepared=Prepare(Native());
            var candidate=prepared.Candidate();
            Check(candidate.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==2,"candidate contains both actual native lead contacts");
            Check(candidate.Breadboards.TryGetMount(Owner,out var board)&&board==prepared.Plan.Board,"candidate mechanical parent matches actual planned destination");
            Check(candidate.Placements.TryGet(Owner,out var pose)&&pose.Equals(prepared.Plan.Placement),"candidate placement is exact accepted snapped pose");
        }
        private static void DistinctTerminalNets()
        {
            var candidate=Prepare(Native()).Candidate();
            var first=candidate.Graph.NetOf(PinId.Of(Owner,"1"));
            var second=candidate.Graph.NetOf(PinId.Of(Owner,"2"));
            Check(!first.IsEmpty&&!second.IsEmpty&&first!=second,"staged native insertion creates distinct terminal-side nets, never ideal pin merge");
        }
        private static void CandidateIndependent()
        {
            var prepared=Prepare(Native());
            var candidate=prepared.Candidate();
            candidate.Graph.Component(Owner).Reference="changed returned candidate";
            candidate.BreadboardSeats.RemoveComponent(Owner);
            var fresh=prepared.Candidate();
            Check(fresh.Graph.Component(Owner).Reference!="changed returned candidate","prepared private candidate unaffected by caller mutation");
            Check(fresh.BreadboardSeats.ContainsOwner(Owner),"caller cannot delete contacts from frozen prepared candidate");
        }
        private static void OriginalInputIndependent()
        {
            var source=Native();
            var prepared=Prepare(source);
            source.Graph.Component(Owner).Reference="caller changed source";
            var plan=prepared.Publication();
            Check(plan.Before().Graph.Component(Owner).Reference!="caller changed source","prepared publication baseline freezes original input before insertion");
            Check(!plan.MatchesBefore(source),"later input edits detected as stale, not silently absorbed into prepared baseline");
        }
        private static void PublicationUsesFrozenSource()
        {
            var source=Native();
            var prepared=Prepare(source);
            var workspace=new Workspace(source);
            var plan=prepared.Publication();
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.Applied,"native candidate publication");
            Check(workspace.Current.BreadboardSeats.ContainsOwner(Owner),"actual workspace receives contacts only after publication");
            Check(source.BreadboardSeats.Count==0,"publication does not mutate old source object aliases");
        }
        private static void SceneFailureRestoresSource()
        {
            var source=Native();
            var prepared=Prepare(source);
            var workspace=new Workspace(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("native scene rejected");
            };
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"native publication scene failure");
            Equal(workspace.Current,source,"native scene failure restores placements, terminal nets and seat map together");
            Check(workspace.Current.BreadboardSeats.Count==0,"failed publication leaves no newly seated native contacts");
        }
        private static void StaleDocumentNotOverwritten()
        {
            var source=Native();
            var prepared=Prepare(source);
            var workspace=new Workspace(source);
            workspace.Current.Graph.Component(Owner).Reference="newer user edit";
            var receipt=new ProjectDocumentPublisher().Publish(prepared.Publication(),workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"stale native insertion baseline");
            Check(workspace.Publications==0&&workspace.Current.Graph.Component(Owner).Reference=="newer user edit","stale native drop cannot replace newer document");
        }
        private static void ExplicitShortRefused()
        {
            var source=Native();
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.00889,.003,Math.PI*.5));
            Check(!prepared.Ready&&prepared.Plan!=null&&prepared.Plan.ShuntsComponent,"same-strip native insertion requires explicit confirmation");
            Check(source.BreadboardSeats.Count==0&&source.Graph.Nets.Count==0,"unconfirmed short creates no source seats or nets");
        }
        private static void ExplicitShortAllowed()
        {
            var source=Native();
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.00889,.003,Math.PI*.5),true);
            Check(prepared.Ready&&prepared.Plan.ShuntsComponent,"explicit educational short experiment can prepare complete candidate");
            Check(prepared.Candidate().BreadboardSeats.Count==2,"deliberate short still seats full native terminal inventory");
            Check(source.BreadboardSeats.Count==0,"deliberate short confirmation is not immediate authoritative mutation");
        }
        private static void OutsideBoardRefused()
        {
            var source=Native();
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(.3,.3,.03,0));
            Check(!prepared.Ready&&!prepared.Result.Ok,"native insertion outside actual boards refused");
            Check(source.BreadboardSeats.Count==0,"outside-board refusal preserves actual seats");
        }
        private static void RetainedSubstitutionRefused()
        {
            Reject(()=>NativeProjectInsertion.Prepare(Project(Primitive()),Owner,Destination()),"retained package cannot be inserted as guessed native footprint");
        }
        private static void MissingOwner()
        {
            Reject(()=>NativeProjectInsertion.Prepare(Native(),Other,Destination()),"native preparation requires actual owner");
        }
        private static void NullSource()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>NativeProjectInsertion.Prepare(null,Owner,Destination()),"null native insertion source");
        }
        private static void NonfinitePose()
        {
            var pose=Destination();
            pose.Z=double.NaN;
            Reject(()=>NativeProjectInsertion.Prepare(Native(),Owner,pose),"mutated nonfinite native insertion pose");
        }
        private static void FailedPreparationHasNoCandidate()
        {
            var prepared=NativeProjectInsertion.Prepare(Native(),Owner,new Placement(.3,.3,.03,0));
            Invalid(()=>prepared.Candidate(),"failed insertion cannot leak partially edited candidate");
            Invalid(()=>prepared.Publication(),"failed insertion cannot create publication plan");
        }
        private static void ReopenCandidate()
        {
            var candidate=Prepare(Native()).Candidate();
            var read=LabProject.FromJson(candidate.ToJson());
            Check(read.Ok,"staged native candidate strictly reopens");
            Check(read.Project.BreadboardSeats.Count==2,"reopened native candidate retains actual complete seating");
        }
        private static void PreparationReport()
        {
            string report=Prepare(Native()).Describe();
            Check(report.Contains("does not mutate"),"native preparation report separates preview from commit");
            Check(report.Contains("authoritative readback"),"native preparation report requires external publication evidence");
            Check(report.Contains("not lead/equipment/safety"),"native body reserve scope remains explicit");
        }
    }
}
