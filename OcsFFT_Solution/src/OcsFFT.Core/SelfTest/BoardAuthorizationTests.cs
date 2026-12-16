using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardAuthorizationTests
    {
        public static void Run()
        {
            MatchingDocument();
            NewerMetadata();
            MalformedDocument();
            NullDocument();
            ExplicitCoverageRequirement();
            AuthorizationIsNotPublication();
        }
        private static void MatchingDocument()
        {
            var source=Native();
            var draft=Draft(source);
            var plan=draft.Authorize(source);
            Check(plan.MatchesBefore(source),"board authorization binds complete reviewed original");
            Check(plan.MatchesAfter(draft.Candidate()),"board authorization binds exact reviewed after endpoint");
            Check(plan.BeforeFingerprint==draft.Publication().BeforeFingerprint,"authorization does not replan or rebase original");
            Check(plan.AfterFingerprint==draft.Publication().AfterFingerprint,"authorization does not replan geometry after review");
        }
        private static void NewerMetadata()
        {
            var source=Native();
            var draft=Draft(source);
            source.Title="changed after board review";
            Bad(()=>draft.Authorize(source),"newer metadata cannot authorize older board snapshot");
            Check(source.Title=="changed after board review","authorization refusal preserves newer metadata");
            Near(Board(source).Placement.X,0,"authorization refusal preserves authoritative original board pose");
        }
        private static void MalformedDocument()
        {
            var source=Native();
            var draft=Draft(source);
            source.Placements.Remove(Owner);
            Check(!draft.Matches(source),"malformed newer document reports mismatch rather than accepting old board plan");
            Bad(()=>draft.Authorize(source),"malformed newer document cannot authorize board transform");
            Check(!source.Placements.TryGet(Owner,out _),"authorization never repairs malformed newer placement map");
            Check(draft.OriginalDocument().Placements.TryGet(Owner,out _),"malformed current document cannot corrupt frozen original");
        }
        private static void NullDocument()
        {
            var draft=Draft(Native());
            Bad(()=>draft.Matches(null),"null board authorization source has no precondition match");
            Bad(()=>draft.Authorize(null),"null board authorization source cannot approve frozen transform");
            Check(draft.ChangesDocument,"invalid authorization attempt does not rewrite immutable draft");
        }
        private static void ExplicitCoverageRequirement()
        {
            var known=Draft(Native());
            known.RequireCompleteBodyCoverage();
            Check(known.BodyCoverageComplete,"known native-only scene can satisfy explicit coverage requirement");
            var partial=Draft(MixedBodyFixture.Unknown(Native()));
            Check(!partial.BodyCoverageComplete,"unknown obstacle makes optional complete-body requirement unavailable");
            Closed(()=>partial.RequireCompleteBodyCoverage(),"known-body policy cannot masquerade as complete geometry inventory");
            Check(partial.Authorize(partial.OriginalDocument()).ChangesDocument,"incomplete coverage remains explicit but does not erase existing known-body permission");
        }
        private static void AuthorizationIsNotPublication()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var draft=Draft(source);
            var first=draft.Authorize(workspace.Read());
            var second=draft.Authorize(workspace.Read());
            Check(workspace.Publications==0,"repeated board authorization invokes no external publisher");
            Check(first.AfterFingerprint==second.AfterFingerprint,"repeated authorization returns same frozen reviewed candidate");
            Same(workspace.Current,source,"authorization alone never moves authoritative board");
            var exported=first.After();
            exported.Title="mutated authorization export";
            Check(second.After().Title!="mutated authorization export","authorization exports remain independent private document snapshots");
        }
    }
}
