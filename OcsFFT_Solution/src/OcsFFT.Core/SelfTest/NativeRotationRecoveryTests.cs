using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationRecoveryTests
    {
        public static void Run()
        {
            PreflightRefusal();
            CallbackThrowsBeforeAdoption();
            CallbackThrowsAfterAdoption();
            CallbackReturnsWithoutAdoption();
            WrongPoseReadback();
            RecoveryFailure();
            ExistingUndoRetained();
            FailedBranchRetainsRedo();
            RetryAfterRecovery();
        }
        private static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal, Workspace workspace,
            Action<LabProject> preflight = null)
        {
            return journal.Apply("Native rotation recovery witness", workspace.Read(),
                p => FreeTurn(p).Candidate(), workspace.Read, workspace.Publish, preflight);
        }
        private static void PreflightRefusal()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            var receipt = Apply(journal, workspace, p => throw new ArgumentException("synthetic exterior mesh refusal"));
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "rotation exterior preflight refusal");
            Check(workspace.Publications == 0, "exterior preflight failure never adopts trial turn");
            Check(!journal.CanUndo && !journal.CanRedo, "exterior preflight failure adds no history");
            Equal(workspace.Current, source, "exterior preflight failure preserves original external body pose");
        }
        private static void CallbackThrowsBeforeAdoption()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            workspace.OnPublish = (p, call) =>
            {
                if(call == 1) throw new ArgumentException("synthetic pre-adoption callback failure");
                workspace.Current = ProjectPhysicalEdits.Copy(p);
            };
            Is(Apply(journal, workspace), ProjectPublicationOutcome.FailedAndRecovered, "rotation pre-adoption callback recovery");
            Equal(workspace.Current, source, "pre-adoption callback failure recovers exact original document");
            Check(journal.UndoCount == 0, "failed callback cannot add undo entry");
            Check(!journal.RequiresReset, "verified recovery retains usable journal");
        }
        private static void CallbackThrowsAfterAdoption()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call == 1) throw new InvalidOperationException("synthetic redraw failure after adoption");
            };
            var receipt = Apply(journal, workspace);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "rotation post-adoption callback recovery");
            Check(receipt.RecoveryAttempted, "post-adoption failure performs explicit full-document recovery");
            Equal(workspace.Current, source, "post-adoption failure restores original values and exact pose");
            Check(journal.Matches(workspace.Read()), "journal remains aligned after verified rotation recovery");
        }
        private static void CallbackReturnsWithoutAdoption()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            workspace.OnPublish = (p, call) => { };
            var receipt = Apply(journal, workspace);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "rotation missing-adoption readback check");
            Check(receipt.Failure.Contains("authoritative"), "missing-adoption callback is not mistaken for successful rotation");
            Equal(workspace.Current, source, "missing-adoption callback preserves source");
        }
        private static void WrongPoseReadback()
        {
            var workspace = new Workspace(Native());
            var source = workspace.Read();
            var journal = new ProjectPublicationJournal(source);
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call != 1) return;
                var wrong = Pose(workspace.Current);
                wrong.X += .00254;
                workspace.Current.Placements.Set(Owner, wrong);
            };
            Is(Apply(journal, workspace), ProjectPublicationOutcome.FailedAndRecovered, "rotation wrong-centre readback recovery");
            Equal(workspace.Current, source, "readback mismatch cannot leave snapped centre authoritative");
            Check(journal.UndoCount == 0, "wrong-centre readback cannot be recorded as accepted turn");
        }
        private static void RecoveryFailure()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            workspace.OnPublish = (p, call) => throw new InvalidOperationException("synthetic persistent scene failure");
            Is(Apply(journal, workspace), ProjectPublicationOutcome.RecoveryFailed, "rotation unverified recovery failure");
            Check(journal.RequiresReset, "unverified rotation recovery quarantines journal");
            Invalid(() => Apply(journal, workspace), "quarantined history cannot accept another rotation");
            Check(journal.UndoCount == 0, "unverified recovery does not claim accepted turn history");
        }
        private static void ExistingUndoRetained()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            Apply(journal, workspace).RequireAccepted();
            var accepted = workspace.Read();
            var receipt = Apply(journal, workspace, p => throw new ArgumentException("synthetic later preflight"));
            Check(!receipt.Accepted && journal.UndoCount == 1, "later refused turn preserves earlier accepted undo entry");
            Equal(workspace.Current, accepted, "later refusal preserves earlier accepted rotated pose");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(journal.RedoCount == 1, "earlier turn remains undoable after later preflight refusal");
        }
        private static void FailedBranchRetainsRedo()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            Apply(journal, workspace).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Apply(journal, workspace, p => throw new ArgumentException("synthetic new-branch refusal"));
            Check(journal.RedoCount == 1, "unpublished new turn cannot discard old redo branch");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "old redo candidate survives attempted failed new turn");
        }
        private static void RetryAfterRecovery()
        {
            var workspace = new Workspace(Native());
            var journal = new ProjectPublicationJournal(workspace.Read());
            workspace.OnPublish = (p, call) =>
            {
                if(call == 1) throw new ArgumentException("one-shot failure");
                workspace.Current = ProjectPhysicalEdits.Copy(p);
            };
            Is(Apply(journal, workspace), ProjectPublicationOutcome.FailedAndRecovered, "first recoverable turn attempt");
            workspace.OnPublish = null;
            Is(Apply(journal, workspace), ProjectPublicationOutcome.Applied, "new turn attempt after verified recovery");
            Check(journal.UndoCount == 1, "successful retry records exactly one accepted history entry");
        }
    }
}
