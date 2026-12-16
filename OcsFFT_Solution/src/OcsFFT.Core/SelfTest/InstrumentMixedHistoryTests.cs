using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentMixedHistoryTests
    {
        public static void Run()
        {
            ValueThenInstrument();
            InstrumentThenValue();
            NativeBodyThenInstrument();
            InstrumentThenNativeBody();
            RetainedBodyThenInstrument();
            OverlayThenInstrument();
            IndependentBodyRotations();
            PreviewAfterUndo();
        }
        private static void ValueThenInstrument()
        {
            var source=WorkbenchCommandFixture.Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply("resistor value",workspace.Read(),p=>
            {
                var next=ProjectPhysicalEdits.Copy(p);
                next.Values.Set(CarrierBoundaryFixture.Owner,WorkbenchCommandFixture.Resistor(2200));
                return next;
            },workspace.Read,workspace.Publish).RequireAccepted();
            var valued=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Near(WorkbenchCommandFixture.Value(workspace.Current).Primary.Typ,2200,"instrument movement retains earlier value edit");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,valued,"Undo instrument restores exact value-edited document");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo reverses earlier value edit");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(WorkbenchCommandFixture.Value(workspace.Current).Primary.Typ,2200,"mixed Redo retains authored resistance");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"mixed Redo restores body destination");
        }
        private static void InstrumentThenValue()
        {
            var source=WorkbenchCommandFixture.Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var layout=workspace.Read();
            journal.Apply("later resistor value",workspace.Read(),p=>
            {
                var next=ProjectPhysicalEdits.Copy(p);
                next.Values.Set(CarrierBoundaryFixture.Owner,WorkbenchCommandFixture.Resistor(3300));
                return next;
            },workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"value edit retains prior instrument layout");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,layout,"Undo later value edit preserves moved instrument");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores pre-instrument source");
        }
        private static void NativeBodyThenInstrument()
        {
            var source=DropFixture.Free();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply("native body move",workspace.Read(),p=>NativeBenchMotion.Prepare(p,
                CarrierBoundaryFixture.Owner,DropFixture.Bench(p)),workspace.Read,workspace.Publish).RequireAccepted();
            var nativeMoved=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Check(workspace.Current.Placements.TryGet(CarrierBoundaryFixture.Owner,out var pose),"mixed native/instrument result has native pose");
            Near(pose.X,.23,"instrument move retains accepted native body X");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,nativeMoved,"Undo instrument restores exact native-moved source");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo native body after instrument Undo restores original source");
        }
        private static void InstrumentThenNativeBody()
        {
            var source=DropFixture.Free();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var instrumentMoved=workspace.Read();
            journal.Apply("later native move",workspace.Read(),p=>NativeBenchMotion.Prepare(p,
                CarrierBoundaryFixture.Owner,DropFixture.Bench(p)),workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"native move retains moved instrument");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,instrumentMoved,"Undo native move keeps earlier body layout");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo instrument returns original mixed document");
        }
        private static void RetainedBodyThenInstrument()
        {
            var source=CarrierBoundaryFixture.Project(CarrierBoundaryFixture.Primitive());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            PublicationFixture.Apply(journal,workspace,"retained body move",.01).RequireAccepted();
            var retainedMoved=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Check(workspace.Current.PhysicalParts.TryGet(CarrierBoundaryFixture.Owner,out _),"instrument movement retains original physical construction");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,retainedMoved,"instrument Undo restores exact retained-moved document");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second mixed Undo restores original retained placement");
        }
        private static void OverlayThenInstrument()
        {
            var source=DropFixture.Overlay();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply("overlay move",workspace.Read(),p=>MeasurementOverlayMotion.Nudge(p,
                DropFixture.Probe,.01,.02).After(),workspace.Read,workspace.Publish).RequireAccepted();
            var overlayMoved=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,overlayMoved,"instrument Undo preserves earlier presentation-only overlay movement");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second presentation Undo restores original overlay and instrument layout");
            Check(journal.RedoCount==2,"mixed presentation history exposes two distinct redo commands");
        }
        private static void IndependentBodyRotations()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            foreach(string id in Instruments)
                journal.Apply("turn "+id,workspace.Read(),p=>BenchInstrumentMotion.Rotate(p,id,180).After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==3,"three instrument body turns are three commands");
            foreach(string id in Instruments) Near(workspace.Current.InstrumentLayout.Angle(id),180,"each independent body turn is retained");
            for(int i=0;i<3;i++) journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"three Undo operations restore original body headings and complete document");
            Check(journal.RedoCount==3,"all three independent body turns remain redoable");
        }
        private static void PreviewAfterUndo()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var source=workspace.Read();
            var drag=Drag(source);
            MoveClear(drag,source);
            drag.Cancel();
            Check(journal.RedoCount==1,"cancelled preview after Undo preserves redo branch");
            Check(journal.Matches(workspace.Read()),"cancelled preview after Undo leaves authoritative history aligned");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"previous destination still redoable after cancelled preview");
        }
    }
}
