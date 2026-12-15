using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PlanarRigidInvariantTests
    {
        public static void Run()
        {
            IdentityTransform();
            GlobalTranslation();
            GlobalRotation();
            FullTurns();
            NegativeAngles();
            AxisSigns();
            SupportBounds();
            AllCornersInsideAabb();
            AabbNecessaryNotSufficient();
            UniformScale();
            MarginMonotonic();
            ContainsMarginMonotonic();
            SelfIntersection();
            SweepTranslation();
            SweepRotation();
            SweepReverse();
            SweepSubsegment();
            LargeFiniteAngle();
        }
        private static PlanarBodyBox Box(double x,double y,double z,double angle,string role="a")
        {
            return new PlanarBodyBox(x,y,z,.012,.002,.003,angle,role);
        }
        private static PlanarBodyBox Transform(PlanarBodyBox box,double angle,double dx,double dy,double dz)
        {
            double c=Math.Cos(angle),s=Math.Sin(angle);
            return new PlanarBodyBox(box.X*c-box.Y*s+dx,box.X*s+box.Y*c+dy,box.Z+dz,
                box.HalfLength,box.HalfWidth,box.HalfHeight,box.Angle+angle,box.Role);
        }
        private static PlanarBodyBox[] Samples()
        {
            return new[] {Box(0,0,0,0),Box(.03,0,0,.2),Box(.008,.004,.001,.71),
                Box(-.01,.02,0,-.91),Box(0,0,.02,Math.PI*.5)};
        }
        private static void IdentityTransform()
        {
            var box=Box(.1,-.2,.03,.7);
            var transformed=Transform(box,0,0,0,0);
            Near(transformed.X,box.X,"identity x");
            Near(transformed.Y,box.Y,"identity y");
            Near(transformed.Z,box.Z,"identity z");
            Near(transformed.Angle,box.Angle,"identity angle");
        }
        private static void GlobalTranslation()
        {
            foreach(var a in Samples())
                foreach(var b in Samples())
                    Check(a.Intersects(b)==Transform(a,0,.12,-.09,.04).Intersects(Transform(b,0,.12,-.09,.04)),"common world translation preserves pair collision");
        }
        private static void GlobalRotation()
        {
            foreach(double angle in new[] {.13,-.8,Math.PI*.5,Math.PI})
                foreach(var a in Samples())
                    foreach(var b in Samples())
                        Check(a.Intersects(b)==Transform(a,angle,0,0,0).Intersects(Transform(b,angle,0,0,0)),"common world rotation preserves oriented pair collision");
        }
        private static void FullTurns()
        {
            var a=Box(.001,.002,.003,.41);
            var wrapped=Box(.001,.002,.003,.41+8*Math.PI);
            Near(a.Aabb().MinX,wrapped.Aabb().MinX,"full-turn bound min x");
            Near(a.Aabb().MaxY,wrapped.Aabb().MaxY,"full-turn bound max y");
            foreach(var b in Samples())
                Check(a.Intersects(b)==wrapped.Intersects(b),"full turns preserve body collision");
        }
        private static void NegativeAngles()
        {
            var a=Box(0,0,0,-.43);
            var equivalent=Box(0,0,0,2*Math.PI-.43);
            foreach(var b in Samples())
                Check(a.Intersects(b)==equivalent.Intersects(b),"negative represented orientation uses trigonometry consistently");
        }
        private static void AxisSigns()
        {
            var a=Box(0,0,0,.67);
            foreach(double angle in new[] {0,.1,.6,1.2,2.7,-.3})
            {
                double x=Math.Cos(angle),y=Math.Sin(angle);
                Near(a.RadiusOn(x,y),a.RadiusOn(-x,-y),"support radius symmetric on signed axis");
            }
        }
        private static void SupportBounds()
        {
            foreach(var box in Samples())
            {
                var envelope=box.Aabb();
                Near(envelope.MaxX-box.X,box.RadiusOn(1,0),"AABB x half extent equals x support radius");
                Near(box.X-envelope.MinX,box.RadiusOn(-1,0),"AABB negative x support");
                Near(envelope.MaxY-box.Y,box.RadiusOn(0,1),"AABB y half extent equals y support radius");
                Near(box.Y-envelope.MinY,box.RadiusOn(0,-1),"AABB negative y support");
            }
        }
        private static void AllCornersInsideAabb()
        {
            foreach(var box in Samples())
            {
                var envelope=box.Aabb();
                double c=Math.Cos(box.Angle),s=Math.Sin(box.Angle);
                foreach(int sx in new[] {-1,1})
                    foreach(int sy in new[] {-1,1})
                        foreach(int sz in new[] {-1,1})
                        {
                            double x=box.X+sx*box.HalfLength*c-sy*box.HalfWidth*s;
                            double y=box.Y+sx*box.HalfLength*s+sy*box.HalfWidth*c;
                            double z=box.Z+sz*box.HalfHeight;
                            Check(x>=envelope.MinX-1e-12&&x<=envelope.MaxX+1e-12,"actual rotated corner inside broad x bounds");
                            Check(y>=envelope.MinY-1e-12&&y<=envelope.MaxY+1e-12,"actual rotated corner inside broad y bounds");
                            Check(z>=envelope.MinZ-1e-12&&z<=envelope.MaxZ+1e-12,"actual rotated corner inside broad z bounds");
                        }
            }
        }
        private static void AabbNecessaryNotSufficient()
        {
            foreach(var a in Samples())
                foreach(var b in Samples())
                    if(a.Intersects(b)) Check(a.Aabb().Intersects(b.Aabb()),"oriented overlap implies overlapping reporting AABBs for nonboundary authored samples");
            var first=Box(0,0,0,Math.PI*.25);
            var second=Box(-.004,.004,0,Math.PI*.25);
            Check(first.Aabb().Intersects(second.Aabb())&&!first.Intersects(second),"overlapping broad bounds not sufficient for oriented body contact");
        }
        private static void UniformScale()
        {
            PlanarBodyBox Scale(PlanarBodyBox b) => new PlanarBodyBox(b.X*2,b.Y*2,b.Z*2,
                b.HalfLength*2,b.HalfWidth*2,b.HalfHeight*2,b.Angle,b.Role);
            foreach(var a in Samples())
                foreach(var b in Samples())
                    Check(a.Intersects(b)==Scale(a).Intersects(Scale(b)),"uniform metric scale preserves authored nonboundary collision relations");
        }
        private static void MarginMonotonic()
        {
            foreach(var a in Samples())
                foreach(var b in Samples())
                    if(a.Intersects(b,.001)) Check(a.Intersects(b,.002),"increased nonnegative reserve cannot erase body collision");
        }
        private static void ContainsMarginMonotonic()
        {
            var a=Box(0,0,0,.7);
            foreach(double x in new[] {0,.005,.01,.015})
                foreach(double y in new[] {0,.002,.004})
                {
                    var point=new IsolatedPackagePoint(x,y,0);
                    if(a.Contains(point,.001)) Check(a.Contains(point,.002),"increased point tolerance cannot exclude already contained point");
                }
        }
        private static void SelfIntersection()
        {
            foreach(var a in Samples())
            {
                Check(a.Intersects(a),"every positive body intersects itself geometrically");
                Check(a.Contains(new IsolatedPackagePoint(a.X,a.Y,a.Z)),"every positive body contains centre");
            }
        }
        private static void SweepTranslation()
        {
            var start=Box(-.04,0,0,.4);
            var finish=Box(.04,0,0,.4);
            var obstacle=Box(0,0,0,-.2,"b");
            var one=PlanarBodySweep.Inspect(start,finish,obstacle);
            var two=PlanarBodySweep.Inspect(Transform(start,0,.1,.1,.02),Transform(finish,0,.1,.1,.02),Transform(obstacle,0,.1,.1,.02));
            Check(one.Intersects&&two.Intersects,"translated continuous path retains collision");
            Near(one.EntryFraction.Value,two.EntryFraction.Value,"common translation sweep entry invariant");
            Near(one.ExitFraction.Value,two.ExitFraction.Value,"common translation sweep exit invariant");
        }
        private static void SweepRotation()
        {
            var start=Box(-.04,0,0,.4);
            var finish=Box(.04,0,0,.4);
            var obstacle=Box(0,0,0,-.2,"b");
            var one=PlanarBodySweep.Inspect(start,finish,obstacle);
            var two=PlanarBodySweep.Inspect(Transform(start,.83,0,0,0),Transform(finish,.83,0,0,0),Transform(obstacle,.83,0,0,0));
            Check(one.Intersects&&two.Intersects,"common global rotation preserves translation path relation");
            Near(one.EntryFraction.Value,two.EntryFraction.Value,"global rotation sweep entry invariant");
            Near(one.ExitFraction.Value,two.ExitFraction.Value,"global rotation sweep exit invariant");
        }
        private static void SweepReverse()
        {
            var start=Box(-.04,.001,0,.4);
            var finish=Box(.05,.001,0,.4);
            var obstacle=Box(0,0,0,-.2,"b");
            var one=PlanarBodySweep.Inspect(start,finish,obstacle);
            var reverse=PlanarBodySweep.Inspect(finish,start,obstacle);
            Near(one.EntryFraction.Value,1-reverse.ExitFraction.Value,"arbitrary rotated sweep reversal entry");
            Near(one.ExitFraction.Value,1-reverse.EntryFraction.Value,"arbitrary rotated sweep reversal exit");
        }
        private static void SweepSubsegment()
        {
            var start=Box(-.04,0,0,.4);
            var finish=Box(.04,0,0,.4);
            var obstacle=Box(0,0,0,-.2,"b");
            var whole=PlanarBodySweep.Inspect(start,finish,obstacle);
            var mid=Box(0,0,0,.4);
            var left=PlanarBodySweep.Inspect(start,mid,obstacle);
            var right=PlanarBodySweep.Inspect(mid,finish,obstacle);
            Near(left.EntryFraction.Value*.5,whole.EntryFraction.Value,"first-half path fraction maps to whole path entry");
            Near(.5+right.ExitFraction.Value*.5,whole.ExitFraction.Value,"second-half path fraction maps to whole path exit");
        }
        private static void LargeFiniteAngle()
        {
            double angle=1e12;
            var a=Box(0,0,0,angle);
            Check(a.Intersects(a),"large finite represented angle still self intersects without modulo subtraction overflow");
            Check(double.IsFinite(a.Aabb().MaxX)&&double.IsFinite(a.RadiusOn(1,0)),"large finite angle yields finite trig support");
        }
    }
}
