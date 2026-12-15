using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalEnvelopeSegmentBoundaryTests
    {
        public static void Run()
        {
            CrossX();
            CrossY();
            CrossZ();
            ReverseCrossing();
            InternalSegment();
            ExternalSegment();
            FaceSegment();
            EdgeSegment();
            CornerEndpoint();
            PointInside();
            PointOutside();
            PointOnFace();
            ParallelBelow();
            ParallelAbove();
            ParallelLeft();
            ParallelRight();
            RadiusTouches();
            RadiusInsufficient();
            RadiusZero();
            RadiusMaximum();
            RadiusInvalid();
            DiagonalCrossing();
            DiagonalMiss();
            EndpointOutsideRay();
            InfiniteLineIsNotSegment();
            SnapshotUnchanged();
        }
        private static ProjectPhysicalEnvelope Body() => new ProjectPhysicalEnvelope(-.01,.01,-.02,.02,-.03,.03);
        private static IsolatedPackagePoint P(double x,double y,double z) => new IsolatedPackagePoint(x,y,z);
        private static void CrossX()
        {
            var body=Body();
            var start=P(-.05,0,0);
            var end=P(.05,0,0);
            Check(body.SegmentIntersects(start,end,0),"X segment crosses body interior");
            Check(body.SegmentIntersects(start,end,.0003),"finite-radius X segment crosses body interior");
            Check(start.X== -.05&&end.X==.05,"crossing query cannot trim caller endpoints");
        }
        private static void CrossY()
        {
            var body=Body();
            var start=P(0,-.05,0);
            var end=P(0,.05,0);
            Check(body.SegmentIntersects(start,end,0),"Y segment crosses body interior");
            Check(body.SegmentIntersects(end,start,0),"Y crossing independent of endpoint order");
            Check(body.MinY== -.02,"Y crossing cannot change body envelope");
        }
        private static void CrossZ()
        {
            var body=Body();
            var start=P(0,0,-.05);
            var end=P(0,0,.05);
            Check(body.SegmentIntersects(start,end,0),"Z segment crosses body interior");
            Check(body.SegmentIntersects(end,start,0),"Z crossing independent of endpoint order");
            Check(body.MaxZ==.03,"Z crossing cannot change body envelope");
        }
        private static void ReverseCrossing()
        {
            var body=Body();
            var start=P(-.04,-.04,-.04);
            var end=P(.04,.04,.04);
            Check(body.SegmentIntersects(start,end,0),"diagonal crosses common slab interval");
            Check(body.SegmentIntersects(end,start,0),"slab parameter reversal preserves crossing");
            Check(body.SegmentIntersects(end,start,.001),"slab parameter reversal preserves clearance crossing");
        }
        private static void InternalSegment()
        {
            var body=Body();
            var start=P(0,0,0);
            var end=P(.001,.001,.001);
            Check(body.SegmentIntersects(start,end,0),"segment entirely inside body intersects");
            Check(body.SegmentIntersects(end,start,0),"internal segment direction does not matter");
            Check(body.SegmentIntersects(start,end,.02),"supported maximum clearance retains interior intersection");
        }
        private static void ExternalSegment()
        {
            var body=Body();
            var start=P(.1,.1,.1);
            var end=P(.2,.2,.2);
            Check(!body.SegmentIntersects(start,end,0),"remote segment does not intersect body");
            Check(!body.SegmentIntersects(end,start,0),"remote segment rejection symmetric");
            Check(!body.SegmentIntersects(start,end,.02),"remote segment remains clear at maximum supported radius");
        }
        private static void FaceSegment()
        {
            var body=Body();
            var start=P(.01,-.01,0);
            var end=P(.01,.01,0);
            Check(body.SegmentIntersects(start,end,0),"segment on X face treated as contact");
            Check(body.SegmentIntersects(end,start,0),"face contact symmetric");
            Check(body.SegmentIntersects(start,end,.0001),"positive conductor radius retains face contact");
        }
        private static void EdgeSegment()
        {
            var body=Body();
            var start=P(.01,.02,-.01);
            var end=P(.01,.02,.01);
            Check(body.SegmentIntersects(start,end,0),"segment on body edge treated as contact");
            Check(body.SegmentIntersects(end,start,0),"edge contact symmetric");
            Check(body.MaxY==.02,"edge query cannot enlarge source envelope");
        }
        private static void CornerEndpoint()
        {
            var body=Body();
            var start=P(.01,.02,.03);
            var end=P(.05,.05,.05);
            Check(body.SegmentIntersects(start,end,0),"single corner endpoint counts as contact");
            Check(body.SegmentIntersects(end,start,0),"corner endpoint contact retained under reversal");
            Check(body.SegmentIntersects(start,end,.0003),"finite-radius corner contact retained");
        }
        private static void PointInside()
        {
            var body=Body();
            var point=P(0,0,0);
            Check(body.SegmentIntersects(point,point,0),"degenerate internal segment handled as point");
            Check(body.SegmentIntersects(point,point,.001),"internal point with radius intersects");
            Check(body.MinX== -.01,"point query cannot move minimum bound");
        }
        private static void PointOutside()
        {
            var body=Body();
            var point=P(.1,0,0);
            Check(!body.SegmentIntersects(point,point,0),"degenerate external segment does not intersect");
            Check(!body.SegmentIntersects(point,point,.02),"external point remains clear at supported radius");
            Check(body.MaxX==.01,"external point query cannot grow bound");
        }
        private static void PointOnFace()
        {
            var body=Body();
            var point=P(0,.02,0);
            Check(body.SegmentIntersects(point,point,0),"degenerate face segment treated as contact");
            Check(body.SegmentIntersects(point,point,.0003),"finite-radius face point contact retained");
        }
        private static void ParallelBelow()
        {
            var body=Body();
            var start=P(-.05,0,-.031);
            var end=P(.05,0,-.031);
            Check(!body.SegmentIntersects(start,end,0),"parallel segment below Z slab clear");
            Check(!body.SegmentIntersects(end,start,.0005),"insufficient radius does not bridge lower Z gap");
        }
        private static void ParallelAbove()
        {
            var body=Body();
            var start=P(-.05,0,.031);
            var end=P(.05,0,.031);
            Check(!body.SegmentIntersects(start,end,0),"parallel segment above Z slab clear");
            Check(!body.SegmentIntersects(end,start,.0005),"insufficient radius does not bridge upper Z gap");
        }
        private static void ParallelLeft()
        {
            var body=Body();
            var start=P(-.011,-.05,0);
            var end=P(-.011,.05,0);
            Check(!body.SegmentIntersects(start,end,0),"parallel segment left of X slab clear");
            Check(!body.SegmentIntersects(end,start,.0005),"insufficient radius does not bridge left X gap");
        }
        private static void ParallelRight()
        {
            var body=Body();
            var start=P(.011,-.05,0);
            var end=P(.011,.05,0);
            Check(!body.SegmentIntersects(start,end,0),"parallel segment right of X slab clear");
            Check(!body.SegmentIntersects(end,start,.0005),"insufficient radius does not bridge right X gap");
        }
        private static void RadiusTouches()
        {
            var body=Body();
            var start=P(.011,-.05,0);
            var end=P(.011,.05,0);
            Check(body.SegmentIntersects(start,end,.0011),"explicit radius bridges subradius X clearance");
            Check(body.SegmentIntersects(end,start,.0011),"radius-expanded intersection symmetric");
        }
        private static void RadiusInsufficient()
        {
            var body=Body();
            var start=P(.012,-.05,0);
            var end=P(.012,.05,0);
            Check(!body.SegmentIntersects(start,end,.001),"radius below nearest slab gap stays clear");
            Check(!body.SegmentIntersects(end,start,.001),"insufficient-radius clearance symmetric");
        }
        private static void RadiusZero()
        {
            var body=Body();
            var start=P(-.05,0,0);
            var end=P(.05,0,0);
            Check(body.SegmentIntersects(start,end,0),"zero radius supports idealized geometric segment");
            Check(!body.SegmentIntersects(P(-.05,.021,0),P(.05,.021,0),0),"zero radius cannot invent conductor thickness");
        }
        private static void RadiusMaximum()
        {
            var body=Body();
            Check(body.SegmentIntersects(P(.025,-.05,0),P(.025,.05,0),.02),"maximum supported radius expands body conservatively");
            Check(!body.SegmentIntersects(P(.04,-.05,0),P(.04,.05,0),.02),"maximum radius still bounded");
            Check(body.MaxX==.01,"radius expansion is query-local not retained geometry");
        }
        private static void RadiusInvalid()
        {
            var body=Body();
            var a=P(0,0,0);
            var b=P(.001,0,0);
            Reject(()=>body.SegmentIntersects(a,b,-.001),"negative conductor radius refused");
            Reject(()=>body.SegmentIntersects(a,b,.020001),"unsupported conductor radius refused");
            Reject(()=>body.SegmentIntersects(a,b,double.NaN),"NaN conductor radius refused");
            Reject(()=>body.SegmentIntersects(a,b,double.PositiveInfinity),"infinite conductor radius refused");
        }
        private static void DiagonalCrossing()
        {
            var body=Body();
            var a=P(-.05,-.05,0);
            var b=P(.05,.05,0);
            Check(body.SegmentIntersects(a,b,0),"diagonal crosses overlapping X/Y parameter windows");
            Check(body.SegmentIntersects(b,a,0),"diagonal crossing retained under reversed parameters");
        }
        private static void DiagonalMiss()
        {
            var body=Body();
            var a=P(-.05,0,.04);
            var b=P(.05,.1,.04);
            Check(!body.SegmentIntersects(a,b,0),"disjoint parameter windows do not create diagonal intersection");
            Check(!body.SegmentIntersects(b,a,0),"diagonal miss retained under reversal");
        }
        private static void EndpointOutsideRay()
        {
            var body=Body();
            var a=P(.02,0,0);
            var b=P(.05,0,0);
            Check(!body.SegmentIntersects(a,b,0),"body behind finite segment start does not intersect");
            Check(!body.SegmentIntersects(b,a,0),"body beyond finite segment end does not intersect");
        }
        private static void InfiniteLineIsNotSegment()
        {
            var body=Body();
            var a=P(-.05,0,0);
            var b=P(-.02,0,0);
            Check(!body.SegmentIntersects(a,b,0),"infinite line crossing cannot extend actual finite conductor");
            Check(!body.SegmentIntersects(b,a,0),"finite conductor bound respected in both directions");
        }
        private static void SnapshotUnchanged()
        {
            var body=Body();
            var a=P(-.05,0,0);
            var b=P(.05,0,0);
            Check(body.SegmentIntersects(a,b,.001),"authored segment crosses body");
            Reject(()=>body.SegmentIntersects(a,b,double.NaN),"invalid later query refused");
            Check(body.MinX== -.01&&body.MaxX==.01,"valid/invalid queries leave X bounds intact");
            Check(body.MinY== -.02&&body.MaxY==.02,"valid/invalid queries leave Y bounds intact");
            Check(body.MinZ== -.03&&body.MaxZ==.03,"valid/invalid queries leave Z bounds intact");
        }
    }
}
