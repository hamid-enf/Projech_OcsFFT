using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathPresentationTests
    {
        public static void Run()
        {
            RouteOnlyPermission();
            UnrelatedChangeRefused();
            NoOpPermission();
            PrivateMapExports();
            StaleSource();
            NullArguments();
            SimulatedLiveAdoption();
            ReadbackMismatch();
        }
        private static void RouteOnlyPermission()
        {
            var source=Source();
            var candidate=Draft(source,WirePathEdit.Clear()).Candidate();
            Check(WirePathPresentationUpdate.TryPrepare(source,candidate,out var update),"route-only document grants narrow live presentation permission");
            Check(update.ChangesRoutes,"changed routes marked explicitly");
            Check(update.Routes(source).Count==1,"presentation map retains explicit route record after clear");
            Check(update.MatchesAfter(candidate),"presentation permission binds exact reviewed after endpoint");
        }
        private static void UnrelatedChangeRefused()
        {
            var source=Source();
            var candidate=Draft(source,WirePathEdit.Clear()).Candidate();
            candidate.Title="unrequested metadata";
            Check(!WirePathPresentationUpdate.TryPrepare(source,candidate,out var update),"route geometry plus metadata cannot bypass full project adoption");
            Check(update==null,"refused mixed-section permission returns no writable presentation object");
            var moved=BoardMotionFixture.Draft(source).Candidate();
            Check(!WirePathPresentationUpdate.TryPrepare(source,moved,out _),"board/owner movement cannot masquerade as route-only replacement");
        }
        private static void NoOpPermission()
        {
            var source=Source();
            Check(WirePathPresentationUpdate.TryPrepare(source,ProjectPhysicalEdits.Copy(source),out var update),"exact no-op is safe narrow presentation permission");
            Check(!update.ChangesRoutes,"no-op presentation does not claim changed geometry");
            Check(update.MatchesAfter(source),"no-op presentation after endpoint equals original");
            Check(update.Routes(source).Count==source.WireRoutes.Count,"no-op map export retains full inventory");
        }
        private static void PrivateMapExports()
        {
            var source=Source();
            var candidate=Draft(source,WirePathEdit.Append(P())).Candidate();
            WirePathPresentationUpdate.TryPrepare(source,candidate,out var update);
            var exported=update.Routes(source);
            exported.Remove(Id);
            Check(update.Routes(source).Count==1,"exported route map cannot mutate frozen permission candidate");
            candidate.WireRoutes.Remove(Id);
            Check(update.Routes(source).Count==1,"caller candidate mutation cannot mutate frozen permission");
            Check(Route(source).ControlPoints.Count==2,"presentation map exports never mutate authoritative original");
        }
        private static void StaleSource()
        {
            var source=Source();
            var candidate=Draft(source,WirePathEdit.Clear()).Candidate();
            WirePathPresentationUpdate.TryPrepare(source,candidate,out var update);
            source.Title="newer live authoring";
            Bad(()=>update.Routes(source),"route-only permission rechecks whole document before live map replacement");
            Check(source.Title=="newer live authoring","stale presentation refusal preserves newer metadata");
            Check(Route(source).ControlPoints.Count==2,"stale presentation refusal leaves route map untouched");
        }
        private static void NullArguments()
        {
            var source=Source();
            Bad(()=>WirePathPresentationUpdate.TryPrepare(null,source,out _),"missing presentation original refused");
            Bad(()=>WirePathPresentationUpdate.TryPrepare(source,null,out _),"missing presentation candidate refused");
            WirePathPresentationUpdate.TryPrepare(source,source,out var update);
            Bad(()=>update.Routes(null),"missing live current cannot authorize route map export");
        }
        private static void SimulatedLiveAdoption()
        {
            var source=Source();
            var graph=source.Graph;
            var scope=source.Scope;
            var generator=source.Generator;
            var supply=source.DcSupply;
            var candidate=Draft(source,WirePathEdit.Clear()).Candidate();
            WirePathPresentationUpdate.TryPrepare(source,candidate,out var update);
            source.WireRoutes=update.Routes(source);
            Check(ReferenceEquals(source.Graph,graph),"route-only adoption retains authoritative graph object");
            Check(ReferenceEquals(source.Scope,scope),"route-only adoption retains live scope instance and runtime-only fields");
            Check(ReferenceEquals(source.Generator,generator),"route-only adoption retains live generator instance");
            Check(ReferenceEquals(source.DcSupply,supply),"route-only adoption retains supply instance and protection runtime");
            Check(update.MatchesAfter(source),"narrow map replacement produces exact serialized reviewed endpoint");
        }
        private static void ReadbackMismatch()
        {
            var source=Source();
            var candidate=Draft(source,WirePathEdit.Clear()).Candidate();
            WirePathPresentationUpdate.TryPrepare(source,candidate,out var update);
            Check(!update.MatchesAfter(source),"presentation permission alone is not proof external map was installed");
            var wrong=ProjectPhysicalEdits.Copy(candidate);
            wrong.Title="wrong metadata despite correct route";
            Check(!update.MatchesAfter(wrong),"correct map with wrong unrelated metadata is not accepted full readback");
        }
    }
}
