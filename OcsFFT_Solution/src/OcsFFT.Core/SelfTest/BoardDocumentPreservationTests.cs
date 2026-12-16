using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardDocumentPreservationTests
    {
        public static void Run()
        {
            SavedState();
            Metadata();
            PhysicalConstruction();
            BoardProfile();
            UnknownOwners();
            OnlyAllowedSections();
            UndoSavedState();
            StateEditMakesDragStale();
            NoPresentationOnlyShortcut();
        }
        private static LabProject WithState()
        {
            var source=Native();
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("c1.v"),.75);
            source.State.ModelVersions["resistor.metal-film"]=1;
            return ProjectPhysicalEdits.Copy(source);
        }
        private static void SavedState()
        {
            var source=WithState();
            var draft=Draft(source);
            var next=draft.Candidate();
            Check(next.State!=null,"rigid board movement does not masquerade as topology invalidation");
            Check(next.State.TryGet(new StateVariableId("c1.v"),out var value)&&value==.75,"rigid board movement preserves authored saved state value");
            Check(next.State.ModelVersions["resistor.metal-film"]==1,"rigid board movement preserves saved model compatibility");
            SameSection(source,next,"state");
            SameSection(source,next,"modelVersions");
            Check(source.State.TryGet(new StateVariableId("c1.v"),out value)&&value==.75,"private draft does not mutate source state");
        }
        private static void Metadata()
        {
            var source=Native();
            source.Title="Custom board with named experiment";
            source.AppVersion="owner-authored-version";
            source.AmbientCelsius=31;
            var next=Draft(source).Candidate();
            Check(next.Title==source.Title,"board motion preserves project title");
            Check(next.AppVersion==source.AppVersion,"board motion preserves document app-version metadata");
            Near(next.AmbientCelsius,31,"board motion preserves ambient temperature");
            SameSection(source,next,"probeLoading");
            SameSection(source,next,"automaticCableMode");
            SameSection(source,next,"instrumentLayout");
        }
        private static void PhysicalConstruction()
        {
            var source=Retained();
            var next=Draft(source,.08,-.04,.63).Candidate();
            SameSection(source,next,"physicalNetwork");
            SameSection(source,next,"values");
            Check(next.PhysicalParts.Require(Owner).Pins.Count==source.PhysicalParts.Require(Owner).Pins.Count,"all retained original terminals remain present");
            Check(CarrierBoundaryFixture.Bytes(next.PhysicalParts.Require(Owner))==CarrierBoundaryFixture.Bytes(source.PhysicalParts.Require(Owner)),"board motion does not replace retained internal physical law or exterior construction");
            Check(next.PhysicalParts.Require(Owner).Carrier.Columns==source.PhysicalParts.Require(Owner).Carrier.Columns,"board motion retains selected DIP carrier dimensions");
        }
        private static void BoardProfile()
        {
            var source=Native();
            Board(source).Rename("Owner selected substrate");
            var next=Draft(source).Candidate();
            Check(Board(next).Id==Board(source).Id,"motion retains exact board identity");
            Check(Board(next).Name=="Owner selected substrate","motion preserves custom board display name");
            Check(Board(next).DefinitionId==Board(source).DefinitionId,"motion preserves geometry definition identity");
            Near(Board(next).Definition.PitchM,Board(source).Definition.PitchM,"motion does not stretch hole lattice");
            Near(Board(next).ElectricalProfile.ContactResistance.Typ,Board(source).ElectricalProfile.ContactResistance.Typ,"motion retains selected contact resistance");
            Near(Board(next).ElectricalProfile.CopperResistancePerPitch.Typ,Board(source).ElectricalProfile.CopperResistancePerPitch.Typ,"motion retains selected copper resistance");
            Check(Board(next).ElectricalProfile.RailSecondSegmentStartsAtColumn==Board(source).ElectricalProfile.RailSecondSegmentStartsAtColumn,"motion retains authored rail split");
            Near(Board(next).Definition.WidthM,Board(source).Definition.WidthM,"motion does not resize board to make fit");
        }
        private static void UnknownOwners()
        {
            var source=MixedBodyFixture.Unknown(Native());
            var unknown=new ComponentInstanceId("native.unknown");
            var next=Draft(source).Candidate();
            Check(next.Graph.Component(unknown)!=null,"unknown unrelated component is not silently dropped");
            Check(next.Graph.Component(unknown).Definition==source.Graph.Component(unknown).Definition,"unknown definition identity preserved");
            SamePose(Pose(next,unknown),Pose(source,unknown),"unmounted unknown component is not dragged by visual proximity");
            SameSection(source,next,"components");
            SameSection(source,next,"nets");
        }
        private static void OnlyAllowedSections()
        {
            var source=WithRoute(Legacy());
            var draft=Draft(source,.08,-.04,.63);
            draft.Changes.RequireOnlySections(new[] {"breadboards","placements","wireRoutes"});
            Check(!draft.Changes.HasUnknownSectionChange,"board motion changes no unclassified document section");
            Check(draft.Changes.AddedOwners.Count==0&&draft.Changes.RemovedOwners.Count==0,"board motion adds/removes no component identity");
            Check(draft.Changes.ChangedOwnerRecords.Count==0,"board motion does not rewrite component records");
            Check(draft.Changes.ChangedValueRecords.Count==0,"board motion does not rewrite parameter records");
            Check(!draft.Changes.LogicalGraphRecordsChanged,"board motion preserves logical graph records");
        }
        private static void UndoSavedState()
        {
            var source=WithState();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            Check(workspace.Current.State!=null,"published board movement retains saved state document");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo board transform restores exact saved-state source");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.State.TryGet(new StateVariableId("c1.v"),out var value)&&value==.75,"Redo board transform preserves same saved state value");
        }
        private static void StateEditMakesDragStale()
        {
            var source=WithState();
            var drag=Drag(source);
            Move(drag);
            source.State.Set(new StateVariableId("c1.v"),1.5);
            Check(!drag.Matches(source),"new saved state invalidates frozen complete board gesture baseline");
            Bad(()=>drag.Prepare(source),"board gesture cannot restore obsolete saved state");
            Check(source.State.TryGet(new StateVariableId("c1.v"),out var value)&&value==1.5,"stale gesture preserves newer accepted saved state");
        }
        private static void NoPresentationOnlyShortcut()
        {
            var source=Native();
            var next=Draft(source).Candidate();
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,next,out var permission),"board/assembly motion cannot use instrumentLayout-only host shortcut");
            Check(permission==null,"board transform receives no permission to omit placement adoption");
            Check(Draft(Empty()).Changes.Sections.Count==1,"even empty board transform is a board section edit, not instrument-layout change");
        }
    }
}
