using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathLegPickingTests
    {
        public static void Run()
        {
            StraightProjection();
            ClampToEnds();
            InsertionIndices();
            CornerAmbiguity();
            CrossingAmbiguity();
            DuplicateLegSkipped();
            ExplicitPolylineOnly();
            InvalidInputs();
        }
        private static void StraightProjection()
        {
            var inspection=Inspect(Route(Poly()));
            var pick=WirePathPicking.Leg(inspection,P(0,.01,0),.02);
            Check(pick!=null&&pick.Leg==0,"straight route exposes one authored leg");
            Near(pick.Fraction,.5,"middle of straight leg has half parameter");
            Point(pick.Closest,P(0,0,0),"leg projection returns nearest authored position");
            Near(pick.Distance,.01,"leg pick reports perpendicular distance");
            Check(!pick.Ambiguous,"isolated straight-leg hit is unique");
            Check(pick.InsertionIndex==0,"straight leg insertion precedes end terminal with first interior control");
        }
        private static void ClampToEnds()
        {
            var inspection=Inspect(Route(Poly()));
            var start=WirePathPicking.Leg(inspection,P(-.11,0,0),.02);
            Near(start.Fraction,0,"projection before segment clamps to start, not infinite line");
            Point(start.Closest,P(-.1,0,0),"clamped start point retained");
            var end=WirePathPicking.Leg(inspection,P(.11,0,0),.02);
            Near(end.Fraction,1,"projection after segment clamps to end");
            Point(end.Closest,P(.1,0,0),"clamped end point retained");
            Check(WirePathPicking.Leg(inspection,P(.13,0,0),.02)==null,"outside endpoint radius does not hit infinite extension");
        }
        private static void InsertionIndices()
        {
            var source=Poly(P(0,.1,0));
            var inspection=Inspect(Route(source));
            var first=WirePathPicking.Leg(inspection,P(-.05,.05,0),.001);
            var last=WirePathPicking.Leg(inspection,P(.05,.05,0),.001);
            Check(first.InsertionIndex==0,"first authored leg inserts before first control");
            Check(last.InsertionIndex==1,"last authored leg inserts after final control before end pin");
            var next=Draft(source,WirePathEdit.Insert(last.InsertionIndex,last.Closest)).Candidate();
            Check(Route(next).ControlPoints.Count==2,"leg pick insertion creates one interior point");
            Point(Route(next).ControlPoints[0],P(0,.1,0),"leg insertion retains existing corner");
            Point(Route(next).ControlPoints[1],P(.05,.05,0),"leg insertion uses closest point on selected authored segment");
            Identity(Route(source),Route(next));
        }
        private static void CornerAmbiguity()
        {
            var inspection=Inspect(Route(Poly(P(0,.1,0))));
            var pick=WirePathPicking.Leg(inspection,P(0,.1,0),.001);
            Check(pick.Leg==0&&pick.Ambiguous,"shared corner discloses two equally near adjacent legs");
            Near(pick.Fraction,1,"deterministic first leg identifies shared corner at its end");
            Near(pick.Distance,0,"shared corner hit has zero distance");
        }
        private static void CrossingAmbiguity()
        {
            var source=Poly(P(.1,.1,0),P(-.1,.1,0));
            var inspection=Inspect(Route(source),P(-.1,-.1,0),P(.1,-.1,0));
            var pick=WirePathPicking.Leg(inspection,P(0,0,0),.001);
            Check(pick.Leg==0&&pick.Ambiguous,"self-crossing authored polygon discloses ambiguous nonadjacent legs");
            Near(pick.Distance,0,"self-crossing pick resolves exact geometry");
            Check(Route(source).ControlPoints.Count==2,"crossing pick creates no electrical junction or route mutation");
        }
        private static void DuplicateLegSkipped()
        {
            var source=Poly(P(-.1,0,0));
            var inspection=Inspect(Route(source));
            var pick=WirePathPicking.Leg(inspection,P(0,0,0),.001);
            Check(pick.Leg==1,"zero-length leg skipped without renumbering subsequent insertion index");
            Check(pick.InsertionIndex==1,"zero-length predecessor still occupies correct control index");
            Near(pick.Fraction,.5,"remaining nonzero leg projects normally");
            var allZero=Inspect(Route(Poly(P())),P(),P());
            Check(WirePathPicking.Leg(allZero,P(),.1)==null,"entirely collapsed route cannot yield an invented leg pick");
        }
        private static void ExplicitPolylineOnly()
        {
            foreach(var mode in new[] {WireRoutingMode.SmoothCurve,WireRoutingMode.Orthogonal,WireRoutingMode.Pcb45})
            {
                var route=Route(Source()).WithMode(mode);
                Bad(()=>WirePathPicking.Leg(Inspect(route),P(),.02),"non-polyline route cannot silently bake an interpolated or automatic segment");
                Check(route.Mode==mode,"refused leg pick does not convert routing mode");
            }
        }
        private static void InvalidInputs()
        {
            var inspection=Inspect(Route(Poly()));
            Bad(()=>WirePathPicking.Leg(null,P(),.01),"missing captured inspection cannot be picked");
            foreach(double radius in new[] {-1,double.NaN,double.PositiveInfinity,2})
                Bad(()=>WirePathPicking.Leg(inspection,P(),radius),"invalid leg pick radius refused");
            var outside=Inspect(Route(Poly()),P(-.6,0,0),P(.1,0,0));
            Bad(()=>WirePathPicking.Leg(outside,P(),.1),"unsupported imported segment endpoints cannot enter bounded picking arithmetic");
        }
    }
}
