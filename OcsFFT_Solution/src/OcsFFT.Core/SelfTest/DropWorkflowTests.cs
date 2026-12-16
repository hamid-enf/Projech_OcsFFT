using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DropWorkflowTests
    {
        public static void Run()
        {
            NativeOverlayDatumUndo();
            PotDropShaftOverlayUndo();
            CancelBetweenRealEdits();
            BadDatumDropPreservesEarlierHistory();
            PreviewUsesFrozenGraph();
            DeclinedShortThenValidDrop();
        }
        private static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal, Workspace workspace, ProjectPublicationPlan plan)
        {
            return journal.Apply(plan.Label, plan.Before(), p => plan.After(), workspace.Read, workspace.Publish);
        }
        private static LabProject Scene()
        {
            var source = MixedBodyFixture.AddNative(Overlay(), Owner, new Placement(.2, .1, .03, 0));
            return Reference(source, "datum.drag", 45, 4).After();
        }
        private static void NativeOverlayDatumUndo()
        {
            var source = Scene();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var native = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Apply(journal, workspace, Accept(native, source)).RequireAccepted();
            var seated = workspace.Read();
            Apply(journal, workspace, MeasurementOverlayMotion.Nudge(seated, Probe, .01, 0)).RequireAccepted();
            var movedOverlay = workspace.Read();
            var datum = ReferenceMarkerDrop.Prepare(movedOverlay, DatumOwner, Board(movedOverlay).Id, DatumTarget(movedOverlay, 48, 4));
            Apply(journal, workspace, datum.Authorize(movedOverlay)).RequireAccepted();
            var accepted = workspace.Read();
            Check(journal.UndoCount == 3, "native drop, overlay move and datum rehome form three ordinary history actions");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, movedOverlay, "datum undo preserves earlier overlay and native insertion");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, seated, "overlay undo preserves earlier native insertion");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "native undo still restores original complete mixed scene");
            for(int i = 0; i < 3; i++) journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "mixed-scene redo restores exact frozen terminal maps and glyph poses");
        }
        private static void PotDropShaftOverlayUndo()
        {
            var source = MixedBodyFixture.AddNative(Overlay(), Owner, new Placement(.2, .1, .03, 0),
                PartLibrary.Find(new ComponentDefinitionId("potentiometer.rotary.educational")));
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            journal.Apply("Pot shaft", source, p => WorkbenchPotentiometerEdit.Prepare(p, Owner, 1), workspace.Read, workspace.Publish).RequireAccepted();
            var adjusted = workspace.Read();
            Apply(journal, workspace, Accept(NativeDropDraft.Prepare(adjusted, Owner, Destination(adjusted)), adjusted)).RequireAccepted();
            var seated = workspace.Read();
            Apply(journal, workspace, MeasurementOverlayMotion.Rotate(seated, Probe, .5)).RequireAccepted();
            Check(journal.UndoCount == 3, "shaft/drop/measurement-overlay edits do not reset each other's journal baseline");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, seated, "overlay undo preserves adjusted seated pot");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, adjusted, "pot drop undo retains pre-existing shaft setting");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "third undo still restores original manual shaft and measurement document");
        }
        private static void CancelBetweenRealEdits()
        {
            var source = Scene();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Apply(journal, workspace, MeasurementOverlayMotion.Nudge(source, Probe, .01, 0)).RequireAccepted();
            var current = workspace.Read();
            var cancelled = NativeDropDraft.Prepare(current, Owner, Destination(current)).Authorize(current, NativeDropDecision.KeepOriginal);
            Apply(journal, workspace, cancelled).RequireAccepted();
            Check(journal.UndoCount == 1, "cancelled native review creates no action between real mixed-scene edits");
            Apply(journal, workspace, MeasurementOverlayMotion.Rotate(workspace.Read(), Probe, .4)).RequireAccepted();
            Check(journal.UndoCount == 2, "later real overlay rotation remains separate intentional action");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, current, "undo skips cancelled review and returns to preceding real document");
        }
        private static void BadDatumDropPreservesEarlierHistory()
        {
            var source = Scene();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Apply(journal, workspace, MeasurementOverlayMotion.Nudge(source, Probe, .01, 0)).RequireAccepted();
            var current = workspace.Read();
            Reject(() => ReferenceMarkerDrop.Prepare(current, DatumOwner, Board(current).Id, new Placement(.4, .3, .004, 0)), "invalid datum bench drop inside mixed workflow");
            Check(journal.UndoCount == 1, "invalid datum drop does not erase earlier measurement overlay undo");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "earlier real edit remains undoable after invalid datum release");
        }
        private static void PreviewUsesFrozenGraph()
        {
            var source = Scene();
            var session = new GlyphDragSession(source, Probe);
            var datum = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source, 48, 4));
            var newer = datum.Authorize(source).After();
            Check(!session.Matches(newer), "moving unrelated actual datum invalidates earlier measurement drag baseline");
            Reject(() => session.Prepare(newer), "old glyph drag cannot restore old physical reference placement during unrelated newer edit");
            Check(Contact(newer, DatumOwner).Equals(Hole(newer, 48, 4)), "stale glyph refusal keeps newer actual datum contact");
        }
        private static void DeclinedShortThenValidDrop()
        {
            var source = Free("capacitor.ceramic.x7r");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var shortDraft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            Apply(journal, workspace, shortDraft.Authorize(source, NativeDropDecision.KeepOriginal)).RequireAccepted();
            Check(journal.UndoCount == 0, "declined deliberate short does not start false edit history");
            var ordinary = NativeDropDraft.Prepare(workspace.Read(), Owner, Destination(workspace.Current));
            Apply(journal, workspace, Accept(ordinary, workspace.Read())).RequireAccepted();
            Check(journal.UndoCount == 1 && workspace.Current.BreadboardSeats.ContainsOwner(Owner), "later ordinary independent-copper drop succeeds as one explicit action");
        }
    }
}
