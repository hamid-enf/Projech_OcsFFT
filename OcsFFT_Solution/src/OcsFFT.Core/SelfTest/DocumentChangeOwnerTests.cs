using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DocumentChangeOwnerTests
    {
        public static void Run()
        {
            Identical();
            Copied();
            PlacementOnly();
            PlacementDeletion();
            AddedOwner();
            RemovedOwner();
            RenameOwner();
            RenameNotMovement();
            AddedNativeValue();
            ChangedNativeValue();
            BoardMovement();
            CarrierAttachment();
            StableOrdering();
            ReadOnlyOwners();
            ReadOnlySections();
            SourceIsolation();
            NullArguments();
            PlanInventory();
        }
        private static void Identical()
        {
            var source=Project(Primitive());
            var changes=ProjectDocumentChangeInventory.Inspect(source,source);
            Check(!changes.HasChanges&&changes.Sections.Count==0,"identical document no changed sections");
            Check(!changes.RequiresFreshRuntimeAcceptance,"unchanged record inventory requests no fresh acceptance");
            Check(!changes.OnlyPlacementRecordsChanged,"empty diff not mislabeled placement edit");
            Check(changes.AddedOwners.Count==0&&changes.RemovedOwners.Count==0,"no fabricated owner transitions");
        }
        private static void Copied()
        {
            var source=Project(Primitive());
            var changes=ProjectDocumentChangeInventory.Inspect(source,ProjectPhysicalEdits.Copy(source));
            Check(!changes.HasChanges,"strict reopened copy canonically equivalent");
            Check(changes.ChangedPlacements.Count==0&&changes.ChangedValueRecords.Count==0,"copy no fabricated movement/value edit");
        }
        private static void PlacementOnly()
        {
            var source=Project(Primitive());
            var changes=ProjectDocumentChangeInventory.Inspect(source,Moved(source));
            Check(changes.OnlyPlacementRecordsChanged,"rigid free record movement is placement-only inventory");
            Check(changes.ChangedPlacements.SequenceEqual(new[] {Owner.Value}),"exact moved owner recorded");
            Check(!changes.LogicalGraphRecordsChanged,"movement does not alter serialized logical graph");
            Check(changes.RequiresFreshRuntimeAcceptance,"movement record alone is not permission to reuse accepted runtime");
        }
        private static void PlacementDeletion()
        {
            var source=MixedBodyFixture.AddNative(new LabProject(),Other,new Placement());
            var next=ProjectPhysicalEdits.Copy(source);
            next.Placements.Remove(Other);
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.ChangedPlacements.Contains(Other.Value),"deleted placement included in changed map keys");
            Check(changes.RemovedOwners.Count==0,"placement deletion not confused with graph owner deletion");
        }
        private static void AddedOwner()
        {
            var source=Project(Primitive());
            var next=MixedBodyFixture.AddRetained(source,"added.owner",new Placement(-.2,-.2,.03,0));
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.AddedOwners.SequenceEqual(new[] {"added.owner"}),"new graph owner explicitly inventoried");
            Check(changes.LogicalGraphRecordsChanged,"new owner changes logical graph records");
            Check(changes.ChangedPlacements.Contains("added.owner"),"new owner placement included");
            Check(changes.Sections.Any(s=>s.Name=="physicalNetwork"),"new retained owner construction section included");
        }
        private static void RemovedOwner()
        {
            var source=Project(Primitive());
            var next=ProjectPhysicalEdits.Remove(source,Owner);
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.RemovedOwners.SequenceEqual(new[] {Owner.Value}),"removed actual owner inventoried");
            Check(changes.AddedOwners.Count==0,"deletion does not fabricate replacement owner");
            Check(changes.ChangedPlacements.Contains(Owner.Value),"removed owner placement tracked");
        }
        private static void RenameOwner()
        {
            var source=Project(Primitive());
            var next=ProjectPhysicalEdits.Copy(source);
            next.Graph.Component(Owner).Reference="new visible name";
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.ChangedOwnerRecords.SequenceEqual(new[] {Owner.Value}),"reference rename is owner-record change");
            Check(changes.AddedOwners.Count==0&&changes.RemovedOwners.Count==0,"reference rename retains actual owner identity");
        }
        private static void RenameNotMovement()
        {
            var source=Project(Primitive());
            var next=ProjectPhysicalEdits.Copy(source);
            next.Graph.Component(Owner).Reference="renamed";
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(!changes.OnlyPlacementRecordsChanged&&changes.ChangedPlacements.Count==0,"label rename not inferred as physical movement");
            Check(changes.LogicalGraphRecordsChanged,"logical graph record changed conservatively includes display reference");
        }
        private static void AddedNativeValue()
        {
            var source=new LabProject();
            var next=MixedBodyFixture.AddNative(source,Other,new Placement());
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.ChangedValueRecords.Contains(Other.Value),"added native configured value key inventoried");
            Check(changes.Sections.Any(s=>s.Kind==ProjectDocumentSectionKind.Parameter),"native parameter section explicitly classified");
        }
        private static void ChangedNativeValue()
        {
            var source=MixedBodyFixture.AddNative(new LabProject(),Other,new Placement());
            var next=ProjectPhysicalEdits.Copy(source);
            next.Values.TryGet(Other,out var value);
            next.Values.Set(Other,new PartValue(ParameterSpec.Exact("R","ohm",2200,CoupledBoundaryFixture.Evidence),
                value.Source,value.SeriesResistance,value.Passive,value.SourceDefinition,value.Junction,value.Magnetic,value.Potentiometer));
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.ChangedValueRecords.SequenceEqual(new[] {Other.Value}),"changed native value attributed to actual owner");
            Check(changes.ChangedOwnerRecords.Count==0,"value edit not graph owner-definition edit");
        }
        private static void BoardMovement()
        {
            var source=Project(Primitive());
            var next=ProjectPhysicalEdits.Copy(source);
            Board(next).SetPlacement(new Placement(.02,.03,0,.4));
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.Sections.Any(s=>s.Name=="breadboards"&&s.Kind==ProjectDocumentSectionKind.Board),"board pose record change classified");
            Check(changes.ChangedPlacements.Count==0,"unmounted component not moved by board record inspection");
        }
        private static void CarrierAttachment()
        {
            var source=Project(Primitive());
            var next=PhysicalCarrierPlacement.Attach(source,Owner);
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.Sections.Any(s=>s.Kind==ProjectDocumentSectionKind.PhysicalConstruction),"separate carrier change retained physical record inventory");
            Check(changes.ChangedOwnerRecords.Count==0,"carrier does not replace original graph component identity");
        }
        private static void StableOrdering()
        {
            var source=Project(Primitive());
            var next=MixedBodyFixture.AddRetained(source,"z.owner",new Placement(-.2,-.2,.03,0));
            next=MixedBodyFixture.AddRetained(next,"a.owner",new Placement(-.1,-.2,.03,0));
            var changes=ProjectDocumentChangeInventory.Inspect(source,next);
            Check(changes.AddedOwners.SequenceEqual(new[] {"a.owner","z.owner"}),"owner changes stable ordinal order");
            Check(changes.Sections.Select(s=>s.Name).SequenceEqual(changes.Sections.Select(s=>s.Name).OrderBy(n=>n,StringComparer.Ordinal)),"section changes stable ordinal order");
        }
        private static void ReadOnlyOwners()
        {
            var source=Project(Primitive());
            var changes=ProjectDocumentChangeInventory.Inspect(source,ProjectPhysicalEdits.Remove(source,Owner));
            var names=(System.Collections.Generic.IList<string>)changes.RemovedOwners;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>names.Clear(),"inventory owner collection immutable");
        }
        private static void ReadOnlySections()
        {
            var source=Project(Primitive());
            var changes=ProjectDocumentChangeInventory.Inspect(source,Moved(source));
            var sections=(System.Collections.Generic.IList<ProjectDocumentSectionChange>)changes.Sections;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>sections.Clear(),"section change collection immutable");
        }
        private static void SourceIsolation()
        {
            var source=Project(Primitive());
            string before=source.ToJson();
            var next=Moved(source);
            string after=next.ToJson();
            ProjectDocumentChangeInventory.Inspect(source,next).Describe();
            Check(source.ToJson()==before&&next.ToJson()==after,"inspection edits neither endpoint");
        }
        private static void NullArguments()
        {
            var source=Project(Primitive());
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentChangeInventory.Inspect(null,source),"null original inventory source");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentChangeInventory.Inspect(source,null),"null candidate inventory source");
        }
        private static void PlanInventory()
        {
            var workspace=new Workspace();
            var plan=workspace.Plan();
            var changes=plan.InspectChanges();
            Check(changes.OnlyPlacementRecordsChanged,"publication plan exposes exact frozen endpoint change inventory");
            Equal(plan.Before(),workspace.Current,"inventory request cannot mutate plan before snapshot");
        }
    }
}
