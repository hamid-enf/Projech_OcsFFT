using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RecoveryReviewFixture
    {
        internal sealed class Three
        {
            internal LabProject Baseline;
            internal LabProject Proposed;
            internal LabProject Actual;
            internal Three()
            {
                Baseline=Project(Primitive());
                Proposed=Moved(Baseline,.01);
                Actual=ProjectPhysicalEdits.Copy(Baseline);
                Actual.Title="newer workspace title";
            }
            internal ProjectDocumentConflictReview Review()
            {
                return ProjectDocumentConflictReview.Inspect(Baseline,Proposed,Actual);
            }
            internal ProjectDocumentRecovery Draft(ProjectRecoveryChoice choice=ProjectRecoveryChoice.UseProposal)
            {
                return ProjectDocumentRecovery.Prepare(Review(),choice);
            }
        }
        internal static ProjectConflictRecord Section(ProjectDocumentConflictReview review,string name)
        {
            return review.Sections.Single(row=>row.Section==name);
        }
        internal static ProjectConflictRecord Detail(ProjectDocumentConflictReview review,string name,string key)
        {
            return review.Details.Single(row=>row.Section==name&&row.Key==key);
        }
        internal static ProjectDocumentConflictReview Titles(string baseline,string proposed,string workspace)
        {
            var first=Project(Primitive());
            var second=ProjectPhysicalEdits.Copy(first);
            var third=ProjectPhysicalEdits.Copy(first);
            first.Title=baseline;
            second.Title=proposed;
            third.Title=workspace;
            return ProjectDocumentConflictReview.Inspect(first,second,third);
        }
        internal static ProjectRecoveryApproval Consent(ProjectDocumentRecovery draft,LabProject actual)
        {
            return draft.Approve(actual,draft.WorkspaceEditsReplaced);
        }
        internal static ProjectRecoveryResult Publish(ProjectDocumentRecovery draft,Workspace workspace)
        {
            return draft.Publish(Consent(draft,workspace.Current),workspace.Read,workspace.Publish);
        }
        internal static void Disposition(ProjectConflictRecord record,ProjectConflictDisposition expected,string message)
        {
            Check(record.Disposition==expected,message+" disposition");
            bool loses=expected==ProjectConflictDisposition.WorkspaceOnly||expected==ProjectConflictDisposition.Diverged;
            Check(record.ReplacingWithProposalLosesWorkspaceEdit==loses,message+" overwrite classification");
            Check(record.ProposalDiffersFromWorkspace==(expected!=ProjectConflictDisposition.Converged),message+" proposal/workspace relation");
        }
        internal static ProjectDocumentConflictReview OwnerStates(bool baseline,bool proposed,bool actual)
        {
            var present=Project(Primitive());
            var absent=ProjectPhysicalEdits.Remove(present,Owner);
            return ProjectDocumentConflictReview.Inspect(baseline?present:absent,proposed?present:absent,actual?present:absent);
        }
    }
}
