using System;
using System.Linq;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ConflictExportBoundaryTests
    {
        public static void Run()
        {
            CsvHeader();
            CsvSummaryAndDetail();
            CsvNoRawTitle();
            CsvNoRawState();
            CsvNoRawReference();
            CsvContainsStableOwnerIdentity();
            ReportContainsStableOwnerIdentity();
            CsvDeterministic();
            CsvCultureIndependent();
            ReadOnlyScopeReport();
            NoMergeClaim();
            NoSafetyClaim();
            NoAncestryClaim();
            CompleteDetailsGuard();
            BoundedDetailRows();
            OmittedRowsReported();
            SummarySurvivesTruncation();
            LossConsentSurvivesTruncation();
            StrictPolicyRejectsTruncation();
            CoarseExplicitPolicyStillAvailable();
            TruncationDeterministic();
            UnchangedRowsDoNotConsumeBudget();
            InternalUnchangedRecordRefused();
            DirectRecordExistence();
            JsonEscapedTitleDigest();
            UnicodeTitleLength();
        }
        private static void CsvHeader()
        {
            string csv=new Three().Review().Csv();
            Check(csv.StartsWith("scope,section,key,disposition,baseline_exists,proposal_exists,workspace_exists,baseline_sha256,proposal_sha256,workspace_sha256,loses_workspace_edit"),"conflict export stable explicit column schema");
        }
        private static void CsvSummaryAndDetail()
        {
            string csv=new Three().Review().Csv();
            Check(csv.Contains("section,\"placements\",\"\",ProposalOnly"),"CSV summary row distinguished by scope");
            Check(csv.Contains("record,\"placements\",\""+Owner.Value+"\",ProposalOnly"),"CSV keyed row names actual owner and record scope");
        }
        private static void CsvNoRawTitle()
        {
            var review=Titles("private-base-title","private-proposal-title","private-workspace-title");
            string csv=review.Csv();
            Check(!csv.Contains("private-base-title")&&!csv.Contains("private-proposal-title")&&!csv.Contains("private-workspace-title"),"conflict CSV exports metadata digests, never raw titles");
        }
        private static void CsvNoRawState()
        {
            var fixture=new Three();
            fixture.Actual.State=new StateSnapshot();
            fixture.Actual.State.Set(new StateVariableId("private.state.id"),.123456789);
            string csv=fixture.Review().Csv();
            Check(!csv.Contains("private.state.id")&&!csv.Contains("0.123456789"),"saved state identifiers and raw values not copied into summary export");
        }
        private static void CsvNoRawReference()
        {
            var fixture=new Three();
            fixture.Proposed.Graph.Component(Owner).Reference="secret-reference-918";
            Check(!fixture.Review().Csv().Contains("secret-reference-918"),"component reference content not included in keyed export");
        }
        private static void CsvContainsStableOwnerIdentity()
        {
            Check(new Three().Review().Csv().Contains(Owner.Value),"conflict export intentionally includes stable record identities, not anonymous row indices");
        }
        private static void ReportContainsStableOwnerIdentity()
        {
            var review=new Three().Review();
            string report=review.Describe();
            Check(report.Contains("placements/"+Owner.Value),"human conflict report identifies changed owner without requiring CSV export");
            Check(!report.Contains("newer workspace title"),"human keyed report does not print raw metadata values");
        }
        private static void CsvDeterministic()
        {
            var review=new Three().Review();
            Check(review.Csv()==review.Csv(),"repeated conflict export deterministic without timestamps");
            var second=ProjectDocumentConflictReview.Inspect(review.Baseline(),review.Proposal(),review.Workspace());
            Check(second.Csv()==review.Csv(),"equivalent reopened documents produce identical structured conflict export");
        }
        private static void CsvCultureIndependent()
        {
            var previous=CultureInfo.CurrentCulture;
            try
            {
                var review=new Three().Review();
                string expected=review.Csv();
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fa-IR");
                Check(review.Csv()==expected,"conflict CSV independent of ambient localized numeric formatting");
            }
            finally { CultureInfo.CurrentCulture=previous; }
        }
        private static void ReadOnlyScopeReport()
        {
            var fixture=new Three();
            string actual=fixture.Actual.ToJson();
            fixture.Review().Describe();
            Check(fixture.Actual.ToJson()==actual,"formatting comparison report cannot replace current workspace");
        }
        private static void NoMergeClaim()
        {
            Check(new Three().Review().Describe().Contains("no merge was performed"),"comparison report does not claim a merged candidate exists");
        }
        private static void NoSafetyClaim()
        {
            Check(new Three().Review().Describe().Contains("not a safety or solver acceptance certificate"),"conflict-free classification is not safety acceptance");
        }
        private static void NoAncestryClaim()
        {
            Check(new Three().Review().Describe().Contains("No ancestry is inferred"),"three-document baseline is comparison context, not inferred revision ancestry");
        }
        private static ProjectDocumentConflictReview LargeReview(bool workspaceChanges=false)
        {
            var source=NativeSource();
            var changed=ProjectPhysicalEdits.Copy(source);
            for(int index=0;index<ProjectDocumentConflictReview.MaximumDetailRows+2;index++)
                changed.Graph.AddNet(new NetId("review.net."+index.ToString("D5",CultureInfo.InvariantCulture)),false);
            return workspaceChanges?ProjectDocumentConflictReview.Inspect(source,source,changed):
                ProjectDocumentConflictReview.Inspect(source,changed,source);
        }
        private static void CompleteDetailsGuard()
        {
            var review=new Three().Review();
            review.RequireCompleteDetails();
            Check(review.DetailRowsComplete&&review.OmittedDetailRows==0,"small comparison has complete declared keyed detail scope");
        }
        private static void BoundedDetailRows()
        {
            var review=LargeReview();
            Check(review.Details.Count==ProjectDocumentConflictReview.MaximumDetailRows,"detail export never exceeds fixed row budget");
            Check(!review.DetailRowsComplete,"budget limit is not silently reported as complete comparison");
        }
        private static void OmittedRowsReported()
        {
            var review=LargeReview();
            Check(review.OmittedDetailRows==2,"omitted detail rows counted rather than discarded without trace");
            Invalid(()=>review.RequireCompleteDetails(),"truncated detail inventory cannot satisfy complete-detail guard");
            Check(review.Describe().Contains("omitted: 2"),"human report explicitly names omitted detail count");
        }
        private static void SummarySurvivesTruncation()
        {
            var review=LargeReview();
            Check(review.Sections.Count==1&&review.Sections[0].Section=="nets","all top-level section summaries remain complete when keyed details truncate");
            Disposition(review.Sections[0],ProjectConflictDisposition.ProposalOnly,"large net map summary disposition");
        }
        private static void LossConsentSurvivesTruncation()
        {
            var review=LargeReview(true);
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            Check(draft.WorkspaceEditsReplaced.SequenceEqual(new[] {"nets"}),"consent loss inventory derives from complete section summaries, not truncated detail subset");
            Reject(()=>draft.Approve(review.Workspace(),Array.Empty<string>()),"omitted net rows cannot hide workspace edits from required consent");
        }
        private static void StrictPolicyRejectsTruncation()
        {
            var review=LargeReview();
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            var policy=new ProjectRecoveryPolicy(requireCompleteKeyedDetails:true);
            Invalid(()=>draft.Approve(review.Workspace(),draft.WorkspaceEditsReplaced,policy),"strict complete-detail policy cannot approve truncated keyed inspection");
        }
        private static void CoarseExplicitPolicyStillAvailable()
        {
            var review=LargeReview();
            var draft=ProjectDocumentRecovery.Prepare(review,ProjectRecoveryChoice.UseProposal);
            var approval=draft.Approve(review.Workspace(),draft.WorkspaceEditsReplaced,ProjectRecoveryPolicy.WholeDocument);
            Check(!approval.Consumed,"whole-target explicit policy permits separate consent without pretending keyed detail completion");
        }
        private static void TruncationDeterministic()
        {
            var review=LargeReview();
            string last=review.Details[review.Details.Count-1].Key;
            var second=ProjectDocumentConflictReview.Inspect(review.Baseline(),review.Proposal(),review.Workspace());
            Check(last==second.Details[second.Details.Count-1].Key&&second.OmittedDetailRows==review.OmittedDetailRows,"fixed ordinal row limit stable across reopened documents");
        }
        private static void UnchangedRowsDoNotConsumeBudget()
        {
            var source=NativeSource();
            for(int index=0;index<ProjectDocumentConflictReview.MaximumDetailRows+2;index++)
                source.Graph.AddNet(new NetId("unchanged.net."+index),false);
            var target=ProjectPhysicalEdits.Copy(source);
            target.Graph.Net(new NetId("unchanged.net.0")).Name="changed label";
            var review=ProjectDocumentConflictReview.Inspect(source,target,source);
            Check(review.DetailRowsComplete&&review.Details.Count==1,"unchanged net records do not exhaust changed-detail budget");
        }
        private static void InternalUnchangedRecordRefused()
        {
            Reject(()=>new ProjectConflictRecord("title","",true,"same","same","same"),"unchanged internal record cannot be classified as false workspace-only change");
        }
        private static void DirectRecordExistence()
        {
            var row=new ProjectConflictRecord("components","owner",false,null,"{}",null);
            Check(!row.BaselineExists&&row.ProposalExists&&!row.WorkspaceExists,"record existence tracked independently from JSON record content");
            Check(row.ProposalCharacters==2&&row.ProposalDigest.Length==64,"present empty JSON object still has measured length and digest");
        }
        private static void JsonEscapedTitleDigest()
        {
            var review=Titles("a\"b","new","a\"b");
            var row=Section(review,"title");
            Check(row.BaselineCharacters>3,"title record length includes actual canonical JSON escaping");
            Check(!review.Csv().Contains("a\"b"),"escaped metadata still exported only as digest");
        }
        private static void UnicodeTitleLength()
        {
            var review=Titles("قطعه","new","قطعه");
            var row=Section(review,"title");
            Check(row.BaselineExists&&row.BaselineDigest==row.WorkspaceDigest,"Unicode title comparison uses exact canonical content");
            Check(row.BaselineCharacters>=6,"Unicode title length is canonical character count, not UTF8 byte count assumption");
        }
    }
}
