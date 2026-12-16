using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkspaceCaptureRecoveryTests
    {
        public static void Run()
        {
            CaptureCannotCertifyFailedRecovery();
            CaptureCannotBypassRecoveryGuard();
            UndoFailureKeepsCapture();
            RedoFailureKeepsCapture();
            PriorRedoAfterDeclinedCapture();
            NoOpNeedsNoBranchConsent();
            CanonicalEquivalentWorkspace();
            MalformedWorkspaceRejected();
            ReaderNullRejected();
            NestedPublicationBlocked();
            ExportAfterCaptureFailure();
            ExistingReceiptNotFabricated();
        }

        private static ProjectPublicationJournal Poison(Workspace workspace)
        {
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish = (candidate, count) => throw new InvalidOperationException("authored unverified scene recovery");
            var receipt = Apply(journal, workspace);
            Is(receipt, ProjectPublicationOutcome.RecoveryFailed, "capture poison fixture");
            Check(journal.RequiresReset, "capture poison fixture actually requires explicit recovery");
            return journal;
        }

        private static void CaptureCannotCertifyFailedRecovery()
        {
            var workspace = new Workspace();
            var journal = Poison(workspace);
            Invalid(() => journal.ReviewWorkspaceCapture(workspace.Current), "workspace capture review cannot certify failed publication recovery");
            Check(journal.RequiresReset, "capture review refusal retains failed-recovery guard");
            Check(journal.UndoCount == 0, "failed recovery does not create captured operation");
        }

        private static void CaptureCannotBypassRecoveryGuard()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(Moved(workspace.Current));
            workspace.OnPublish = (candidate, count) => throw new InvalidOperationException("authored unrecoverable publication");
            Apply(journal, workspace);
            Invalid(() => journal.CaptureWorkspace(review, workspace.Read, true), "prepared capture cannot clear later failed-recovery state");
            Check(journal.RequiresReset, "capture does not reset poisoned journal");
        }

        private static void UndoFailureKeepsCapture()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            var captured = workspace.Read();
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(count == 1) throw new InvalidOperationException("authored undo graphics failure");
            };
            var receipt = journal.Undo(workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "captured undo failure");
            Equal(workspace.Current, captured, "failed captured undo recovers captured authoritative document");
            Check(journal.UndoCount == 1 && journal.RedoCount == 0, "failed captured undo preserves cursor");
            Check(journal.Revision == 1 && !journal.RequiresReset, "verified captured undo recovery preserves revision and health");
        }

        private static void RedoFailureKeepsCapture()
        {
            var workspace = new Workspace();
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.Current = Moved(initial);
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            int calls = 0;
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(++calls == 1) throw new InvalidOperationException("authored redo graphics failure");
            };
            var receipt = journal.Redo(workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "captured redo failure");
            Equal(workspace.Current, initial, "failed captured redo restores pre-redo document");
            Check(journal.RedoCount == 1 && journal.UndoCount == 0, "failed captured redo retains forward operation");
            Check(journal.Revision == 2 && !journal.RequiresReset, "verified captured redo recovery does not advance revision");
        }

        private static void PriorRedoAfterDeclinedCapture()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            Apply(journal, workspace, "retained prior operation").RequireAccepted();
            var after = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            var baseline = workspace.Read();
            workspace.Current = Moved(baseline, .03);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "declined branch leaves old redo intact");
            workspace.Current = baseline;
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, after, "prior redo still executes after declined workspace branch");
        }

        private static void NoOpNeedsNoBranchConsent()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            Apply(journal, workspace).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.RedoCount == 1, "unchanged capture needs no consent because it replaces no redo entry");
            Check(journal.Revision == 2, "unchanged capture with redo remains no-op");
        }

        private static void CanonicalEquivalentWorkspace()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var equivalent = LabProject.FromJson(workspace.Current.ToJson()).Project;
            var review = journal.ReviewWorkspaceCapture(equivalent);
            Check(!review.ChangesDocument, "canonical reopen is not mistaken for legacy external edit");
            journal.CaptureWorkspace(review, () => equivalent, false);
            Check(journal.UndoCount == 0, "canonical equality does not add redundant history step");
        }

        private static void MalformedWorkspaceRejected()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var invalid = workspace.Read();
            invalid.AmbientCelsius = double.NaN;
            Reject(() => journal.ReviewWorkspaceCapture(invalid), "capture review rejects nonfinite serialized document");
            Check(journal.Revision == 0 && !journal.RequiresReset, "invalid review cannot poison healthy journal");
            Check(journal.Matches(workspace.Current), "invalid review leaves current baseline valid");
        }

        private static void ReaderNullRejected()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            SelfTestHost.CheckThrows<ArgumentNullException>(() => journal.CaptureWorkspace(review, () => null, false), "capture requires actual nonnull authoritative readback");
            Check(journal.UndoCount == 0 && journal.Revision == 0, "null reader result cannot install partial capture");
            journal.CaptureWorkspace(review, workspace.Read, false);
            Check(journal.UndoCount == 1, "null reader exception releases capture guard");
        }

        private static void NestedPublicationBlocked()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            workspace.Current = Moved(workspace.Current);
            var review = journal.ReviewWorkspaceCapture(workspace.Current);
            int attempted = 0;
            journal.CaptureWorkspace(review, () =>
            {
                Invalid(() => journal.Apply("nested edit", workspace.Current, p => Moved(p), workspace.Read, workspace.Publish), "capture cannot recursively start document publication");
                attempted++;
                return workspace.Read();
            }, false);
            Check(attempted == 2 && workspace.Publications == 0, "capture nested publication attempts never reach renderer");
            Check(journal.Revision == 1 && journal.UndoCount == 1, "nested publication refusal preserves one capture boundary");
        }

        private static void ExportAfterCaptureFailure()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var baseline = workspace.Read();
            var review = journal.ReviewWorkspaceCapture(Moved(baseline));
            Reject(() => journal.CaptureWorkspace(review, workspace.Read, false), "nonmatching capture cannot be archived as accepted");
            var archive = journal.ExportArchive(baseline);
            Check(archive.UndoCount == 0 && archive.RedoCount == 0, "archive after refused capture retains original empty history");
            Check(archive.MatchesCurrent(baseline), "refused capture archive still matches original authority");
        }

        private static void ExistingReceiptNotFabricated()
        {
            var workspace = new Workspace();
            var journal = new ProjectPublicationJournal(workspace.Current);
            var receipt = Apply(journal, workspace);
            Check(ReferenceEquals(journal.LastReceipt, receipt), "ordinary publication fixture has actual receipt");
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            Check(ReferenceEquals(journal.LastReceipt, receipt), "no-op capture retains previous actual publication receipt");
            workspace.Current = Moved(workspace.Current);
            journal.CaptureWorkspace(journal.ReviewWorkspaceCapture(workspace.Current), workspace.Read, false);
            Check(journal.LastReceipt == null, "changed capture does not reuse stale receipt for new document");
        }
    }
}
