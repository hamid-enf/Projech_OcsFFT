using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationPotHistoryTests
    {
        public static void Run()
        {
            ShaftThenRotate();
            RotateThenShaft();
            SeatedShaftThenMove();
            RotationPreservesShaft();
            ShaftPreservesRotation();
            RefusedRotationRetainsShaftUndo();
            PotPreviewAfterShaftEdit();
            IndependentShaftAndPoseUndo();
        }
        private static LabProject Pot() => Native("potentiometer.rotary.educational");
        private static double Position(LabProject project)
        {
            Check(WorkbenchPotentiometerEdit.TryPosition(project, Owner, out var value), "composed history owns manual pot shaft");
            return value;
        }
        private static void Shaft(ProjectPublicationJournal journal, Workspace workspace, int direction)
        {
            journal.Apply("Pot shaft", workspace.Read(), p => WorkbenchPotentiometerEdit.Prepare(p, Owner, direction),
                workspace.Read, workspace.Publish).RequireAccepted();
        }
        private static void Turn(ProjectPublicationJournal journal, Workspace workspace)
        {
            journal.Apply("Pot body rotation", workspace.Read(), p => FreeTurn(p).Candidate(),
                workspace.Read, workspace.Publish).RequireAccepted();
        }
        private static void ShaftThenRotate()
        {
            var workspace = new Workspace(Pot());
            var original = workspace.Read();
            var journal = new ProjectPublicationJournal(original);
            Shaft(journal, workspace, 1);
            var adjusted = workspace.Read();
            Turn(journal, workspace);
            Near(Position(workspace.Current), Position(adjusted), "body rotation keeps already adjusted shaft position");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, adjusted, "first undo removes body rotation only");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, original, "second undo removes shaft adjustment");
        }
        private static void RotateThenShaft()
        {
            var workspace = new Workspace(Pot());
            var journal = new ProjectPublicationJournal(workspace.Read());
            Turn(journal, workspace);
            var rotated = workspace.Read();
            Shaft(journal, workspace, -1);
            Check(NativePoseGeometry.Same(Pose(workspace.Current), Pose(rotated)), "shaft adjustment never rotates external package body");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, rotated, "shaft undo retains preceding native body rotation");
            Check(journal.UndoCount == 1, "preceding body rotation stays available in history");
        }
        private static void SeatedShaftThenMove()
        {
            var source = Seated("potentiometer.rotary.educational");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Shaft(journal, workspace, 1);
            var adjusted = workspace.Read();
            journal.Apply("Pot exact column", workspace.Read(), p => NativeKeyboardMotion.Prepare(p, Owner, .00254, 0).Candidate(),
                workspace.Read, workspace.Publish).RequireAccepted();
            Near(Position(workspace.Current), Position(adjusted), "seated native movement retains shaft setting");
            Check(workspace.Current.BreadboardSeats.ContainsOwner(Owner), "seated pot movement retains all physical contacts");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, adjusted, "pot move undo restores pre-move actual contacts and shaft together");
        }
        private static void RotationPreservesShaft()
        {
            var source = WorkbenchPotentiometerEdit.Prepare(Pot(), Owner, 1, true);
            double setting = Position(source);
            var draft = FreeTurn(source);
            Near(Position(draft.Candidate()), setting, "fine shaft adjustment preserved by exact native rotation");
            Near(Position(draft.Original()), setting, "rotation before snapshot retains fine shaft setting");
            SameNets(source, draft.Candidate(), Owner);
        }
        private static void ShaftPreservesRotation()
        {
            var source = FreeTurn(Pot(), -.8).Candidate();
            var pose = Pose(source);
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, -1, true);
            Check(NativePoseGeometry.Same(pose, Pose(next)), "fine left-key shaft change preserves previously rotated external package");
            Near(Position(next), Position(source) - WorkbenchPotentiometerEdit.FineStep, "fine shaft command changes only requested amount");
            Check(!next.BreadboardSeats.ContainsOwner(Owner), "shaft command does not fabricate actual board contacts");
        }
        private static void RefusedRotationRetainsShaftUndo()
        {
            var workspace = new Workspace(Seated("potentiometer.rotary.educational"));
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            Shaft(journal, workspace, 1);
            var adjusted = workspace.Read();
            Reject(() => journal.Apply("Refused pot body turn", workspace.Read(),
                p => NativeRotationDraft.Prepare(p, Owner, .17).Candidate(), workspace.Read, workspace.Publish), "nonlattice body turn after shaft edit");
            Equal(workspace.Current, adjusted, "refused turn retains adjusted source");
            Check(journal.UndoCount == 1, "refused body turn does not erase shaft undo");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "shaft undo still restores original contacts and value model");
        }
        private static void PotPreviewAfterShaftEdit()
        {
            var source = Pot();
            var session = new NativeRotationSession(source, Owner);
            var changed = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            Check(!session.Matches(changed), "shaft edits during body preview invalidate frozen before document");
            Reject(() => session.Prepare(changed), "body preview cannot overwrite a newer pot shaft setting");
            Near(Position(changed), Position(source) + WorkbenchPotentiometerEdit.NormalStep, "stale body preview preserves new shaft position");
        }
        private static void IndependentShaftAndPoseUndo()
        {
            var workspace = new Workspace(Pot());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            Shaft(journal, workspace, 1);
            Turn(journal, workspace);
            Shaft(journal, workspace, -1);
            var accepted = workspace.Read();
            Check(journal.UndoCount == 3, "shaft-body-shaft composition records three intentional edits");
            for(int i = 0; i < 3; i++) journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "three composed undo commands restore original full pot document");
            for(int i = 0; i < 3; i++) journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "three composed redo commands restore accepted pose and shaft setting");
        }
    }
}
