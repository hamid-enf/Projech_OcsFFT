using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathControlPickingTests
    {
        public static void Run()
        {
            Nearest();
            RadiusBoundary();
            TieIsExplicit();
            DuplicateTie();
            HeightDistance();
            NoControls();
            InvalidArguments();
            NoMutation();
        }
        private static void Nearest()
        {
            var route=Route(Controls(P(-.1,0,0),P(0,0,0),P(.1,0,0)));
            var pick=WirePathPicking.Control(route,P(.013,0,0),.04);
            Check(pick!=null&&pick.Index==1,"nearest interior control selected by original array index");
            Near(pick.Distance,.013,"control pick distance uses metres");
            Check(!pick.Ambiguous,"unique nearest control has no ambiguity");
            var exact=WirePathPicking.Control(route,P(-.1,0,0),0);
            Check(exact!=null&&exact.Index==0,"zero-radius exact control pick supported");
            Near(exact.Distance,0,"exact control pick has zero distance");
        }
        private static void RadiusBoundary()
        {
            var route=Route(Controls(P(0,0,0)));
            Check(WirePathPicking.Control(route,P(.02,0,0),.02)!=null,"control radius boundary included");
            Check(WirePathPicking.Control(route,P(.020001,0,0),.02)==null,"outside control radius returns no hit");
            Check(WirePathPicking.Control(route,P(0,0,.02),.019)==null,"radius threshold includes vertical separation");
            var hit=WirePathPicking.Control(route,P(0,0,.02),.02);
            Check(hit!=null,"vertical boundary included");
            Near(hit.Distance,.02,"vertical control distance measured in 3D");
        }
        private static void TieIsExplicit()
        {
            var route=Route(Controls(P(-.02,0,0),P(.02,0,0)));
            var pick=WirePathPicking.Control(route,P(0,0,0),.03);
            Check(pick.Index==0,"equal-distance controls resolve deterministically to first authored index");
            Check(pick.Ambiguous,"equal-distance controls retain explicit ambiguity for UI confirmation");
            Near(pick.Distance,.02,"ambiguous control distance remains exact nearest distance");
            var unique=WirePathPicking.Control(route,P(.019,0,0),.03);
            Check(unique.Index==1&&!unique.Ambiguous,"later genuinely closer control clears previous farther tie state");
        }
        private static void DuplicateTie()
        {
            var route=Route(Controls(P(),P(),P(.1)));
            var pick=WirePathPicking.Control(route,P(),0);
            Check(pick.Index==0&&pick.Ambiguous,"duplicate authored controls are not silently merged by picking");
            Near(pick.Distance,0,"coincident duplicate control pick remains zero distance");
            Check(route.ControlPoints.Count==3,"ambiguous pick does not deduplicate controls");
        }
        private static void HeightDistance()
        {
            var route=Route(Controls(P(0,0,.1),P(0,0,.2)));
            var pick=WirePathPicking.Control(route,P(0,0,.19),.03);
            Check(pick.Index==1,"same XY controls resolve by true height distance");
            Near(pick.Distance,.01,"height difference contributes to pick distance");
            Check(!pick.Ambiguous,"same XY alone does not mean ambiguous 3D control pick");
        }
        private static void NoControls()
        {
            var route=Route(Controls());
            Check(WirePathPicking.Control(route,P(),1)==null,"route with no interior controls never picks endpoint as control");
            Check(WirePathPicking.Control(route,P(-.1,0,0),0)==null,"exact endpoint-like coordinate still not editable interior control");
            Check(route.ControlPoints.Count==0,"empty control picking does not synthesize new points");
        }
        private static void InvalidArguments()
        {
            var route=Route(Source());
            Bad(()=>WirePathPicking.Control(null,P(),.01),"missing route cannot be picked");
            foreach(double radius in new[] {-1,double.NaN,double.PositiveInfinity,1.00001})
                Bad(()=>WirePathPicking.Control(route,P(),radius),"unbounded or malformed pick radius refused");
            Check(WirePathPicking.Control(route,P(),1)!=null,"maximum bounded radius supported");
        }
        private static void NoMutation()
        {
            var source=Source();
            string before=source.ToJson();
            for(int i=0;i<12;i++) WirePathPicking.Control(Route(source),P(i*.001),.02);
            Check(source.ToJson()==before,"repeated nearest-control queries do not change document");
            Identity(Route(source),Route(Source()));
            Check(Route(source).ControlPoints.Count==2,"repeated picks preserve authored control inventory");
        }
    }
}
