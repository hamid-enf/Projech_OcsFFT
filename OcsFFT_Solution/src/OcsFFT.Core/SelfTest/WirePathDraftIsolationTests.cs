using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathDraftIsolationTests
    {
        public static void Run()
        {
            CallerSource();
            CandidateExport();
            OriginalExport();
            PublicationExport();
            StaleAppearance();
            StaleOtherDocumentSection();
            FreshAuthorization();
            RepeatedPreparation();
        }
        private static void CallerSource()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Clear());
            source.Title="mutated source";
            source.WireRoutes.Remove(Id);
            Check(draft.Candidate().Title!="mutated source","draft candidate freezes original metadata");
            Check(Route(draft.Candidate()).ControlPoints.Count==0,"draft candidate survives caller source route deletion");
            Check(Route(draft.OriginalDocument()).ControlPoints.Count==2,"draft before endpoint survives caller route deletion");
            Check(!draft.Matches(source),"caller source mutation causes stale precondition");
        }
        private static void CandidateExport()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Append(P()));
            var candidate=draft.Candidate();
            candidate.Title="mutated candidate";
            candidate.WireRoutes.Set(Route(candidate).WithControlPoints(Array.Empty<WireRoutePoint>()));
            Check(draft.Candidate().Title!="mutated candidate","candidate metadata export does not alias private snapshot");
            Check(Route(draft.Candidate()).ControlPoints.Count==3,"candidate map export does not alias private snapshot");
            Check(draft.Authorize(source).MatchesAfter(draft.Candidate()),"candidate export mutation cannot alter authorized endpoint");
        }
        private static void OriginalExport()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Clear());
            var before=draft.OriginalDocument();
            before.Title="mutated before";
            before.WireRoutes.Remove(Id);
            Same(draft.OriginalDocument(),source,"before export mutation cannot rewrite frozen original");
            Check(draft.Matches(source),"before export mutation cannot corrupt matching authoritative source");
            Check(draft.Publication().MatchesBefore(source),"publication still binds true source after before-export mutation");
        }
        private static void PublicationExport()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Clear());
            var first=draft.Publication();
            first.After().WireRoutes.Remove(Id);
            first.Before().Title="mutated plan export";
            var second=draft.Publication();
            Check(first.BeforeFingerprint==second.BeforeFingerprint,"independent plan exports bind identical original fingerprint");
            Check(first.AfterFingerprint==second.AfterFingerprint,"independent plan exports bind identical candidate fingerprint");
            Check(second.MatchesBefore(source),"plan export mutation never changes original draft precondition");
        }
        private static void StaleAppearance()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Clear());
            source.WireRoutes.Set(Route(source).WithAppearance(0xFF112233u,.0009));
            Check(!draft.Matches(source),"newer route colour/radius invalidates old geometry draft");
            Bad(()=>draft.Authorize(source),"old geometry draft cannot revert newer appearance");
            Check(Route(source).ColorArgb==0xFF112233u,"stale authorization preserves new colour");
            Near(Route(source).RadiusMetres,.0009,"stale authorization preserves new radius");
        }
        private static void StaleOtherDocumentSection()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Clear());
            source.AmbientCelsius+=1;
            Check(!draft.Matches(source),"newer environment invalidates whole-document precondition");
            Bad(()=>draft.Authorize(source),"old route candidate cannot overwrite newer environment");
            Near(draft.OriginalDocument().AmbientCelsius+1,source.AmbientCelsius,"newer environment remains authoritative");
            Bad(()=>draft.Authorize(null),"null current document cannot authorize frozen route edit");
        }
        private static void FreshAuthorization()
        {
            var source=Source();
            var draft=Draft(source,WirePathEdit.Append(P()));
            var fresh=LabProject.FromJson(source.ToJson());
            Check(fresh.Ok,"fixture original can strictly reopen");
            Check(draft.Matches(fresh.Project),"semantic canonical source matches across object identities");
            var plan=draft.Authorize(fresh.Project);
            Check(plan.MatchesBefore(source),"authorization accepts exact reopened source not only original reference");
            Check(plan.MatchesAfter(draft.Candidate()),"authorization retains exact frozen after endpoint");
        }
        private static void RepeatedPreparation()
        {
            var source=Source();
            var first=Draft(source,WirePathEdit.Append(P())).Publication();
            for(int i=0;i<8;i++)
            {
                var next=Draft(source,WirePathEdit.Append(P())).Publication();
                Check(next.BeforeFingerprint==first.BeforeFingerprint,"same source preparations freeze identical canonical before");
                Check(next.AfterFingerprint==first.AfterFingerprint,"same instruction preparations freeze identical canonical after");
            }
            Check(Route(source).ControlPoints.Count==2,"repeated private preparations never accumulate source edits");
        }
    }
}
