using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardNativeFamilyTests
    {
        public static void Run()
        {
            NativeFamilies();
            ExternalLeadAgreement();
            PotentiometerShaftPreserved();
            CarrierVariants();
            FamilyUndo();
            FamilyDragCancel();
        }
        private static readonly string[] Definitions={"resistor.metal-film","capacitor.ceramic.x7r","led.red.generic",
            "potentiometer.rotary.educational","potentiometer.slide.educational","potentiometer.trimmer.educational"};
        private static LabProject Seated(string definition)
        {
            var source=DropFixture.Free(definition);
            var insertion=NativeProjectInsertion.Prepare(source,Owner,DropFixture.Destination(source));
            Check(insertion.Ready,"native family fixture has compatible actual insertion: "+definition);
            return insertion.Candidate();
        }
        private static void NativeFamilies()
        {
            foreach(string definition in Definitions)
            {
                var source=Seated(definition);
                var next=Draft(source,.08,-.04,.63).Candidate();
                Check(next.Graph.Component(Owner).Definition.Value==definition,"board transform retains native family definition: "+definition);
                Check(!next.PhysicalParts.TryGet(Owner,out _),"board transform preserves compatible native option, not automatic DIP conversion: "+definition);
                Check(next.Graph.Component(Owner).Pins.Count==source.Graph.Component(Owner).Pins.Count,"complete named terminal inventory retained: "+definition);
                Contacts(source,next);
                SameSection(source,next,"values");
                Check(LabProject.FromJson(next.ToJson()).Ok,"transformed family candidate strictly reopens: "+definition);
            }
        }
        private static void ExternalLeadAgreement()
        {
            foreach(string definition in Definitions)
            {
                var source=Seated(definition);
                var next=Draft(source,.08,-.04,.63).Candidate();
                var component=next.Graph.Component(Owner);
                var footprint=PartLibrary.Resolve(component,next.Values).Footprint;
                for(int index=0;index<component.Pins.Count;index++)
                {
                    var lead=NativeLeadGeometry.Create(component,footprint,Pose(next),index,next.BreadboardSeats,next.Breadboards);
                    Check(lead.Contact==NativeLeadContactDisplay.ActualSeat,"board-transformed exterior lead still reports actual aperture contact");
                    Check(next.BreadboardSeats.TryGet(lead.Pin,out var actual)&&actual.Equals(lead.Seat.Value),"external lead display and moved actual aperture retain exact same named contact");
                    Check(lead.Pin.Owner==Owner,"lead picking retains original component identity after board movement");
                }
            }
        }
        private static void PotentiometerShaftPreserved()
        {
            foreach(string definition in Definitions)
            {
                if(!definition.StartsWith("potentiometer.",StringComparison.Ordinal)) continue;
                var source=WorkbenchPotentiometerEdit.Prepare(Seated(definition),Owner,1,true);
                Check(WorkbenchPotentiometerEdit.TryPosition(source,Owner,out var before),"pot fixture exposes manual shaft position");
                var next=Draft(source,.08,-.04,.63).Candidate();
                Check(WorkbenchPotentiometerEdit.TryPosition(next,Owner,out var after),"board-transformed pot still exposes manual shaft control");
                Near(after,before,"board/body rotation is not potentiometer shaft adjustment");
                SameSection(source,next,"values");
                Contacts(source,next);
            }
        }
        private static void CarrierVariants()
        {
            foreach(var source in new[] {MountMotionFixture.SeatedPrimitive(),MountMotionFixture.SeatedIc()})
            {
                var original=CarrierBoundaryFixture.Bytes(source.PhysicalParts.Require(Owner));
                var next=Draft(source,.08,-.04,.63).Candidate();
                Check(next.PhysicalParts.Require(Owner).Carrier!=null,"retained package remains on its explicit separate carrier");
                Check(CarrierBoundaryFixture.Bytes(next.PhysicalParts.Require(Owner))==original,"board transform never substitutes exposed internal construction or different package variant");
                Contacts(source,next);
            }
        }
        private static void FamilyUndo()
        {
            foreach(string definition in new[] {"capacitor.ceramic.x7r","potentiometer.rotary.educational"})
            {
                var source=Seated(definition);
                var workspace=new PublicationFixture.Workspace(source);
                var journal=new ProjectPublicationJournal(source);
                Apply(journal,workspace).RequireAccepted();
                journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
                Same(workspace.Current,source,"Undo family board transform restores exact original native geometry and seats");
                journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
                Contacts(source,workspace.Current);
                Check(workspace.Current.Graph.Component(Owner).Definition.Value==definition,"Redo does not exchange native package variant");
            }
        }
        private static void FamilyDragCancel()
        {
            var source=Seated("capacitor.ceramic.x7r");
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            Move(drag);
            drag.Cancel();
            Same(source,saved,"cancelled family board preview preserves actual construction and terminal inventory");
            Check(drag.State==BoardDragState.Cancelled,"family cancellation closes one board gesture");
        }
    }
}
