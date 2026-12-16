using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ConflictSectionClassificationTests
    {
        public static void Run()
        {
            AllEqual();
            ProposalOnly();
            WorkspaceOnly();
            Converged();
            Diverged();
            DistinctSections();
            SameSectionDifferentOwners();
            SectionCategories();
            BaselineMatchesProposal();
            BaselineMatchesWorkspace();
            ProposalMatchesWorkspace();
            WholeDocumentMatches();
            SectionOrdering();
            NoDuplicateSections();
            ReadOnlySections();
            ReadOnlyDetails();
            ReadOnlyOverwriteNames();
            WorkspaceOnlyCountsAsLoss();
            DivergedCountsAsLoss();
            ConvergedNotLoss();
            ProposalOnlyNotLoss();
            NullBaseline();
            NullProposal();
            NullWorkspace();
            BaselineDetached();
            ProposalDetached();
            WorkspaceDetached();
            CallerSourceMutation();
            ExactWorkspaceGuard();
            GuardChecksMetadata();
        }
        private static void AllEqual()
        {
            var review=Titles("same","same","same");
            Check(review.Sections.Count==0&&review.Details.Count==0,"identical documents have no invented delta rows");
            Check(review.ProposalMatchesWorkspace&&review.WorkspaceMatchesBaseline&&review.ProposalMatchesBaseline,"all pairwise document equalities reported");
        }
        private static void ProposalOnly()
        {
            var review=Titles("base","proposal","base");
            Disposition(Section(review,"title"),ProjectConflictDisposition.ProposalOnly,"proposal-only metadata edit");
            Check(!review.ReplacingProposalLosesWorkspaceEdits,"proposal-only edit overwrites no later workspace change");
        }
        private static void WorkspaceOnly()
        {
            var review=Titles("base","base","workspace");
            Disposition(Section(review,"title"),ProjectConflictDisposition.WorkspaceOnly,"workspace-only metadata edit");
            Check(!review.HasDivergedSections&&review.ReplacingProposalLosesWorkspaceEdits,"workspace-only loss not mislabeled two-sided divergence");
        }
        private static void Converged()
        {
            var review=Titles("base","same new title","same new title");
            Disposition(Section(review,"title"),ProjectConflictDisposition.Converged,"independently equal result");
            Check(review.ProposalMatchesWorkspace&&!review.ProposalMatchesBaseline,"convergence differs from unchanged baseline");
        }
        private static void Diverged()
        {
            var review=Titles("base","proposal","workspace");
            Disposition(Section(review,"title"),ProjectConflictDisposition.Diverged,"different results from comparison baseline");
            Check(review.HasDivergedSections&&review.ReplacingProposalLosesWorkspaceEdits,"divergent edit requires explicit loss acknowledgement");
        }
        private static void DistinctSections()
        {
            var review=new Three().Review();
            Disposition(Section(review,"placements"),ProjectConflictDisposition.ProposalOnly,"proposal moves owner");
            Disposition(Section(review,"title"),ProjectConflictDisposition.WorkspaceOnly,"workspace edits title");
            Check(!review.HasDivergedSections&&review.ReplacingProposalLosesWorkspaceEdits,"disjoint-looking sections still lose workspace edit on whole-document replacement");
        }
        private static void SameSectionDifferentOwners()
        {
            var source=ProjectPhysicalEdits.Add(Project(Primitive()),Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var proposed=Moved(source,.01);
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Placements.Set(Other,new Placement(-.19,-.2,.03,0));
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,actual);
            Disposition(Section(review,"placements"),ProjectConflictDisposition.Diverged,"same map section changed on both sides");
            Disposition(Detail(review,"placements",Owner.Value),ProjectConflictDisposition.ProposalOnly,"first owner isolated detail");
            Disposition(Detail(review,"placements",Other.Value),ProjectConflictDisposition.WorkspaceOnly,"second owner isolated detail");
        }
        private static void SectionCategories()
        {
            var review=new Three().Review();
            Check(Section(review,"placements").SectionKind==ProjectDocumentSectionKind.Placement,"placement category preserved in conflict summary");
            Check(Section(review,"title").SectionKind==ProjectDocumentSectionKind.Metadata,"metadata category preserved in conflict summary");
        }
        private static void BaselineMatchesProposal()
        {
            var review=Titles("same","same","different");
            Check(review.ProposalMatchesBaseline&&!review.WorkspaceMatchesBaseline,"unchanged proposal explicitly reported");
        }
        private static void BaselineMatchesWorkspace()
        {
            var review=Titles("same","different","same");
            Check(review.WorkspaceMatchesBaseline&&!review.ProposalMatchesBaseline,"unchanged workspace explicitly reported");
        }
        private static void ProposalMatchesWorkspace()
        {
            var review=Titles("base","new","new");
            Check(review.ProposalMatchesWorkspace&&review.ProposalFingerprint==review.WorkspaceFingerprint,"same resulting document identified by full fingerprint");
        }
        private static void WholeDocumentMatches()
        {
            var fixture=new Three();
            var review=fixture.Review();
            Check(review.BaselineFingerprint!=review.ProposalFingerprint&&review.ProposalFingerprint!=review.WorkspaceFingerprint,"fingerprints cover whole documents rather than one section");
        }
        private static void SectionOrdering()
        {
            var fixture=new Three();
            fixture.Proposed.AmbientCelsius=35;
            fixture.Actual.AppVersion="different version";
            var names=fixture.Review().Sections.Select(r=>r.Section).ToArray();
            Check(names.SequenceEqual(names.OrderBy(n=>n,StringComparer.Ordinal)),"summary sections sorted ordinally for deterministic inspection");
        }
        private static void NoDuplicateSections()
        {
            var review=Titles("first","second","third");
            Check(review.Sections.Count==1&&review.Sections.Select(r=>r.Section).Distinct().Count()==1,"two-sided edits produce one summary row, not duplicated one-sided rows");
        }
        private static void ReadOnlySections()
        {
            var sections=(IList<ProjectConflictRecord>)new Three().Review().Sections;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>sections.Clear(),"summary section collection immutable");
        }
        private static void ReadOnlyDetails()
        {
            var details=(IList<ProjectConflictRecord>)new Three().Review().Details;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>details.RemoveAt(0),"keyed detail collection immutable");
        }
        private static void ReadOnlyOverwriteNames()
        {
            var names=(IList<string>)new Three().Review().OverwrittenWorkspaceSections;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>names.Add("fake"),"overwrite section consent inventory immutable");
        }
        private static void WorkspaceOnlyCountsAsLoss()
        {
            var review=Titles("old","old","newer");
            Check(review.OverwrittenWorkspaceSections.SequenceEqual(new[] {"title"}),"unchanged proposal still replaces newer actual title");
        }
        private static void DivergedCountsAsLoss()
        {
            var review=Titles("old","proposal","newer");
            Check(review.OverwrittenWorkspaceSections.SequenceEqual(new[] {"title"}),"two-sided title change included in consent inventory");
        }
        private static void ConvergedNotLoss()
        {
            var review=Titles("old","newer","newer");
            Check(review.OverwrittenWorkspaceSections.Count==0,"equal resulting title does not require fictitious overwrite acknowledgement");
        }
        private static void ProposalOnlyNotLoss()
        {
            var review=Titles("old","newer","old");
            Check(review.OverwrittenWorkspaceSections.Count==0,"proposal-only title needs no lost-workspace-edit acknowledgement");
        }
        private static void NullBaseline()
        {
            var source=Project(Primitive());
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentConflictReview.Inspect(null,source,source),"comparison baseline required");
        }
        private static void NullProposal()
        {
            var source=Project(Primitive());
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentConflictReview.Inspect(source,null,source),"comparison proposal required");
        }
        private static void NullWorkspace()
        {
            var source=Project(Primitive());
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentConflictReview.Inspect(source,source,null),"comparison workspace required");
        }
        private static void BaselineDetached()
        {
            var review=new Three().Review();
            review.Baseline().Title="changed returned baseline";
            Check(review.Baseline().Title!="changed returned baseline","baseline getter cannot mutate private comparison document");
        }
        private static void ProposalDetached()
        {
            var review=new Three().Review();
            review.Proposal().Title="changed returned proposal";
            Check(review.Proposal().Title!="changed returned proposal","proposal getter cannot mutate private comparison document");
        }
        private static void WorkspaceDetached()
        {
            var review=new Three().Review();
            review.Workspace().Title="changed returned workspace";
            Check(review.Workspace().Title=="newer workspace title","workspace getter returns detached exact comparison snapshot");
        }
        private static void CallerSourceMutation()
        {
            var fixture=new Three();
            var review=fixture.Review();
            string before=review.Describe();
            fixture.Baseline.Title="different baseline";
            fixture.Proposed.Title="different proposed";
            fixture.Actual.Title="different actual";
            Check(review.Describe()==before,"all three source documents frozen before later caller mutation");
        }
        private static void ExactWorkspaceGuard()
        {
            var fixture=new Three();
            var review=fixture.Review();
            review.RequireWorkspace(fixture.Actual);
            Check(review.MatchesWorkspace(fixture.Actual),"exact workspace accepted for later consent");
        }
        private static void GuardChecksMetadata()
        {
            var fixture=new Three();
            var review=fixture.Review();
            fixture.Actual.Title="even newer title";
            Invalid(()=>review.RequireWorkspace(fixture.Actual),"review cannot authorize newer metadata through graph-only match");
        }
    }
}
