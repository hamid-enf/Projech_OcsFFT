using System;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeInsertionContractTests
    {
        public static void Run()
        {
            MetadataPreserved();
            AmbientPreserved();
            ProbePreserved();
            LayoutPreserved();
            SavedStateInvalidated();
            UnconnectedTerminalsGetIndependentNodes();
            ExistingLogicalNodesArePreserved();
            RefusedInsertionKeepsSavedState();
            CandidateCannotRestoreSavedState();
            OtherOwnerPreserved();
            RetainedConstructionPreserved();
            UnknownCoverageNotLost();
            NoUnexpectedSection();
            SnapPoseNotPointerPose();
            FailureHasNoChangesInventory();
            PreparedPlanUsesOriginal();
            OriginalAliasCannotAcknowledgeStaleProposal();
            ChangesAreImmutable();
            CandidateCopiesStable();
            DeliberateShortContract();
            ContactOnlyPermissionInsufficient();
        }
        private static void SameField(LabProject before,LabProject after,string field)
        {
            using(var first=JsonDocument.Parse(ProjectPublicationPlan.Encode(before)))
            using(var second=JsonDocument.Parse(ProjectPublicationPlan.Encode(after)))
                Check(first.RootElement.GetProperty(field).GetRawText()==second.RootElement.GetProperty(field).GetRawText(),
                    "native insertion preserves unrelated canonical section: "+field);
        }
        private static void MetadataPreserved()
        {
            var source=NativeSource();
            source.Title="custom named native workspace";
            source.AppVersion="owner-version";
            var candidate=NativePrepared(source).Candidate();
            Check(candidate.Title==source.Title&&candidate.AppVersion==source.AppVersion,"native insertion cannot replace project metadata with fixture defaults");
            SameField(source,candidate,"components");
        }
        private static void AmbientPreserved()
        {
            var source=NativeSource();
            source.AmbientCelsius=32.5;
            var candidate=NativePrepared(source).Candidate();
            Near(candidate.AmbientCelsius,32.5,"native insertion preserves configured physical ambient");
            SameField(source,candidate,"values");
        }
        private static void ProbePreserved()
        {
            var source=NativeSource();
            source.ProbeLoading="RealisticButExcluded";
            var candidate=NativePrepared(source).Candidate();
            Check(candidate.ProbeLoading==source.ProbeLoading,"native insertion does not change measurement-loading policy");
            SameField(source,candidate,"scope");
        }
        private static void LayoutPreserved()
        {
            var source=NativeSource();
            Check(source.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored independent instrument layout valid");
            var candidate=NativePrepared(source).Candidate();
            SameField(source,candidate,"instrumentLayout");
            SameField(source,candidate,"dcSupply");
            SameField(source,candidate,"generator");
        }
        private static void UnconnectedTerminalsGetIndependentNodes()
        {
            var source=NativeSource();
            var candidate=NativePrepared(source).Candidate();
            var nodes=new System.Collections.Generic.HashSet<NetId>();
            foreach(var terminal in source.Graph.Component(Owner).Pins)
            {
                var pin=PinId.Of(Owner,terminal.Name);
                Check(source.Graph.NetOf(pin).IsEmpty,"unconnected insertion fixture starts without logical nodes");
                var node=candidate.Graph.NetOf(pin);
                Check(!node.IsEmpty&&candidate.Graph.Net(node)!=null,"first insertion creates a saved terminal node");
                Check(nodes.Add(node),"first insertion never merges distinct pins into an ideal shared net");
                Check(candidate.BreadboardSeats.TryGet(pin,out _),"new terminal node has its explicit actual contact");
            }
        }
        private static void ExistingLogicalNodesArePreserved()
        {
            var source=NativeSource();
            foreach(var terminal in source.Graph.Component(Owner).Pins)
            {
                var pin=PinId.Of(Owner,terminal.Name);
                var net=new NetId("insertion.regression."+pin.Value);
                source.Graph.AddNet(net,false);
                source.Graph.Connect(pin,net);
            }
            var candidate=NativePrepared(source).Candidate();
            foreach(var terminal in source.Graph.Component(Owner).Pins)
            {
                var pin=PinId.Of(Owner,terminal.Name);
                Check(source.Graph.NetOf(pin)==candidate.Graph.NetOf(pin),"insertion preserves explicit pre-existing logical node identity");
            }
        }
        private static void SavedStateInvalidated()
        {
            var source=NativeSource();
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("c1.v"),.75);
            source.State.ModelVersions["resistor.metal-film"]=1;
            var candidate=NativePrepared(source).Candidate();
            Check(candidate.State==null,"native insertion invalidates the old topology snapshot");
            Check(source.State!=null&&source.State.TryGet(new StateVariableId("c1.v"),out var saved)&&saved==.75,
                "preparation leaves the authoritative saved snapshot untouched");
            var publication=NativePrepared(source).Publication();
            Check(publication.MatchesBefore(source),"saved-state invalidation retains the exact Undo precondition");
            Check(publication.MatchesAfter(candidate),"saved-state invalidation is included in publication evidence");
            using(var document=JsonDocument.Parse(candidate.ToJson()))
                Check(!document.RootElement.GetProperty("modelVersions").EnumerateObject().Any(),
                    "discarding obsolete saved state also discards its model compatibility tags");
            var second=NativePrepared(source).Candidate();
            Check(second.State==null,"each independent candidate invalidates stale saved state");
            Check(source.State.ModelVersions["resistor.metal-film"]==1,
                "candidate invalidation never mutates the source snapshot model versions");
        }
        private static void RefusedInsertionKeepsSavedState()
        {
            var source=NativeSource();
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("c1.v"),.75);
            string before=ProjectPublicationPlan.Encode(source);
            var refused=NativeProjectInsertion.Prepare(source,Owner,new Placement(.3,.3,.03,0));
            Check(!refused.Ready,"off-board insertion with saved state is refused");
            Check(ProjectPublicationPlan.Encode(source)==before,
                "refused insertion preserves the complete authoritative saved document");
            Check(refused.Changes==null,"refusal does not advertise a state invalidation as a published edit");
            Invalid(()=>refused.Candidate(),"refusal cannot expose an invalidated partial candidate");
        }
        private static void CandidateCannotRestoreSavedState()
        {
            var source=NativeSource();
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("c1.v"),.75);
            var prepared=NativePrepared(source);
            string before=ProjectPublicationPlan.Encode(source);
            var exported=prepared.Candidate();
            exported.State=new StateSnapshot();
            exported.State.Set(new StateVariableId("c1.v"),12);
            Check(prepared.Candidate().State==null,
                "caller cannot restore stale runtime state into the private accepted candidate");
            Check(!prepared.Publication().MatchesAfter(exported),
                "publication rejects a candidate whose runtime state was reintroduced");
            Check(ProjectPublicationPlan.Encode(source)==before,
                "exported candidate mutation cannot change the Undo source");
        }
        private static void OtherOwnerPreserved()
        {
            var source=MixedBodyFixture.AddNative(NativeSource(),Other,new Placement(-.2,-.2,.03,0));
            var candidate=NativePrepared(source).Candidate();
            Check(candidate.Placements.TryGet(Other,out var pose)&&pose.X==-.2,"native insertion does not shift another native obstacle to fit");
            Check(candidate.Graph.Component(Other).Definition==source.Graph.Component(Other).Definition,"native insertion does not replace another component definition");
        }
        private static void RetainedConstructionPreserved()
        {
            var source=ProjectPhysicalEdits.Add(NativeSource(),Other,Primitive().WithCarrier(),new Placement(-.2,-.2,.03,0),"R2");
            string construction=Bytes(source.PhysicalParts.Require(Other));
            var prepared=NativePrepared(source);
            Check(prepared.Ready&&prepared.BodyReview.CheckedRetainedOwners==1,"mixed native insertion actually reviews retained obstacle");
            Check(Bytes(prepared.Candidate().PhysicalParts.Require(Other))==construction,"native insertion cannot rewrite retained original construction");
            SameField(source,prepared.Candidate(),"physicalNetwork");
        }
        private static void UnknownCoverageNotLost()
        {
            var source=MixedBodyFixture.Unknown(NativeSource());
            source=ProjectPhysicalEdits.Add(source,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var prepared=NativePrepared(source);
            Check(prepared.Ready&&!prepared.BodyReview.Complete,"known-body insertion permission remains explicitly incomplete with unsupported native geometry");
            Check(prepared.BodyReview.Unresolved.Single().Owner.Value=="native.unknown","unknown owner attributed without substitute cube");
        }
        private static void NoUnexpectedSection()
        {
            var prepared=NativePrepared(NativeSource());
            prepared.Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats"});
            Check(!prepared.Changes.HasUnknownSectionChange,"normal native insertion changes no unclassified document section");
        }
        private static void SnapPoseNotPointerPose()
        {
            var source=NativeSource();
            var pointer=new Placement(0,.005,.003,0);
            var prepared=NativeProjectInsertion.Prepare(source,Owner,pointer);
            var candidate=prepared.Candidate();
            Check(candidate.Placements.TryGet(Owner,out var actual)&&actual.Equals(prepared.Plan.Placement),"candidate stores accepted snap pose, not lifted preview pose");
            Check(prepared.Changes.ChangedPlacements.Contains(Owner.Value),"snap placement attributed to actual owner");
        }
        private static void FailureHasNoChangesInventory()
        {
            var prepared=NativeProjectInsertion.Prepare(NativeSource(),Owner,new Placement(.3,.3,.03,0));
            Check(!prepared.Ready&&prepared.Changes==null,"failed preparation cannot expose a partial change inventory as accepted candidate evidence");
            Invalid(()=>prepared.Publication(),"failed native operation cannot be prepared for publication");
        }
        private static void PreparedPlanUsesOriginal()
        {
            var source=NativeSource();
            var prepared=NativePrepared(source);
            var plan=prepared.Publication();
            Check(plan.MatchesBefore(source)&&plan.MatchesAfter(prepared.Candidate()),"native publication binds original and complete staged candidate exactly");
            Check(plan.InspectChanges().Sections.Count==prepared.Changes.Sections.Count,"publication and native preparation agree on changed section count");
        }
        private static void OriginalAliasCannotAcknowledgeStaleProposal()
        {
            var source=NativeSource();
            var prepared=NativePrepared(source);
            source.Title="changed after preparation";
            Check(!prepared.Publication().MatchesBefore(source),"later caller mutation cannot rewrite frozen insertion precondition");
        }
        private static void ChangesAreImmutable()
        {
            var prepared=NativePrepared(NativeSource());
            var changes=(System.Collections.Generic.IList<ProjectDocumentSectionChange>)prepared.Changes.Sections;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>changes.Clear(),"native operation contract evidence immutable");
        }
        private static void CandidateCopiesStable()
        {
            var prepared=NativePrepared(NativeSource());
            string expected=prepared.Candidate().ToJson();
            var copy=prepared.Candidate();
            copy.Title="changed returned clone";
            copy.BreadboardSeats.RemoveComponent(Owner);
            Check(prepared.Candidate().ToJson()==expected,"candidate access cannot delete captured contacts or rewrite metadata");
        }
        private static void DeliberateShortContract()
        {
            var source=NativeSource();
            var prepared=NativeProjectInsertion.Prepare(source,Owner,new Placement(0,.00889,.003,Math.PI*.5),true);
            Check(prepared.Ready&&prepared.Plan.ShuntsComponent,"explicit deliberate short candidate available");
            prepared.Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats"});
            SameField(source,prepared.Candidate(),"physicalNetwork");
        }
        private static void ContactOnlyPermissionInsufficient()
        {
            var prepared=NativePrepared(NativeSource());
            Reject(()=>prepared.Changes.RequireOnlySections(new[] {"breadboardSeats"}),"insertion includes terminal nets and mechanical pose, not contacts alone");
        }
    }
}
