using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardMixedHistoryTests
    {
        public static void Run()
        {
            ValueThenBoard();
            BoardThenValue();
            InstrumentThenBoard();
            BoardThenInstrument();
            CarrierConstructionSurvives();
            ConsecutiveBoardMoves();
            NoOpAfterUndo();
        }
        private static void ValueThenBoard()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply("coefficient edit",workspace.Read(),p=>
            {
                var next=ProjectPhysicalEdits.Copy(p);
                next.Values.Set(Owner,WorkbenchCommandFixture.Resistor(2200));
                return next;
            },workspace.Read,workspace.Publish).RequireAccepted();
            var valued=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Near(WorkbenchCommandFixture.Value(workspace.Current).Primary.Typ,2200,"board movement retains earlier authored coefficient");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,valued,"Undo board restores value-edited source with original seating");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores original coefficient and board");
        }
        private static void BoardThenValue()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var moved=workspace.Read();
            journal.Apply("later coefficient edit",workspace.Read(),p=>
            {
                var next=ProjectPhysicalEdits.Copy(p);
                next.Values.Set(Owner,WorkbenchCommandFixture.Resistor(3300));
                return next;
            },workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"later coefficient edit preserves earlier board placement");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,moved,"Undo coefficient retains moved board and exact transformed owner");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo reverses board assembly operation");
        }
        private static void InstrumentThenBoard()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            InstrumentMotionFixture.Apply(journal,workspace).RequireAccepted();
            var instrumentMoved=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y("$scope"),.4,"board movement retains earlier external instrument pose");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,instrumentMoved,"Undo board restores instrument-moved source exactly");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo instrument after board Undo restores initial complete source");
        }
        private static void BoardThenInstrument()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var moved=workspace.Read();
            InstrumentMotionFixture.Apply(journal,workspace).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"external instrument movement does not shift accepted board");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,moved,"Undo instrument retains earlier moved board assembly");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second mixed Undo restores original board and instrument layout");
            Check(journal.RedoCount==2,"mixed Undo exposes two distinct document redo commands");
        }
        private static void CarrierConstructionSurvives()
        {
            var source=Retained();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var construction=CarrierBoundaryFixture.Bytes(source.PhysicalParts.Require(Owner));
            Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var moved=workspace.Read();
            InstrumentMotionFixture.Apply(journal,workspace).RequireAccepted();
            Check(CarrierBoundaryFixture.Bytes(workspace.Current.PhysicalParts.Require(Owner))==construction,"mixed body/layout history preserves retained original construction");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,moved,"instrument Undo preserves original carrier's moved headers");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"board Undo restores original carrier seat and law together");
        }
        private static void ConsecutiveBoardMoves()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var first=workspace.Read();
            Apply(journal,workspace,.02,.03,-.2).RequireAccepted();
            var second=workspace.Read();
            Check(journal.UndoCount==2,"two completed board gestures create two entries, not one per pointer or component");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,first,"Undo second gesture restores exact intermediate route/board frame");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo first gesture restores exact original frame");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,second,"two Redo operations replay exact frozen candidate chain");
        }
        private static void NoOpAfterUndo()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            int publications=workspace.Publications;
            var drag=Drag(workspace.Read());
            Move(drag);
            drag.Propose(Frame(),400,300);
            var plan=drag.Prepare(workspace.Read());
            journal.Apply(plan.Label,workspace.Read(),p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.RedoCount==1,"round-trip board preview after Undo preserves redo branch");
            Check(workspace.Publications==publications,"round-trip no-op after Undo invokes no adoption callback");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"original redo remains executable after round-trip preview");
        }
    }
}
