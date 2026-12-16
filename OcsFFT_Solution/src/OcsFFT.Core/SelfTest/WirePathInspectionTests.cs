using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathInspectionTests
    {
        public static void Run()
        {
            Straight();
            RightAngle();
            ThreeDimensional();
            Duplicates();
            RepeatedNonAdjacent();
            OutsideEvidence();
            ModeDisclosure();
            SnapshotPrivate();
            TextCulture();
        }
        private static void Straight()
        {
            var source=Poly();
            var inspection=Inspect(Route(source));
            Near(inspection.ControlPolygonLength,.2,"straight control polygon length equals endpoint chord");
            Near(inspection.EndpointDistance,.2,"straight endpoint chord computed from supplied frozen endpoints");
            Near(inspection.ExcessControlPolygonLength,0,"straight path has zero excess authored distance");
            Check(inspection.Points.Count==2,"straight inspection contains exactly supplied endpoints");
            Check(inspection.Findings.Count==0,"ordinary straight polygon has no duplicate/outside findings");
            Check(inspection.IsRenderedPolyline,"explicit Polyline is identified as authored rendered polygon");
        }
        private static void RightAngle()
        {
            var source=Poly(P(0,.1,0));
            var inspection=Inspect(Route(source),P(0,0,0),P(.1,.1,0));
            Near(inspection.ControlPolygonLength,.2,"right-angle authored polygon has sum of two legs");
            Near(inspection.EndpointDistance,Math.Sqrt(.02),"right-angle endpoint chord remains diagonal");
            Near(inspection.ExcessControlPolygonLength,.2-Math.Sqrt(.02),"excess polygon length is geometric, not cable stretch");
            Check(inspection.Points.Count==3,"inspection includes exactly one authored corner plus endpoints");
            Check(inspection.Findings.Count==0,"right angle alone is not falsely declared clearance or bend violation");
        }
        private static void ThreeDimensional()
        {
            var source=Poly(P(0,0,.1));
            var inspection=Inspect(Route(source),P(0,0,0),P(0,.1,.1));
            Near(inspection.ControlPolygonLength,.2,"inspection includes vertical leg length");
            Near(inspection.EndpointDistance,Math.Sqrt(.02),"3D endpoint chord includes height");
            Point(inspection.Points[1],P(0,0,.1),"inspection retains exact authored height");
            Check(inspection.Findings.Count==0,"nonplanar polygon not silently flattened or marked invalid");
        }
        private static void Duplicates()
        {
            var source=Poly(P(0,0,0),P(0,0,0));
            var inspection=Inspect(Route(source),P(-.1,0,0),P(.1,0,0));
            Check(inspection.Findings.Count==1,"adjacent repeated interior point creates one duplicate-leg observation");
            Check(inspection.Findings[0].Kind==WirePathFindingKind.DuplicateLeg,"duplicate finding classified without mutation");
            Check(inspection.Findings[0].Index==1&&inspection.Findings[0].OtherIndex==2,"duplicate finding refers to complete polygon vertex indices");
            Near(inspection.ControlPolygonLength,.2,"zero-length leg adds no artificial length");
            Check(Route(source).ControlPoints.Count==2,"inspection never silently deletes duplicate controls");
        }
        private static void RepeatedNonAdjacent()
        {
            var source=Poly(P(0,0,0),P(0,.1,0),P(0,0,0));
            var inspection=Inspect(Route(source));
            bool found=false;
            foreach(var finding in inspection.Findings)
                if(finding.Kind==WirePathFindingKind.NonAdjacentControlRepeat&&finding.Index==1&&finding.OtherIndex==3) found=true;
            Check(found,"nonadjacent repeated vertex is disclosed separately from zero-length legs");
            Check(inspection.Points.Count==5,"self-returning control polygon kept intact for review");
            Check(inspection.ControlPolygonLength>.2,"self-returning polygon includes deliberate detour distance");
        }
        private static void OutsideEvidence()
        {
            var source=Poly(P(.8,0,0));
            var inspection=Inspect(Route(source));
            Check(inspection.Findings.Count==1,"outside imported control creates explicit workspace observation");
            Check(inspection.Findings[0].Kind==WirePathFindingKind.OutsideWorkspace,"outside imported control classified");
            Check(inspection.Findings[0].Index==1,"outside control observation includes endpoint offset in polygon index");
            Point(inspection.Points[1],P(.8,0,0),"inspection does not clamp outside imported point");
            var endpoint=Inspect(Route(Poly()),P(-.6,0,0),P(.1,0,0));
            Check(endpoint.Findings[0].Index==0,"supplied outside endpoint is disclosed, not confused with editable control");
        }
        private static void ModeDisclosure()
        {
            var source=Source();
            foreach(WireRoutingMode mode in Enum.GetValues(typeof(WireRoutingMode)))
            {
                var route=Route(source).WithMode(mode);
                var inspection=Inspect(route);
                Check(inspection.Mode==mode,"inspection retains route rendering policy");
                Check(inspection.IsRenderedPolyline==(mode==WireRoutingMode.Polyline),"only explicit Polyline claims rendered polygon correspondence");
                Check(inspection.Describe().Contains("No conductor length"),"all inspection modes disclaim physical cable certification");
            }
        }
        private static void SnapshotPrivate()
        {
            var source=Poly(P());
            var inspection=Inspect(Route(source));
            source.WireRoutes.Set(Route(source).WithControlPoints(Array.Empty<WireRoutePoint>()));
            Check(inspection.Points.Count==3,"inspection retains frozen source polygon after external route replacement");
            Point(inspection.Points[1],P(),"inspection authored point snapshot remains original");
            Check(inspection.Route==Id,"inspection retains explicit route identity");
            Bad(()=>WirePathInspection.Inspect(null,P(),P(.1)),"missing route inspection refused");
        }
        private static void TextCulture()
        {
            var old=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                var inspection=Inspect(Route(Poly()));
                Check(inspection.Describe().Contains("0.2 m"),"inspection numeric report remains invariant under comma culture");
                Check(inspection.Describe().Contains(Id.Value),"inspection report names explicit route identity");
            }
            finally { CultureInfo.CurrentCulture=old; }
        }
    }
}
