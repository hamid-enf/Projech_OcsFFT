using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropRecoveryTests
    {
        public static void Run()
        {
            RenderPreflight();
            ThrowBeforeAdoption();
            ThrowAfterAdoption();
            PartialContactAdoption();
            WrongCentreAdoption();
            MissingAdoption();
            RecoveryFailure();
            PriorUndoSurvives();
            RedoSurvivesFailedBranch();
            ConsentDoesNotSuppressReadback();
        }
        private static ProjectPublicationReceipt Publish(ProjectPublicationJournal journal, Workspace workspace,
            NativeDropDraft draft, NativeDropDecision decision = NativeDropDecision.AcceptOrdinaryDrop,
            Action<LabProject> preflight = null)
        {
            var plan = draft.Authorize(workspace.Read(), decision);
            return journal.Apply(plan.Label, plan.Before(), p => plan.After(), workspace.Read, workspace.Publish, preflight);
        }
        private static void RenderPreflight()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var result = Publish(journal, workspace, draft, preflight: p => throw new ArgumentException("synthetic exterior rendering refusal"));
            Is(result, ProjectPublicationOutcome.RefusedBeforePublication, "drop exterior preflight refusal");
            Check(workspace.Publications == 0 && journal.UndoCount == 0, "failed preflight adopts neither contacts nor history");
            Equal(workspace.Current, source, "failed preflight leaves source byte-equivalent");
        }
        private static void ThrowBeforeAdoption()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            workspace.OnPublish = (p, call) =>
            {
                if(call == 1) throw new ArgumentException("synthetic callback failure");
                workspace.Current = ProjectPhysicalEdits.Copy(p);
            };
            Is(Publish(journal, workspace, draft), ProjectPublicationOutcome.FailedAndRecovered, "drop callback recovery before adoption");
            Equal(workspace.Current, source, "failed callback restores whole original native document");
            Check(!journal.RequiresReset && journal.UndoCount == 0, "verified drop recovery leaves usable unchanged journal");
        }
        private static void ThrowAfterAdoption()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call == 1) throw new InvalidOperationException("synthetic feedback failure");
            };
            Is(Publish(journal, workspace, draft), ProjectPublicationOutcome.FailedAndRecovered, "drop failure after candidate adoption");
            Equal(workspace.Current, source, "failed redraw after adoption restores original pose and seat inventory");
            Check(journal.Matches(workspace.Read()), "verified recovery restores journal readback alignment");
        }
        private static void PartialContactAdoption()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call == 1) workspace.Current.BreadboardSeats.RemoveComponent(Owner);
            };
            Is(Publish(journal, workspace, draft), ProjectPublicationOutcome.FailedAndRecovered, "drop cannot claim success after missing physical-contact adoption");
            Equal(workspace.Current, source, "missing-contact readback restores original unseated document");
        }
        private static void WrongCentreAdoption()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            workspace.OnPublish = (p, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(p);
                if(call != 1) return;
                var pose = Pose(workspace.Current);
                pose.X += .001;
                workspace.Current.Placements.Set(Owner, pose);
            };
            Is(Publish(journal, workspace, draft), ProjectPublicationOutcome.FailedAndRecovered, "bench drop wrong-centre readback");
            Equal(workspace.Current, source, "wrong-centre adoption cannot silently replace reviewed bench pose");
        }
        private static void MissingAdoption()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            workspace.OnPublish = (p, call) => { };
            var result = Publish(journal, workspace, draft);
            Is(result, ProjectPublicationOutcome.FailedAndRecovered, "drop callback returned without adopting candidate");
            Check(result.Failure.Contains("authoritative"), "drop callback return alone is not accepted publication evidence");
            Check(journal.UndoCount == 0, "missing adoption creates no accepted history");
        }
        private static void RecoveryFailure()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            workspace.OnPublish = (p, call) => throw new InvalidOperationException("persistent synthetic publisher refusal");
            Is(Publish(journal, workspace, draft), ProjectPublicationOutcome.RecoveryFailed, "drop unverified recovery failure");
            Check(journal.RequiresReset, "unverified recovery quarantines further document editing");
            Invalid(() => Publish(journal, workspace, draft), "quarantined journal cannot accept another drop");
        }
        private static void PriorUndoSurvives()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Publish(journal, workspace, NativeDropDraft.Prepare(source, Owner, Bench(source))).RequireAccepted();
            var accepted = workspace.Read();
            var draft = NativeDropDraft.Prepare(accepted, Owner, Destination(accepted));
            Publish(journal, workspace, draft, preflight: p => throw new ArgumentException("synthetic later refusal"));
            Check(journal.UndoCount == 1, "later drop refusal preserves earlier accepted movement undo");
            Equal(workspace.Current, accepted, "later drop refusal preserves earlier accepted pose");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "earlier movement remains undoable after later refusal");
        }
        private static void RedoSurvivesFailedBranch()
        {
            var source = Free();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            Publish(journal, workspace, NativeDropDraft.Prepare(source, Owner, Bench(source))).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            var draft = NativeDropDraft.Prepare(workspace.Read(), Owner, Destination(workspace.Current));
            Publish(journal, workspace, draft, preflight: p => throw new ArgumentException("synthetic branch failure"));
            Check(journal.RedoCount == 1, "unpublished branch cannot consume existing redo");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "old redo survives failed alternate insertion branch");
        }
        private static void ConsentDoesNotSuppressReadback()
        {
            var source = Free("capacitor.ceramic.x7r");
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var draft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            workspace.OnPublish = (p, call) => { };
            Is(Publish(journal, workspace, draft, NativeDropDecision.ConfirmIntentionalShunt), ProjectPublicationOutcome.FailedAndRecovered,
                "explicit short approval never bypasses authoritative complete-document readback");
            Check(journal.UndoCount == 0, "unadopted confirmed short creates no false accepted history entry");
        }
    }
}
