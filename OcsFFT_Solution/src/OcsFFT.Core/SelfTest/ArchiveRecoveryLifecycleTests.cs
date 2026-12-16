using System;
using System.IO;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ArchiveRecoveryLifecycleTests
    {
        public static void Run()
        {
            LoadedArchiveComparison();
            LoadedArchiveRecovery();
            ArchiveCurrentNotLatest();
            NewHistoryDoesNotImportOldEntries();
            RecoveryHistoryCanExport();
            RecoveryHistoryCanReopen();
            ExportedRecoveryUndo();
            ExportedRecoveryRedo();
            OriginalArchiveUnchanged();
            ActualBaselineNotArchiveBaseline();
            OldWorkspaceHistoryRetainedOnFailure();
            OldWorkspaceHistoryStaleOnSuccess();
            MatchedArchiveNoRecoveryNeeded();
            EmptyArchiveRecovery();
            PrunedArchiveRecovery();
            RepeatedEndpointRecoveryExplicit();
            NoSerializedApproval();
            IntegrityNotAuthority();
            RefusedFileReadNoPublication();
            ExportDoesNotExposeConsentToken();
            RecoveryFileContainsUndoActual();
            PathReviewOfRecovery();
        }
        private static ProjectDocumentRecovery Draft(ProjectHistoryArchive archive,LabProject actual)
        {
            return ProjectHistoryWorkspaceReview.Inspect(archive,actual).PrepareRecovery(ProjectRecoveryChoice.UseProposal);
        }
        private static void LoadedArchiveComparison()
        {
            var archive=ProjectHistoryArchive.FromJson(FilledArchive().ToJson());
            var actual=archive.Current();
            actual.Title="newer actual";
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Check(!review.CanImportUnchangedArchive&&review.Conflict.ReplacingProposalLosesWorkspaceEdits,"valid parsed archive cannot bypass newer actual metadata");
        }
        private static void LoadedArchiveRecovery()
        {
            var archive=ProjectHistoryArchive.FromJson(FilledArchive().ToJson());
            var actual=archive.Current();
            actual.Title="newer actual";
            var workspace=new Workspace(actual);
            var result=Publish(Draft(archive,actual),workspace);
            Check(result.Accepted,"separate explicit recovery can use otherwise mismatched archive current");
            Equal(workspace.Current,archive.Current(),"loaded archive whole-document recovery target exact");
        }
        private static void ArchiveCurrentNotLatest()
        {
            var archive=FilledArchive(5,3);
            var actual=archive.Current();
            actual.Title="new actual";
            var workspace=new Workspace(actual);
            Publish(Draft(archive,actual),workspace);
            Equal(workspace.Current,archive.Current(),"recovery honors archive cursor, not unacknowledged future redo endpoint");
            Check(!archive.Entries[4].MatchesAfter(workspace.Current),"archive newest endpoint not silently chosen over stored current");
        }
        private static void NewHistoryDoesNotImportOldEntries()
        {
            var archive=FilledArchive(5,2);
            var actual=archive.Current();
            actual.Title="new actual";
            var workspace=new Workspace(actual);
            var result=Publish(Draft(archive,actual),workspace);
            Check(result.Journal.UndoCount==1&&result.Journal.RedoCount==0&&result.Journal.Revision==1,"recovery creates one real acknowledged replacement, not five imported actions");
        }
        private static void RecoveryHistoryCanExport()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            actual.Title="new actual";
            var workspace=new Workspace(actual);
            var result=Publish(Draft(archive,actual),workspace);
            var exported=result.Journal.ExportArchive(workspace.Current);
            Check(exported.Entries.Count==1&&exported.CurrentFingerprint==archive.CurrentFingerprint,"fresh recovery history portable without retaining unrelated old timeline");
        }
        private static void RecoveryHistoryCanReopen()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            var exported=result.Journal.ExportArchive(workspace.Current);
            SameArchive(ProjectHistoryArchive.FromJson(exported.ToJson()),exported,"recovery timeline archive strict roundtrip");
        }
        private static void ExportedRecoveryUndo()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            var archive=ProjectHistoryArchive.FromJson(result.Journal.ExportArchive(workspace.Current).ToJson());
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Current);
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Actual,"portable recovery undo retains original replaced newer workspace");
        }
        private static void ExportedRecoveryRedo()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish);
            var archive=ProjectHistoryArchive.FromJson(result.Journal.ExportArchive(workspace.Current).ToJson());
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Current);
            restored.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,fixture.Proposed,"portable recovery redo replays approved target, not comparison baseline");
        }
        private static void OriginalArchiveUnchanged()
        {
            var archive=FilledArchive();
            string text=archive.ToJson();
            var actual=archive.Current();
            actual.Title="new actual";
            var workspace=new Workspace(actual);
            var result=Publish(Draft(archive,actual),workspace);
            result.Journal.Undo(workspace.Read,workspace.Publish);
            Check(archive.ToJson()==text,"recovery and its new undo never mutate original archive timeline");
        }
        private static void ActualBaselineNotArchiveBaseline()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            actual.Title="new actual";
            var workspace=new Workspace(actual);
            var result=Publish(Draft(archive,actual),workspace);
            Equal(result.Journal.ReviewUndo().After(),actual,"recovery undo retains actual document at consent time, not oldest archived ancestor");
        }
        private static void OldWorkspaceHistoryRetainedOnFailure()
        {
            var archive=FilledArchive();
            var workspace=new Workspace();
            var old=new ProjectPublicationJournal(workspace.Current);
            Apply(old,workspace,"own edit",-.001);
            var oldArchive=old.ExportArchive(workspace.Current);
            var draft=Draft(archive,workspace.Current);
            var result=draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish,p=>throw new ArgumentException("scene refuses"));
            Check(!result.Accepted&&result.Journal==null,"failed recovery returns no replacement timeline");
            SameArchive(old.ExportArchive(workspace.Current),oldArchive,"old caller-owned timeline unchanged after failed recovery");
        }
        private static void OldWorkspaceHistoryStaleOnSuccess()
        {
            var archive=FilledArchive();
            var workspace=new Workspace();
            var old=new ProjectPublicationJournal(workspace.Current);
            Apply(old,workspace,"own edit",-.001);
            var result=Publish(Draft(archive,workspace.Current),workspace);
            Check(result.Accepted&&!old.Matches(workspace.Current),"successful recovery requires caller to adopt returned new journal explicitly");
            Check(old.UndoCount==1,"old history not silently cleared or rewritten in place");
        }
        private static void MatchedArchiveNoRecoveryNeeded()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Current());
            var result=Publish(Draft(archive,workspace.Current),workspace);
            Check(result.Receipt.Outcome==ProjectPublicationOutcome.NoChange&&workspace.Publications==0,"matching archive current needs no whole-document publication");
        }
        private static void EmptyArchiveRecovery()
        {
            var archive=EmptyArchive();
            var actual=archive.Current();
            actual.Title="new actual title";
            var workspace=new Workspace(actual);
            var result=Publish(Draft(archive,actual),workspace);
            Check(result.Accepted&&result.Journal.UndoCount==1,"empty source timeline still supports separately acknowledged document recovery");
        }
        private static void PrunedArchiveRecovery()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            for(int index=0;index<50;index++) Apply(journal,workspace,"step "+index,.0001);
            var archive=journal.ExportArchive(workspace.Current);
            var actual=archive.Current();
            actual.Title="new actual after export";
            workspace.Current=ProjectPhysicalEdits.Copy(actual);
            var result=Publish(Draft(archive,actual),workspace);
            Check(result.Journal.UndoCount==1&&archive.Entries.Count==48,"recovering pruned archive does not resurrect evicted timeline or import its retained suffix");
        }
        private static void RepeatedEndpointRecoveryExplicit()
        {
            var first=Project(Primitive());
            var middle=Moved(first);
            var last=Moved(first,.02);
            var plans=new[] {new ProjectPublicationPlan("out",first,middle),new ProjectPublicationPlan("back",middle,first),new ProjectPublicationPlan("last",first,last)};
            var archive=new ProjectHistoryArchive(plans,3,3,last);
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,first);
            Check(review.Match==ProjectHistoryWorkspaceMatch.RepeatedRetainedEndpoint,"repeated current document remains ambiguous for cursor inference");
            var workspace=new Workspace(first);
            Check(Publish(review.PrepareRecovery(ProjectRecoveryChoice.UseProposal),workspace).Accepted,"explicit target recovery does not need to invent which repeated old cursor user occupied");
        }
        private static void NoSerializedApproval()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            var approval=Consent(draft,fixture.Actual);
            string archive=new ProjectPublicationJournal(fixture.Actual).ExportArchive(fixture.Actual).ToJson();
            Check(!archive.Contains("Consumed")&&!archive.Contains("PolicyDescription"),"history format never serializes in-process recovery consent");
            Check(!approval.Consumed,"archive export cannot consume recovery consent");
        }
        private static void IntegrityNotAuthority()
        {
            var archive=ProjectHistoryArchive.FromJson(FilledArchive().ToJson());
            var actual=archive.Current();
            actual.Title="user's new actual title";
            Reject(()=>ProjectPublicationJournal.FromArchive(archive,actual),"verified archive checksum does not authorize document replacement by ordinary import");
            Check(Draft(archive,actual).WorkspaceEditsReplaced.Contains("title"),"separate recovery still requires explicit newer-title loss consent");
        }
        private static void RefusedFileReadNoPublication()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"broken-history");
                File.WriteAllText(path,"broken");
                var workspace=new Workspace();
                Reject(()=>ProjectHistoryFile.Read(path),"invalid archive never reaches recovery drafting");
                Check(workspace.Publications==0,"archive parse failure cannot publish fallback document");
            });
        }
        private static void ExportDoesNotExposeConsentToken()
        {
            var fixture=new Three();
            var draft=fixture.Draft();
            string csv=draft.Review.Csv();
            Check(!csv.Contains("ProjectRecoveryApproval")&&!csv.Contains("PolicyDescription"),"comparison export contains no process consent authority");
        }
        private static void RecoveryFileContainsUndoActual()
        {
            InDirectory(directory=>
            {
                var fixture=new Three();
                fixture.Actual.Title="sensitive-pre-recovery-current";
                var workspace=new Workspace(fixture.Actual);
                var result=Publish(fixture.Draft(),workspace);
                string path=Path.Combine(directory,"recovery-history");
                ProjectHistoryFile.Write(path,result.Journal.ExportArchive(workspace.Current));
                Check(File.ReadAllText(path).Contains("sensitive-pre-recovery-current"),"recovery history intentionally retains replaced sensitive document for undo, not a redacted audit log");
            });
        }
        private static void PathReviewOfRecovery()
        {
            var fixture=new Three();
            var workspace=new Workspace(fixture.Actual);
            var result=Publish(fixture.Draft(),workspace);
            var review=ProjectHistoryReview.Inspect(result.Journal.ExportArchive(workspace.Current),ProjectHistoryDirection.Undo);
            Equal(review.Target(),fixture.Actual,"recovery undo appears in ordinary path inspection with actual replaced target");
            Check(review.AnyIntermediateRuntimeInvalidation,"recovery undo path never claims accepted solver trajectory survived replacement");
        }
    }
}
