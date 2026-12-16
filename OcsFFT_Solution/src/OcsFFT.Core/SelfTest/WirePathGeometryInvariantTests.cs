using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathGeometryInvariantTests
    {
        public static void Run()
        {
            TranslationPreservesShape();
            ReversePreservesInteriorDistances();
            CollinearInsertionLength();
            ExplicitDeleteShortensDetour();
            PickingTranslationCovariance();
            NoOpExactRepresentation();
            DeterministicBatch();
        }
        private static double Distance(WireRoutePoint a,WireRoutePoint b)=>WirePathInspection.Distance(a,b);
        private static void TranslationPreservesShape()
        {
            var source=Controls(P(-.04,.01,.02),P(0,.03,.04),P(.05,.02,.01));
            foreach(var delta in new[] {P(.03,-.02,.01),P(-.03,.02,-.01),P(0,0,0)})
            {
                var next=Draft(source,WirePathEdit.Translate(delta.X,delta.Y,delta.Z)).Candidate();
                for(int i=0;i<3;i++)
                for(int j=0;j<3;j++)
                    Near(Distance(Route(next).ControlPoints[i],Route(next).ControlPoints[j]),Distance(Route(source).ControlPoints[i],Route(source).ControlPoints[j]),"rigid control translation preserves all pairwise interior distances");
                Identity(Route(source),Route(next));
            }
        }
        private static void ReversePreservesInteriorDistances()
        {
            var source=Controls(P(-.04,.01,.02),P(0,.03,.04),P(.05,.02,.01));
            var next=Draft(source,WirePathEdit.ReverseControls()).Candidate();
            for(int i=0;i<3;i++)
            for(int j=0;j<3;j++)
                Near(Distance(Route(next).ControlPoints[i],Route(next).ControlPoints[j]),Distance(Route(source).ControlPoints[2-i],Route(source).ControlPoints[2-j]),"control reversal preserves exact pairwise geometry under reversed indexing");
            Same(Draft(next,WirePathEdit.ReverseControls()).Candidate(),source,"double reversal is exact original canonical document");
        }
        private static void CollinearInsertionLength()
        {
            var source=Poly();
            var before=Inspect(Route(source));
            var next=Draft(source,WirePathEdit.Insert(0,P(0,0,0))).Candidate();
            var after=Inspect(Route(next));
            Near(after.ControlPolygonLength,before.ControlPolygonLength,"explicit collinear insertion does not change polygon length");
            Near(after.EndpointDistance,before.EndpointDistance,"explicit collinear insertion never moves actual endpoint chord");
            Check(after.Points.Count==3,"collinear control remains authored, not automatically optimized away");
            Identity(Route(source),Route(next));
        }
        private static void ExplicitDeleteShortensDetour()
        {
            var source=Poly(P(0,.1,0));
            var before=Inspect(Route(source));
            var next=Draft(source,WirePathEdit.Remove(0)).Candidate();
            var after=Inspect(Route(next));
            Check(after.ControlPolygonLength<before.ControlPolygonLength,"explicit detour deletion reduces authored polygon length");
            Near(after.EndpointDistance,before.EndpointDistance,"detour deletion retains actual endpoint chord");
            Near(after.ExcessControlPolygonLength,0,"straight control polygon has no geometric detour");
            Sections(source,next);
        }
        private static void PickingTranslationCovariance()
        {
            var source=Controls(P(-.04,0,0),P(.03,0,0));
            var before=WirePathPicking.Control(Route(source),P(.028,.001,0),.01);
            var next=Draft(source,WirePathEdit.Translate(.02,.03,.04)).Candidate();
            var after=WirePathPicking.Control(Route(next),P(.048,.031,.04),.01);
            Check(before.Index==after.Index,"translated query and controls retain selected authored index");
            Near(after.Distance,before.Distance,"translated query and controls retain nearest distance");
            Check(before.Ambiguous==after.Ambiguous,"rigid translation cannot create or erase nearest-control ambiguity");
        }
        private static void NoOpExactRepresentation()
        {
            var source=Controls(P(.012345678901,.023456789012,.034567890123));
            var zero=Draft(source,WirePathEdit.Translate(0,0,0));
            Check(!zero.ChangesDocument,"zero control delta is exact no-op for non-grid decimal controls");
            Same(zero.Candidate(),source,"zero control delta retains canonical roundtrip digits");
            var same=Draft(source,WirePathEdit.Replace(0,Route(source).ControlPoints[0]));
            Check(!same.ChangesDocument,"identical control replacement is exact no-op");
            Check(same.Publication().BeforeFingerprint==same.Publication().AfterFingerprint,"identical replacement retains exact integrity fingerprint");
        }
        private static void DeterministicBatch()
        {
            var source=Source();
            var edits=new[] {WirePathEdit.Append(P(.03)),WirePathEdit.Replace(0,P(-.03)),WirePathEdit.ReverseControls()};
            var first=WirePathDraft.Batch(source,Id,edits).Publication();
            for(int i=0;i<12;i++)
            {
                var next=WirePathDraft.Batch(source,Id,edits).Publication();
                Check(next.BeforeFingerprint==first.BeforeFingerprint,"repeated instruction replay has deterministic original");
                Check(next.AfterFingerprint==first.AfterFingerprint,"repeated instruction replay has deterministic candidate independent of prior preparations");
            }
            Check(Route(source).ControlPoints.Count==2,"deterministic private batch never accumulates into authoritative route");
        }
    }
}
