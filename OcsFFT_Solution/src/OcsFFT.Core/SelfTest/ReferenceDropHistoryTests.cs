using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceDropHistoryTests
    {
        public static void Run()
        {
            UndoRedo();
            NoOpRetainsRedo();
            PreviewCancelNoHistory();
            PriorReferenceHistory();
            FailedPublication();
            NewBranchAfterUndo();
            PreservedRoot();
            GlyphSessionPublication();
        }
        private static ProjectPublicationReceipt Move(ProjectPublicationJournal journal, Workspace workspace, int strip)
        {
            var source = workspace.Read();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source, strip));
            var plan = draft.Authorize(source);
            return journal.Apply(plan.Label, source, p => plan.After(), workspace.Read, workspace.Publish);
        }
        private static void UndoRedo()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Move(journal, workspace, 22).RequireAccepted();
            var accepted = workspace.Read();
            Check(journal.UndoCount == 1, "datum mouse drop records one complete reversible physical edit");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "datum drop undo restores actual source aperture and glyph pose");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "datum drop redo restores exact frozen named reference contact");
        }
        private static void NoOpRetainsRedo()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Move(journal, workspace, 22).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            int calls = workspace.Publications;
            Is(Move(journal, workspace, 20), ProjectPublicationOutcome.NoChange, "same-aperture datum mouse-up");
            Check(workspace.Publications == calls && journal.RedoCount == 1, "no-op datum release does not republish or clear redo");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "datum redo survives no-op release");
        }
        private static void PreviewCancelNoHistory()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var session = new GlyphDragSession(source, DatumOwner);
            session.ProposeOffset(.01, 0);
            session.Cancel();
            Check(!journal.CanUndo && workspace.Publications == 0, "cancelled glyph preview creates no document history or publication");
            Equal(workspace.Current, source, "cancelled datum preview leaves actual source reference unchanged");
        }
        private static void PriorReferenceHistory()
        {
            var empty = new LabProject();
            var workspace = new Workspace(empty);
            var journal = new ProjectPublicationJournal(empty);
            var creation = Reference(empty, "datum.drag", 20, 2);
            journal.Apply(creation.Label, empty, p => creation.After(), workspace.Read, workspace.Publish).RequireAccepted();
            Move(journal, workspace, 22).RequireAccepted();
            Check(journal.UndoCount == 2, "datum drag does not reset previous marker creation history");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, creation.After(), "first undo removes drag but keeps explicit datum creation");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, empty, "second undo still removes preceding reference creation");
        }
        private static void FailedPublication()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call == 1) throw new ArgumentException("synthetic datum redraw refusal");
            };
            Is(Move(journal, workspace, 22), ProjectPublicationOutcome.FailedAndRecovered, "datum drag redraw recovery");
            Equal(workspace.Current, source, "datum redraw recovery restores original one-contact actual seating");
            Check(journal.UndoCount == 0 && !journal.RequiresReset, "verified datum recovery retains aligned unchanged history");
        }
        private static void NewBranchAfterUndo()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Move(journal, workspace, 22).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Move(journal, workspace, 24).RequireAccepted();
            Check(journal.UndoCount == 1 && !journal.CanRedo, "accepted alternative datum drop replaces undone branch intentionally");
            Check(Contact(workspace.Current, DatumOwner).Equals(Hole(source, 24, 2)), "alternative datum branch uses actual reviewed target aperture");
        }
        private static void PreservedRoot()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var ground = source.Graph.Ground.Id;
            for(int strip = 22; strip <= 26; strip += 2) Move(journal, workspace, strip).RequireAccepted();
            Check(workspace.Current.Graph.Ground.Id == ground, "repeated datum drops never recreate logical ground root");
            for(int i = 0; i < 3; i++) journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(workspace.Current.Graph.Ground.Id == ground, "repeated datum undo retains original ground identity");
            SameNets(source, workspace.Current, DatumOwner);
        }
        private static void GlyphSessionPublication()
        {
            var source = Datum();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var session = new GlyphDragSession(source, DatumOwner);
            var old = Pose(source, DatumOwner);
            var target = DatumTarget(source);
            session.ProposeOffset(target.X - old.X, target.Y - old.Y);
            var plan = session.Prepare(source, Board(source).Id);
            journal.Apply(plan.Label, source, p => plan.After(), workspace.Read, workspace.Publish).RequireAccepted();
            Check(Contact(workspace.Current, DatumOwner).Equals(Hole(source, 22, 2)), "glyph-session drop publishes frozen actual datum aperture through ordinary journal");
            Check(journal.UndoCount == 1, "glyph-session completion and publication do not double-count datum history");
        }
    }
}
