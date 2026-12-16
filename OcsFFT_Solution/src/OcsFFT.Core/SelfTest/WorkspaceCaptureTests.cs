using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkspaceCaptureTests
    {
        public static void Run()
        {
            ReviewIsReadOnly();
            CaptureExistingDelta();
            UndoCapturedDelta();
            RedoCapturedDelta();
            EarlierUndoSurvives();
            RedoRequiresApproval();
            ApprovedBranch();
            NoOpKeepsRedo();
            ChangedReadback();
            SecondReadbackChanges();
            ReadbackThrows();
            SecondReadbackThrows();
            ForeignJournal();
            StaleRevision();
            ReusedReview();
            DetachedReviewDocuments();
            CaptureDoesNotPublish();
            CaptureExports();
            CaptureAfterReset();
            Reentry();
            BudgetRetention();
            NullArguments();
        }

        private static void ReviewIsReadOnly()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            string original = workspace.Current.ToJson();
            workspace.Current = Moved(workspace.Current);
            string changed = workspace.Current.ToJson();
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            Check(review.ChangesDocument, "capture review detects existing delta");
            Check(review.Revision == 0, "capture review records exact revision");
            Check(review.RedoEntries == 0, "capture review has no invented redo tail");
            Check(review.BeforeFingerprint != review.AfterFingerprint, "capture review fingerprints differ");
            Check(journal.Snapshot().ToJson() == original, "review does not advance baseline");
            Check(workspace.Current.ToJson() == changed, "review does not edit workspace");
            Check(journal.Revision == 0 && journal.UndoCount == 0, "review leaves counters untouched");
            Check(journal.LastReceipt == null, "review fabricates no publication receipt");
            Check(review.InspectChanges().OnlyPlacementRecordsChanged, "review identifies actual changed section");
            Check(review.Describe().Contains("not"), "review exposes certification limits");
        }

        private static void CaptureExistingDelta()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.Matches(workspace.Current), "capture aligns baseline with reviewed authoritative content");
            Check(journal.Revision == 1, "capture advances exactly one revision");
            Check(journal.UndoCount == 1 && journal.RedoCount == 0, "capture adds one reversible boundary");
            Check(journal.CanUndo && !journal.RequiresReset, "capture produces healthy undo path");
            Check(journal.LastReceipt == null, "capture is not misreported as external publication");
            Check(workspace.Publications == 0, "capture does not republish an already authoritative workspace");
            Check(workspace.Reads == 2, "capture verifies readback before and after preparation");
        }

        private static void UndoCapturedDelta()
        {
            var workspace = new Workspace();
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            workspace.Current = Moved(before);
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            Is(journal.Undo(workspace.Read, workspace.Publish), ProjectPublicationOutcome.Applied, "undo captured edit");
            Equal(workspace.Current, before, "undo capture restores complete previous document");
            Check(journal.UndoCount == 0 && journal.RedoCount == 1, "undo capture retains redo boundary");
            Check(journal.Revision == 2, "undo capture is an accepted second revision");
        }

        private static void RedoCapturedDelta()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var after = workspace.Read();
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(after), workspace.Read, false);
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, after, "redo capture restores complete reviewed authoritative document");
            Check(journal.UndoCount == 1 && journal.RedoCount == 0, "redo capture restores undo boundary");
            Check(journal.Revision == 3, "capture undo redo advance monotonically");
        }

        private static void EarlierUndoSurvives()
        {
            var workspace = new Workspace();
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            Apply(journal, workspace, "first").RequireAccepted();
            var first = workspace.Read();
            workspace.Current = Moved(first, .02);
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            Check(journal.UndoCount == 2, "capture retains preceding ordinary edit");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, first, "first undo removes only captured edits");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "second undo reaches original prepublication document");
            Check(journal.RedoCount == 2, "complete forward path remains available");
        }

        private static void RedoRequiresApproval()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            Apply(journal, workspace).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            workspace.Current = Moved(workspace.Current, .03);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            Check(review.RedoEntries == 1, "review discloses redo replacement count");
            long revision = journal.Revision;
            string current = journal.Snapshot().ToJson();
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "redo replacement needs consent");
            Check(journal.Revision == revision && journal.RedoCount == 1, "declined branch preserves redo and revision");
            Check(journal.Snapshot().ToJson() == current, "declined branch preserves baseline");
            Check(!journal.RequiresReset, "declined branch does not poison journal");
        }

        private static void ApprovedBranch()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            Apply(journal, workspace, "first").RequireAccepted();
            Apply(journal, workspace, "second").RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            workspace.Current = Moved(workspace.Current, -.02);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            journal.CaptureWorkspace(review, workspace.Read, true);
            Check(journal.UndoCount == 2 && journal.RedoCount == 0, "approved capture replaces only redo tail");
            Check(journal.Matches(workspace.Current), "approved branch matches authoritative document");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(journal.UndoLabel == "first", "earlier operation label survives branch");
        }

        private static void NoOpKeepsRedo()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            Apply(journal, workspace).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            Check(!review.ChangesDocument, "identical capture review is no-op");
            long revision = journal.Revision;
            journal.CaptureWorkspace(review, workspace.Read, true);
            Check(journal.Revision == revision, "no-op capture does not advance revision");
            Check(journal.RedoCount == 1 && journal.UndoCount == 0, "no-op capture does not discard redo");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(journal.UndoCount == 1, "redo still executes after no-op review");
        }

        private static void ChangedReadback()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "stale capture readback refused");
            Check(journal.Revision == 0 && journal.UndoCount == 0, "stale readback cannot add history");
            Check(!journal.Matches(workspace.Current), "stale capture does not claim new workspace");
        }

        private static void SecondReadbackChanges()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            var reviewed = workspace.Read();
            int reads = 0;
            Reject(() => journal.CaptureWorkspace(review, () =>
            {
                reads++;
                return reads == 1 ? reviewed : Moved(reviewed);
            }, false), "second capture readback detects race");
            Check(reads == 2, "capture race exercised second readback");
            Check(journal.Revision == 0 && journal.UndoCount == 0, "second-read race leaves journal unmodified");
        }

        private static void ReadbackThrows()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            Invalid(() => journal.CaptureWorkspace(review, () => throw new InvalidOperationException("read failure"), false),
                "capture read exception propagates");
            Check(journal.Revision == 0, "read exception preserves revision");
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.Revision == 1, "read exception releases reentry guard");
        }

        private static void SecondReadbackThrows()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            int reads = 0;
            Invalid(() => journal.CaptureWorkspace(review, () =>
            {
                if(++reads == 2) throw new InvalidOperationException("late read failure");
                return workspace.Read();
            }, false), "late capture read exception propagates");
            Check(journal.UndoCount == 0, "late exception cannot partially install entries");
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.UndoCount == 1, "late exception leaves review usable for retry");
        }

        private static void ForeignJournal()
        {
            var workspace = new Workspace();
            var first = new ProjectPublicationJournal(workspace.Current);
            var second = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = first.ReviewWorkspaceCapture(workspace.Current);
            Reject(() => second.CaptureWorkspace(review, workspace.Read, false), "equal bytes do not authorize foreign journal capture");
            Check(second.Revision == 0 && first.Revision == 0, "foreign capture changes neither journal");
            first.CaptureWorkspace(review, workspace.Read, false);
            Check(first.Revision == 1, "review still belongs to its original journal");
        }

        private static void StaleRevision()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var later = Moved(workspace.Current, .04);
            var review = journal.ReviewWorkspaceCapture(later);
            Apply(journal, workspace).RequireAccepted();
            workspace.Current = later;
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "advanced journal invalidates old review");
            Check(journal.Revision == 1 && journal.UndoCount == 1, "stale review cannot overwrite accepted edit");
        }

        private static void ReusedReview()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            journal.CaptureWorkspace(review, workspace.Read, false);
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "changed capture review cannot be reused");
            Check(journal.UndoCount == 1 && journal.Revision == 1, "reused review does not duplicate history");
        }

        private static void DetachedReviewDocuments()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            string before = review.Before().ToJson();
            string after = review.After().ToJson();
            var detachedBefore = review.Before();
            var detachedAfter = review.After();
            detachedBefore.Placements.Set(Owner, new Placement(.4, .3, .1, 0));
            detachedAfter.Placements.Set(Owner, new Placement(-.4, -.3, .1, 0));
            Check(review.Before().ToJson() == before, "review before document is detached");
            Check(review.After().ToJson() == after, "review after document is detached");
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.Matches(workspace.Current), "detached edits cannot corrupt captured payload");
        }

        private static void CaptureDoesNotPublish()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            string saved = workspace.Current.ToJson();
            workspace.OnPublish = (p, count) => throw new InvalidOperationException("must not publish");
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            Check(workspace.Publications == 0, "capture never invokes publisher indirectly");
            Check(workspace.Current.ToJson() == saved, "capture leaves rendered-document owner unchanged");
            Check(journal.LastReceipt == null, "capture does not report a verified WPF publication");
        }

        private static void CaptureExports()
        {
            var workspace = new Workspace();
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.Current = Moved(initial);
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            var archive = journal.ExportArchive(workspace.Current);
            var restored = ProjectPublicationJournal.FromArchive(archive, workspace.Current);
            Check(restored.UndoCount == 1 && restored.Revision == 1, "capture participates in portable history archive");
            restored.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "restored captured undo has exact original document");
        }

        private static void CaptureAfterReset()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            journal.Reset(journal.Snapshot());
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "explicit reset invalidates pre-reset capture review");
            Check(journal.Revision == 1 && journal.UndoCount == 0, "reset cannot be undone by stale capture");
        }

        private static void Reentry()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            int blocked = 0;
            journal.CaptureWorkspace(review, () =>
            {
                Invalid(() => journal.Reset(workspace.Current), "capture readback cannot reset its journal");
                Invalid(() => journal.ReviewWorkspaceCapture(workspace.Current), "capture readback cannot recursively review its journal");
                Invalid(() => journal.CaptureWorkspace(review, workspace.Read, true), "capture readback cannot recursively capture");
                blocked++;
                return workspace.Read();
            }, false);
            Check(blocked == 2, "both capture readbacks ran under reentry guard");
            Check(journal.UndoCount == 1, "reentry attempts cannot create additional history");
        }

        private static void BudgetRetention()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            for(int i = 0; i < ProjectPublicationJournal.MaximumEntries + 3; i++)
            {
                workspace.Current = Moved(workspace.Current, .0001);
                var review = journal.ReviewWorkspaceCapture(workspace.Current);
                journal.CaptureWorkspace(review, workspace.Read, false);
            }
            Check(journal.UndoCount <= ProjectPublicationJournal.MaximumEntries, "capture obeys bounded entry capacity");
            Check(journal.RetainedCharacters <= ProjectPublicationJournal.MaximumRetainedCharacters, "capture obeys bounded memory capacity");
            Check(journal.Matches(workspace.Current), "budget trimming does not alter current authority");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(journal.Matches(workspace.Current), "bounded capture tail remains replayable");
        }

        private static void NullArguments()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            SelfTestHost.CheckThrows<ArgumentNullException>(() => journal.CaptureWorkspace(null, workspace.Read, false),
                "capture requires explicit review object");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => journal.CaptureWorkspace(review, null, false),
                "capture requires authoritative reader");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => journal.ReviewWorkspaceCapture(null),
                "capture review requires actual workspace");
            Check(journal.Revision == 0 && journal.UndoCount == 0, "null argument refusals preserve journal");
        }
    }
}
