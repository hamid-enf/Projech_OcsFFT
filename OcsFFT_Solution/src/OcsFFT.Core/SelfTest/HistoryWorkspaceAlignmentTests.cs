using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryWorkspaceAlignmentTests
    {
        public static void Run()
        {
            ExactCurrent();
            OldestEndpoint();
            IntermediateEndpoint();
            LatestEndpoint();
            UnknownDocument();
            RepeatedEndpoint();
            RepeatedCurrentStillImportable();
            EmptyMatchingArchive();
            EmptyDifferentArchive();
            NoUniqueMatch();
            UniqueMatchNotImportPermission();
            StaleReviewCannotImport();
            ExactCopyCanImport();
            NullArchive();
            NullWorkspace();
            ReadOnlyMatches();
            DoesNotMoveArchiveCursor();
            DoesNotPublishWorkspace();
            BaselineOldestRetained();
            PrunedOldestNotOriginal();
            RecoveryKeepsWorkspace();
            RecoveryUsesArchiveCurrent();
            RecoveryUsesComparisonBaseline();
            NoInferredHistory();
            NoAncestryClaim();
            ReportAlignment();
        }
        private static void ExactCurrent()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Current());
            Check(review.Match==ProjectHistoryWorkspaceMatch.ArchiveCurrent&&review.CanImportUnchangedArchive,"exact archive current permits unchanged import");
            Check(review.RequireUniqueRetainedCursor()==archive.Cursor,"unique current document identifies exact retained cursor");
        }
        private static void OldestEndpoint()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Entries[0].Before());
            Check(review.Match==ProjectHistoryWorkspaceMatch.UniqueRetainedEndpoint&&review.RequireUniqueRetainedCursor()==0,"oldest retained endpoint identified without replay");
        }
        private static void IntermediateEndpoint()
        {
            var archive=FilledArchive(5,0);
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Entries[1].After());
            Check(review.Match==ProjectHistoryWorkspaceMatch.UniqueRetainedEndpoint&&review.RequireUniqueRetainedCursor()==2,"intermediate retained endpoint identified precisely");
        }
        private static void LatestEndpoint()
        {
            var archive=FilledArchive(5,2);
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Entries[4].After());
            Check(review.RequireUniqueRetainedCursor()==5&&!review.CanImportUnchangedArchive,"newest chain endpoint is not archive current when cursor undone");
        }
        private static void UnknownDocument()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            actual.Title="not any retained document";
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Check(review.Match==ProjectHistoryWorkspaceMatch.NoRetainedEndpoint&&review.MatchingCursors.Count==0,"newer metadata prevents false endpoint alignment");
        }
        private static ProjectHistoryArchive RepeatedArchive(bool currentAtRepeat)
        {
            var first=Project(Primitive());
            var second=Moved(first,.01);
            var third=Moved(first,.02);
            var plans=new[] {new ProjectPublicationPlan("out",first,second),new ProjectPublicationPlan("back",second,first),
                new ProjectPublicationPlan("later",first,third)};
            return new ProjectHistoryArchive(plans,currentAtRepeat?2:3,3,currentAtRepeat?first:third);
        }
        private static void RepeatedEndpoint()
        {
            var archive=RepeatedArchive(false);
            var first=archive.Entries[0].Before();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,first);
            Check(review.Match==ProjectHistoryWorkspaceMatch.RepeatedRetainedEndpoint&&review.MatchingCursors.Count==2,"repeated equal documents expose cursor ambiguity");
            Invalid(()=>review.RequireUniqueRetainedCursor(),"cannot infer which repeated endpoint user intended");
        }
        private static void RepeatedCurrentStillImportable()
        {
            var archive=RepeatedArchive(true);
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Current());
            Check(review.Match==ProjectHistoryWorkspaceMatch.ArchiveCurrent&&review.CanImportUnchangedArchive,"stored explicit current cursor resolves import despite document appearing twice");
            Invalid(()=>review.RequireUniqueRetainedCursor(),"archive-current match does not erase repeated endpoint ambiguity");
        }
        private static void EmptyMatchingArchive()
        {
            var archive=EmptyArchive();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Current());
            Check(review.Match==ProjectHistoryWorkspaceMatch.ArchiveCurrent&&review.RequireUniqueRetainedCursor()==0,"empty matching timeline identifies baseline cursor zero");
        }
        private static void EmptyDifferentArchive()
        {
            var archive=EmptyArchive();
            var actual=archive.Current();
            actual.Title="different baseline";
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Check(review.Match==ProjectHistoryWorkspaceMatch.NoRetainedEndpoint&&!review.CanImportUnchangedArchive,"empty archive does not invent match for different workspace");
        }
        private static void NoUniqueMatch()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            actual.Title="different";
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Invalid(()=>review.RequireUniqueRetainedCursor(),"no endpoint cannot be coerced to cursor zero");
        }
        private static void UniqueMatchNotImportPermission()
        {
            var archive=FilledArchive();
            var actual=archive.Entries[0].Before();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Check(review.RequireUniqueRetainedCursor()==0,"earlier endpoint uniquely recognized");
            Invalid(()=>review.RequireUnchangedArchiveImport(actual),"matching earlier endpoint does not authorize silently moving archived cursor");
        }
        private static void StaleReviewCannotImport()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            actual.Title="edited after alignment";
            Invalid(()=>review.RequireUnchangedArchiveImport(actual),"later workspace edit invalidates even previously exact current match");
        }
        private static void ExactCopyCanImport()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            review.RequireUnchangedArchiveImport(ProjectPhysicalEdits.Copy(actual));
            Check(review.ArchiveRevision==archive.Revision,"alignment retains archived generation without minting new acknowledgement");
        }
        private static void NullArchive()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryWorkspaceReview.Inspect(null,Project(Primitive())),"alignment requires archive");
        }
        private static void NullWorkspace()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryWorkspaceReview.Inspect(EmptyArchive(),null),"alignment requires authoritative document");
        }
        private static void ReadOnlyMatches()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Current());
            var list=(IList<int>)review.MatchingCursors;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Add(0),"caller cannot add fake matching cursor");
        }
        private static void DoesNotMoveArchiveCursor()
        {
            var archive=FilledArchive();
            string text=archive.ToJson();
            ProjectHistoryWorkspaceReview.Inspect(archive,archive.Entries[0].Before()).Describe();
            Check(archive.ToJson()==text,"diagnostic alignment cannot rewrite archive cursor or current document");
        }
        private static void DoesNotPublishWorkspace()
        {
            var archive=FilledArchive();
            var workspace=new Workspace(archive.Entries[0].Before());
            ProjectHistoryWorkspaceReview.Inspect(archive,workspace.Current);
            Check(workspace.Publications==0&&workspace.Reads==0,"alignment has no publisher or authoritative callback capability");
        }
        private static void BaselineOldestRetained()
        {
            var archive=FilledArchive();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Current());
            Equal(review.Conflict.Baseline(),archive.Entries[0].Before(),"comparison baseline explicitly oldest retained chain document");
        }
        private static void PrunedOldestNotOriginal()
        {
            var workspace=new Workspace();
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(workspace.Current);
            for(int index=0;index<50;index++) Apply(journal,workspace,"step "+index,.0001);
            var archive=journal.ExportArchive(workspace.Current);
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,original);
            Check(review.Match==ProjectHistoryWorkspaceMatch.NoRetainedEndpoint,"evicted original not falsely recognized as retained cursor zero");
            Check(!review.Conflict.Baseline().ToJson().Equals(original.ToJson()),"pruned comparison baseline differs from original project");
        }
        private static void RecoveryKeepsWorkspace()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            actual.Title="different current";
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Equal(review.PrepareRecovery(ProjectRecoveryChoice.KeepWorkspace).Target(),actual,"alignment keep choice preserves newer actual document");
        }
        private static void RecoveryUsesArchiveCurrent()
        {
            var archive=FilledArchive();
            var actual=archive.Entries[0].Before();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Equal(review.PrepareRecovery(ProjectRecoveryChoice.UseProposal).Target(),archive.Current(),"alignment proposal choice uses stored archive current, not newest chain endpoint");
        }
        private static void RecoveryUsesComparisonBaseline()
        {
            var archive=FilledArchive();
            var actual=archive.Current();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            Equal(review.PrepareRecovery(ProjectRecoveryChoice.UseComparisonBaseline).Target(),archive.Entries[0].Before(),"alignment baseline choice explicit oldest retained document");
        }
        private static void NoInferredHistory()
        {
            var archive=FilledArchive();
            var actual=archive.Entries[0].Before();
            var review=ProjectHistoryWorkspaceReview.Inspect(archive,actual);
            var workspace=new Workspace(actual);
            var result=Publish(review.PrepareRecovery(ProjectRecoveryChoice.UseProposal),workspace);
            Check(result.Journal.UndoCount==1&&result.Journal.RedoCount==0,"recovery creates one fresh acknowledged replacement, not skipped imported timeline");
        }
        private static void NoAncestryClaim()
        {
            var archive=FilledArchive();
            string report=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Current()).Describe();
            Check(report.Contains("not necessarily the original project or a proven common ancestor"),"comparison baseline not misrepresented as proven shared ancestry");
        }
        private static void ReportAlignment()
        {
            var archive=FilledArchive();
            string report=ProjectHistoryWorkspaceReview.Inspect(archive,archive.Entries[0].Before()).Describe();
            Check(report.Contains("UniqueRetainedEndpoint")&&report.Contains("diagnostic only"),"earlier endpoint report explicitly diagnostic rather than implicit attach action");
        }
    }
}
