using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropHistoryTests
    {
        public static void Run()
        {
            InsertUndoRedo();
            DetachUndoRedo();
            NoTravelRetainsRedo();
            CancellationRetainsRedo();
            ApprovedShortHistory();
            FrozenRedoNotReplanned();
            PriorValueHistory();
            ReplacementAfterUndo();
            StaleJournal();
        }
        private static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal, Workspace workspace,
            NativeDropDraft draft, NativeDropDecision decision = NativeDropDecision.AcceptOrdinaryDrop)
        {
            var plan = draft.Authorize(workspace.Read(), decision);
            return journal.Apply(plan.Label, plan.Before(), p => plan.After(), workspace.Read, workspace.Publish);
        }
        private static void InsertUndoRedo()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Apply(journal, workspace, draft).RequireAccepted();
            var accepted = workspace.Read();
            Check(journal.UndoCount == 1 && journal.RedoCount == 0, "native drop records exactly one whole-document history entry");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "native drop undo restores original bench pose, seats and mount inventory");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "native drop redo restores frozen complete physical candidate");
        }
        private static void DetachUndoRedo()
        {
            var source = DropFixture.Seated();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Apply(journal, workspace, draft).RequireAccepted();
            var accepted = workspace.Read();
            Check(!accepted.BreadboardSeats.ContainsOwner(Owner), "bench drop history stores explicit actual-contact detachment");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "bench drop undo restores exact original terminal-to-hole map");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "bench drop redo detaches exact selected-owner contacts again");
        }
        private static void NoTravelRetainsRedo()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Apply(journal, workspace, NativeDropDraft.Prepare(source, Owner, Bench(source))).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            int publications = workspace.Publications;
            var noOp = NativeDropDraft.Prepare(workspace.Read(), Owner, Pose(workspace.Current));
            Is(Apply(journal, workspace, noOp), ProjectPublicationOutcome.NoChange, "no-travel native mouse-up journal outcome");
            Check(workspace.Publications == publications && journal.RedoCount == 1, "no-travel release neither republishes nor erases earlier redo");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "redo survives no-travel mouse release");
        }
        private static void CancellationRetainsRedo()
        {
            var source = Free("capacitor.ceramic.x7r");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Apply(journal, workspace, NativeDropDraft.Prepare(source, Owner, Destination(source))).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            var shortReview = NativeDropDraft.Prepare(workspace.Read(), Owner, Shunt(workspace.Current));
            Apply(journal, workspace, shortReview, NativeDropDecision.KeepOriginal).RequireAccepted();
            Check(journal.RedoCount == 1, "declined deliberate short cannot discard earlier redo branch");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "redo after declined short restores prior accepted native insertion");
        }
        private static void ApprovedShortHistory()
        {
            var source = Free("capacitor.ceramic.x7r");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            Apply(journal, workspace, draft, NativeDropDecision.ConfirmIntentionalShunt).RequireAccepted();
            var accepted = workspace.Read();
            Check(journal.UndoCount == 1, "confirmed short records one explicit experiment edit");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "short experiment undo restores original unseated component");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "short experiment redo uses previously confirmed frozen candidate");
        }
        private static void FrozenRedoNotReplanned()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Apply(journal, workspace, draft).RequireAccepted();
            string after = workspace.Read().ToJson();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(workspace.Current.ToJson() == after, "native drop redo does not rediscover a different nearby destination");
            Check(journal.Matches(workspace.Read()), "frozen redo readback is aligned with journal current document");
        }
        private static void PriorValueHistory()
        {
            var source = Free("potentiometer.rotary.educational");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            journal.Apply("Pot shaft", source, p => WorkbenchPotentiometerEdit.Prepare(p, Owner, 1), workspace.Read, workspace.Publish).RequireAccepted();
            var adjusted = workspace.Read();
            Apply(journal, workspace, NativeDropDraft.Prepare(adjusted, Owner, Destination(adjusted))).RequireAccepted();
            Check(journal.UndoCount == 2, "normal addition/drop does not reset preceding shaft edit history");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, adjusted, "first undo removes drop only, preserving previous shaft setting");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "second undo still restores earlier shaft setting");
        }
        private static void ReplacementAfterUndo()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Apply(journal, workspace, NativeDropDraft.Prepare(source, Owner, Bench(source))).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Apply(journal, workspace, NativeDropDraft.Prepare(workspace.Read(), Owner, Destination(workspace.Current))).RequireAccepted();
            Check(journal.UndoCount == 1 && !journal.CanRedo, "new accepted drop replaces undone branch only after successful publication");
            Check(workspace.Current.BreadboardSeats.ContainsOwner(Owner), "replacement branch holds intended actual insertion, not discarded bench pose");
        }
        private static void StaleJournal()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            workspace.Current.AmbientCelsius += 1;
            Reject(() => Apply(journal, workspace, draft), "frozen drop cannot overwrite externally changed journal workspace");
            Check(journal.UndoCount == 0, "stale authorization does not fabricate history entry");
        }
    }
}
