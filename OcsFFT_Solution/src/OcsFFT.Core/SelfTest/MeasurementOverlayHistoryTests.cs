using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MeasurementOverlayHistoryTests
    {
        public static void Run()
        {
            MoveUndoRedo();
            RotateUndoRedo();
            NoOpRetainsRedo();
            EarlierNativeHistory();
            GlyphDragHistory();
            PublicationFailure();
            StalePlanReadback();
            ThreeStepHistory();
        }
        private static ProjectPublicationReceipt Publish(ProjectPublicationJournal journal, Workspace workspace, ProjectPublicationPlan plan)
        {
            return journal.Apply(plan.Label, plan.Before(), p => plan.After(), workspace.Read, workspace.Publish);
        }
        private static void MoveUndoRedo()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var plan = MeasurementOverlayMotion.Nudge(source, Probe, .01, .02);
            Publish(journal, workspace, plan).RequireAccepted();
            var accepted = workspace.Read();
            Check(journal.UndoCount == 1, "measurement overlay move has ordinary whole-document undo entry");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "measurement overlay undo restores pose without changing measured net");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "measurement overlay redo restores frozen moved pose");
        }
        private static void RotateUndoRedo()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Publish(journal, workspace, MeasurementOverlayMotion.Rotate(source, Probe, .5)).RequireAccepted();
            var accepted = workspace.Read();
            SameNets(source, accepted, Probe);
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "overlay heading undo preserves original measurement wiring");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "overlay heading redo uses exact rotated glyph candidate");
        }
        private static void NoOpRetainsRedo()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Publish(journal, workspace, MeasurementOverlayMotion.Nudge(source, Probe, .01, 0)).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            int publications = workspace.Publications;
            Is(Publish(journal, workspace, MeasurementOverlayMotion.Rotate(workspace.Read(), Probe, 2 * Math.PI)), ProjectPublicationOutcome.NoChange,
                "full overlay turn is a no-op journal operation");
            Check(journal.RedoCount == 1 && workspace.Publications == publications, "full glyph turn neither destroys redo nor republishes source");
        }
        private static void EarlierNativeHistory()
        {
            var source = MixedBodyFixture.AddNative(Overlay(), Owner, new Placement(.2, .1, .03, 0));
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var native = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Publish(journal, workspace, native.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop)).RequireAccepted();
            var moved = workspace.Read();
            Publish(journal, workspace, MeasurementOverlayMotion.Nudge(moved, Probe, .01, 0)).RequireAccepted();
            Check(journal.UndoCount == 2, "overlay move no longer bypasses or resets preceding physical document history");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, moved, "first undo removes overlay move while keeping earlier native bench movement");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "second undo still reaches preceding native source");
        }
        private static void GlyphDragHistory()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var session = new GlyphDragSession(source, Probe);
            session.ProposeOffset(.01, -.02);
            var plan = session.Prepare(source);
            Publish(journal, workspace, plan).RequireAccepted();
            Check(journal.UndoCount == 1 && session.State == GlyphDragState.Prepared, "glyph drag preparation and history publication remain separate explicit operations");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "measurement drag now supports exact ordinary undo");
        }
        private static void PublicationFailure()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var plan = MeasurementOverlayMotion.Nudge(source, Probe, .01, 0);
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call == 1) throw new ArgumentException("synthetic glyph redraw refusal");
            };
            Is(Publish(journal, workspace, plan), ProjectPublicationOutcome.FailedAndRecovered, "overlay adoption redraw failure");
            Equal(workspace.Current, source, "overlay redraw failure restores original full measurement document");
            Check(journal.UndoCount == 0, "failed overlay publication does not fabricate accepted history");
        }
        private static void StalePlanReadback()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var plan = MeasurementOverlayMotion.Nudge(source, Probe, .01, 0);
            workspace.Current.Graph.Disconnect(PinId.Of(Probe, "tip"));
            var changed = workspace.Read();
            Is(new ProjectDocumentPublisher().Publish(plan, workspace.Read, workspace.Publish), ProjectPublicationOutcome.RefusedBeforePublication,
                "stale measurement overlay plan cannot rewire newer probe graph");
            Equal(workspace.Current, changed, "stale glyph publication retains deliberate newer disconnect");
        }
        private static void ThreeStepHistory()
        {
            var source = Overlay();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Publish(journal, workspace, MeasurementOverlayMotion.Nudge(workspace.Read(), Probe, .01, 0)).RequireAccepted();
            Publish(journal, workspace, MeasurementOverlayMotion.Rotate(workspace.Read(), Probe, -.4)).RequireAccepted();
            Publish(journal, workspace, MeasurementOverlayMotion.Nudge(workspace.Read(), Probe, 0, -.02)).RequireAccepted();
            var accepted = workspace.Read();
            Check(journal.UndoCount == 3, "move-rotate-move glyph history preserves three intentional actions");
            for(int i = 0; i < 3; i++) journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "composed glyph undo restores original full source");
            for(int i = 0; i < 3; i++) journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "composed glyph redo restores exact final pose and wiring");
        }
    }
}
