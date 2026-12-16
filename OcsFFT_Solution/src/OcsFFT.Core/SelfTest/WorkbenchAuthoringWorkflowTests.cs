using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchAuthoringWorkflowTests
    {
        public static void Run()
        {
            AddTurnMoveUndo();
            LegacyEditThenNativeAddition();
            LegacyEditThenRetainedMotion();
            CaptureThenFailedAddition();
            CaptureThenFailedUndo();
            NativeDragAfterShaftEdit();
            CapturedParametersAreReversible();
            IndependentHistoryOwners();
            ArchiveIncludesCaptureAndNormalEdits();
            MultipleLegacyEditsAreOneReviewedBoundary();
        }

        private static PartTemplate Pot()
        {
            return PartLibrary.Find(new ComponentDefinitionId("potentiometer.trimmer.educational"));
        }

        private static LabProject AddedPot(LabProject source)
        {
            var template = Pot();
            return WorkbenchNativePlacement.Prepare(source, template, template.NewValue(),
                BreadboardWorkspace.MainBoardId, Owner, "RV1").Candidate();
        }

        private static void AddTurnMoveUndo()
        {
            var workspace = new Workspace(new LabProject());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            journal.Apply("Add manual pot", workspace.Read(), AddedPot, workspace.Read, workspace.Publish).RequireAccepted();
            var added = workspace.Read();
            journal.Apply("Turn selected shaft", workspace.Read(), p => WorkbenchPotentiometerEdit.Prepare(p, Owner, 1), workspace.Read, workspace.Publish).RequireAccepted();
            var turned = workspace.Read();
            journal.Apply("Move selected body", workspace.Read(), p => NativeBenchMotion.Prepare(p, Owner,
                new Placement(.25, .15, .03, .2)), workspace.Read, workspace.Publish).RequireAccepted();
            var moved = workspace.Read();
            Check(journal.UndoCount == 3, "normal add shaft move sequence has three document boundaries");
            Check(journal.Matches(moved), "normal sequence never requires history reset");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, turned, "undo body movement retains adjusted shaft and restores seats");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, added, "undo shaft edit retains newly added package");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "undo addition returns exact initial document");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, moved, "redo complete normal sequence restores final document");
            Check(journal.RedoCount == 0 && !journal.RequiresReset, "normal sequence leaves healthy aligned history");
        }

        private static void LegacyEditThenNativeAddition()
        {
            var workspace = new Workspace(new LabProject());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.Current.AmbientCelsius = 27;
            var edited = workspace.Read();
            var review = journal.ReviewWorkspaceCapture(edited);
            journal.CaptureWorkspace(review, workspace.Read, false);
            journal.Apply("Add after reviewed legacy edit", workspace.Read(), AddedPot, workspace.Read, workspace.Publish).RequireAccepted();
            Check(journal.UndoCount == 2 && journal.Matches(workspace.Current), "legacy capture permits next normal native addition without reset");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, edited, "undo addition keeps captured ambient edit");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "undo capture can also recover pre-legacy document");
        }

        private static void LegacyEditThenRetainedMotion()
        {
            var workspace = new Workspace();
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            Apply(journal, workspace, "first retained move").RequireAccepted();
            var moved = workspace.Read();
            workspace.Current.AmbientCelsius += 2;
            var changed = workspace.Read();
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(changed), workspace.Read, false);
            Apply(journal, workspace, "second retained move").RequireAccepted();
            Check(journal.UndoCount == 3, "retained legacy capture retains both surrounding motion boundaries");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, changed, "undo second retained move preserves legacy delta");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, moved, "undo legacy capture preserves earlier retained move");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "complete retained sequence reaches original baseline");
        }

        private static void CaptureThenFailedAddition()
        {
            var workspace = new Workspace(new LabProject());
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current.AmbientCelsius = 29;
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            var captured = workspace.Read();
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(count == 1) throw new InvalidOperationException("authored native model failure");
            };
            var receipt = journal.Apply("Fail native addition", workspace.Read(), AddedPot, workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "addition after capture rolls back renderer failure");
            Equal(workspace.Current, captured, "failed addition after capture restores captured authoritative document");
            Check(journal.UndoCount == 1 && journal.Revision == 1, "failed normal edit does not erase successful captured boundary");
            Check(journal.Matches(workspace.Current), "failed normal edit leaves captured journal aligned");
        }

        private static void CaptureThenFailedUndo()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            Apply(journal, workspace).RequireAccepted();
            workspace.Current.AmbientCelsius += 1;
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            var captured = workspace.Read();
            int calls = 0;
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(++calls == 1) throw new InvalidOperationException("authored captured undo failure");
            };
            var receipt = journal.Undo(workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "captured undo after normal motion failure");
            Equal(workspace.Current, captured, "failed captured undo retains current full document");
            Check(journal.UndoCount == 2 && journal.Revision == 2, "failed captured undo retains earlier normal history");
        }

        private static void NativeDragAfterShaftEdit()
        {
            var source = AddedPot(new LabProject());
            var drag = new NativeDragSession(source, Owner);
            var turned = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            string saved = turned.ToJson();
            Reject(() => drag.Prepare(turned, false), "mouse-up prepared before shaft edit cannot replace newer actuator fraction");
            Check(turned.ToJson() == saved, "stale native drag preserves newer shaft edit");
            Check(drag.State == NativeDragState.Refused, "stale shaft-context native drag ends safely");
            var fresh = new NativeDragSession(turned, Owner);
            var prepared = fresh.Prepare(turned, false);
            Check(prepared.Ready, "fresh native drag after shaft edit uses current construction");
        }

        private static void CapturedParametersAreReversible()
        {
            var workspace = new Workspace(AddedPot(new LabProject()));
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.Current = WorkbenchPotentiometerEdit.Prepare(workspace.Current, Owner, 1);
            var edited = workspace.Read();
            var review = journal.ReviewWorkspaceCapture(edited);
            Check(review.InspectChanges().ChangedValueRecords.Contains(Owner.Value), "capture review identifies actual legacy knob owner");
            journal.CaptureWorkspace(review, workspace.Read, false);
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "captured legacy knob undo restores complete original value evidence");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, edited, "captured legacy knob redo restores adjusted shaft");
        }

        private static void IndependentHistoryOwners()
        {
            var first = new Workspace(new LabProject());
            var second = new Workspace(new LabProject());
            var firstJournal = new ProjectPublicationJournal(first.Current);
            var secondJournal = new ProjectPublicationJournal(second.Current);
            first.Current.AmbientCelsius = 31;
            second.Current.AmbientCelsius = 32;
            var firstReview = firstJournal.ReviewWorkspaceCapture(first.Current);
            var secondReview = secondJournal.ReviewWorkspaceCapture(second.Current);
            firstJournal.CaptureWorkspace(firstReview, first.Read, false);
            Check(secondJournal.Revision == 0 && secondJournal.UndoCount == 0, "first workbench capture cannot advance second journal");
            secondJournal.CaptureWorkspace(secondReview, second.Read, false);
            Check(firstJournal.Snapshot().AmbientCelsius == 31, "first journal retains its own captured workspace");
            Check(secondJournal.Snapshot().AmbientCelsius == 32, "second journal retains its own captured workspace");
            firstJournal.Undo(first.Read, first.Publish).RequireAccepted();
            Check(second.Current.AmbientCelsius == 32, "first journal undo cannot edit second workspace");
        }

        private static void ArchiveIncludesCaptureAndNormalEdits()
        {
            var workspace = new Workspace(new LabProject());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.Current.AmbientCelsius = 28;
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            journal.Apply("Add after capture", workspace.Read(), AddedPot, workspace.Read, workspace.Publish).RequireAccepted();
            var current = workspace.Read();
            var archive = journal.ExportArchive(current);
            Check(archive.UndoCount == 2 && archive.RedoCount == 0, "mixed capture and normal history exports complete undo path");
            var imported = ProjectPublicationJournal.FromArchive(archive, current);
            imported.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            imported.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "mixed history archive replays back to exact original document");
            Check(imported.RedoCount == 2, "mixed history archive preserves forward path after undo");
        }

        private static void MultipleLegacyEditsAreOneReviewedBoundary()
        {
            var workspace = new Workspace();
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.Current = Moved(workspace.Current, .02);
            workspace.Current.AmbientCelsius = 33;
            var changed = workspace.Read();
            var review = journal.ReviewWorkspaceCapture(changed);
            Check(review.InspectChanges().Sections.Count >= 2, "legacy review includes both placement and metadata deltas");
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.UndoCount == 1, "reviewed legacy batch creates exactly one disclosed boundary");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "legacy batch undo restores both independent authored changes");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, changed, "legacy batch redo restores both independent authored changes");
        }
    }
}
