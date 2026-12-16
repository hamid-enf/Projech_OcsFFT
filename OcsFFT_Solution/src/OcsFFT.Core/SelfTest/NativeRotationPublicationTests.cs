using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationPublicationTests
    {
        public static void Run()
        {
            PreparedIsNotPublished();
            ApplyOnce();
            Undo();
            Redo();
            ZeroRetainsRedo();
            NewTurnReplacesRedo();
            DraftReverse();
            StalePublisher();
            PrivatePublicationEndpoints();
            TerminalPivotHistory();
            FullTurnRetainsRevision();
        }
        private static ProjectPublicationReceipt Turn(ProjectPublicationJournal journal, Workspace workspace, double radians)
        {
            return journal.Apply("Exact native turn", workspace.Read(),
                p => NativeRotationDraft.Prepare(p, Owner, radians).Candidate(), workspace.Read, workspace.Publish);
        }
        private static void PreparedIsNotPublished()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var draft = NativeRotationDraft.Prepare(source, Owner, .6);
            Check(workspace.Publications == 0, "draft construction never invokes external publisher");
            Equal(workspace.Current, source, "draft construction leaves authoritative workspace unchanged");
            Check(!draft.Publication().MatchesAfter(source), "nonzero rotation candidate differs from live source until publication");
        }
        private static void ApplyOnce()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            var receipt = Turn(journal, workspace, .4);
            Is(receipt, ProjectPublicationOutcome.Applied, "native turn journal application");
            Check(workspace.Publications == 1, "native turn publishes one whole document, not one terminal at a time");
            Check(journal.UndoCount == 1 && journal.RedoCount == 0, "native turn adds one undo command");
            Check(journal.Matches(workspace.Read()), "journal agrees with authoritative exact turn readback");
            Check(journal.UndoLabel == "Exact native turn", "rotation history retains meaningful action label");
        }
        private static void Undo()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            Turn(journal, workspace, .5).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "undo restores complete source including named wiring and values");
            Check(journal.UndoCount == 0 && journal.RedoCount == 1, "undo exposes single exact rotation redo");
            Check(journal.Matches(workspace.Read()), "journal readback remains aligned after rotation undo");
        }
        private static void Redo()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            Turn(journal, workspace, .5).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "redo restores exact frozen candidate rather than rerunning nearest-fit search");
            Check(journal.UndoCount == 1 && !journal.CanRedo, "redo consumes exactly one rotation entry");
        }
        private static void ZeroRetainsRedo()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            Turn(journal, workspace, .5).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            int count = workspace.Publications;
            var receipt = Turn(journal, workspace, 0);
            Is(receipt, ProjectPublicationOutcome.NoChange, "zero native turn after undo");
            Check(journal.RedoCount == 1, "zero turn does not destroy existing redo branch");
            Check(workspace.Publications == count, "zero turn does not invoke external publisher");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "redo survives explicit no-op native rotation");
        }
        private static void NewTurnReplacesRedo()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            Turn(journal, workspace, .5).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Turn(journal, workspace, -.7).RequireAccepted();
            Check(!journal.CanRedo && journal.UndoCount == 1, "new intentional turn replaces undone branch after successful publication");
            Near(Pose(workspace.Current).RotationRadians, -.4, "replacement turn is relative to restored source, not discarded rotated candidate");
        }
        private static void DraftReverse()
        {
            var source = Native();
            var draft = FreeTurn(source);
            var plan = draft.Publication();
            var reverse = plan.Reverse("Undo exact native turn");
            Equal(reverse.Before(), draft.Candidate(), "reverse publication starts at exact rotated candidate");
            Equal(reverse.After(), source, "reverse publication restores full original document");
            Check(reverse.BeforeFingerprint == plan.AfterFingerprint, "inverse command before fingerprint matches forward candidate");
            Check(reverse.AfterFingerprint == plan.BeforeFingerprint, "inverse command after fingerprint matches original source");
        }
        private static void StalePublisher()
        {
            var workspace = new Workspace(Native());
            var draft = FreeTurn(workspace.Read());
            workspace.Current.Placements.Set(Owner, new Placement(.3, .2, .03, .1));
            var changed = workspace.Read();
            var receipt = new ProjectDocumentPublisher().Publish(draft.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "stale native rotation publication");
            Check(workspace.Publications == 0, "stale before-state does not attempt candidate adoption");
            Equal(workspace.Current, changed, "stale publication preserves newer authoritative body pose");
        }
        private static void PrivatePublicationEndpoints()
        {
            var source = Native();
            var draft = FreeTurn(source);
            var plan = draft.Publication();
            var expected = plan.After();
            var copy = plan.After();
            copy.Placements.Remove(Owner);
            copy.Values.Remove(Owner);
            Equal(plan.After(), expected, "publication endpoint accessor cannot corrupt frozen native rotation candidate");
            var before = plan.Before();
            before.Values.Remove(Owner);
            Equal(plan.Before(), source, "publication before accessor cannot corrupt native source values");
        }
        private static void TerminalPivotHistory()
        {
            var source = Native("potentiometer.rotary.educational");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var pin = Pin(source, 2);
            var draft = NativeRotationDraft.Prepare(source, Owner, .4, NativeRotationPivot.SelectedTerminal, pin);
            journal.Apply(draft.Label, source, p => draft.Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            var candidate = workspace.Read();
            Check(NativePoseGeometry.Same(Pose(candidate), draft.Requested), "terminal-pivot publication preserves exact translated body centre");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "terminal-pivot undo restores original body centre and heading");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, candidate, "terminal-pivot redo retains original chosen terminal policy outcome");
        }
        private static void FullTurnRetainsRevision()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            long revision = journal.Revision;
            Is(Turn(journal, workspace, 2 * Math.PI), ProjectPublicationOutcome.NoChange, "full native turn history outcome");
            Check(journal.Revision == revision, "whole-turn no-op does not advance document history revision");
            Check(!journal.CanUndo && !journal.CanRedo, "whole-turn no-op does not fabricate history entries");
            Check(workspace.Publications == 0, "whole-turn no-op does not republish same document");
        }
    }
}
