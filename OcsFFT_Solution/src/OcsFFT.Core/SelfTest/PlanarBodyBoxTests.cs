using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PlanarBodyBoxTests
    {
        public static void Run()
        {
            Dimensions();
            LocalCentre();
            LocalRotation();
            RotatedBounds();
            Projection();
            Containment();
            RotatedContainment();
            Touching();
            VerticalSeparation();
            Margin();
            ParallelSlenderBodies();
            CrossingBodies();
            Symmetry();
            InvalidDimensions();
            InvalidAxes();
            InvalidMargins();
            InvalidRoles();
            Union();
            UnionRefusals();
            InvalidLocal();
        }
        private static PlanarBodyBox Box(double x=0,double y=0,double z=0,double angle=0)
        {
            return new PlanarBodyBox(x,y,z,.01,.002,.003,angle,"body");
        }
        private static void Dimensions()
        {
            var box=Box(.1,.2,.03,.4);
            Near(box.X,.1,"box x retained");
            Near(box.Y,.2,"box y retained");
            Near(box.Z,.03,"box z retained");
            Near(box.HalfLength,.01,"box half length");
            Near(box.HalfWidth,.002,"box half width");
            Near(box.HalfHeight,.003,"box half height");
            Near(box.Angle,.4,"box orientation");
            Check(box.Role=="body","box solid role retained");
        }
        private static void LocalCentre()
        {
            var local=new ProjectPhysicalEnvelope(.002,.008,-.004,.002,-.003,.007);
            var box=PlanarBodyBox.FromLocal(local,new Placement(.1,.2,.03,0),"offset-body");
            Near(box.X,.105,"offset local envelope centre is translated");
            Near(box.Y,.199,"asymmetric local y translated");
            Near(box.Z,.032,"asymmetric local z translated");
            Near(box.HalfLength,.003,"offset local width not inflated");
            Near(box.HalfWidth,.003,"offset local depth not inflated");
            Near(box.HalfHeight,.005,"offset local height not inflated");
        }
        private static void LocalRotation()
        {
            var local=new ProjectPhysicalEnvelope(.002,.008,-.004,.002,-.003,.007);
            var box=PlanarBodyBox.FromLocal(local,new Placement(.1,.2,.03,Math.PI*.5),"offset-body");
            Near(box.X,.101,"local centre rotates before translation x");
            Near(box.Y,.205,"local centre rotates before translation y");
            Near(box.Z,.032,"planar rotation preserves local centre z");
            Near(box.Angle,Math.PI*.5,"orientation accompanies offset centre");
        }
        private static void RotatedBounds()
        {
            var a=Box(.1,.2,.03,Math.PI*.5).Aabb();
            Near(a.MinX,.098,"quarter-turn world minimum x");
            Near(a.MaxX,.102,"quarter-turn world maximum x");
            Near(a.MinY,.19,"quarter-turn world minimum y");
            Near(a.MaxY,.21,"quarter-turn world maximum y");
            Near(a.MinZ,.027,"world minimum z");
            Near(a.MaxZ,.033,"world maximum z");
        }
        private static void Projection()
        {
            var a=Box(angle:Math.PI*.5);
            Near(a.RadiusOn(1,0),.002,"projection across rotated short axis");
            Near(a.RadiusOn(0,1),.01,"projection along rotated long axis");
            Near(a.RadiusOn(0,-1),.01,"negative axis has same radius");
            Near(Box().RadiusOn(Math.Sqrt(.5),Math.Sqrt(.5)),.012*Math.Sqrt(.5),"diagonal support radius");
        }
        private static void Containment()
        {
            var a=Box(.1,.2,.03);
            Check(a.Contains(new IsolatedPackagePoint(.1,.2,.03)),"contains body centre");
            Check(a.Contains(new IsolatedPackagePoint(.109,.201,.032)),"contains strict interior");
            Check(!a.Contains(new IsolatedPackagePoint(.111,.2,.03)),"reject outside x");
            Check(!a.Contains(new IsolatedPackagePoint(.1,.203,.03)),"reject outside y");
            Check(!a.Contains(new IsolatedPackagePoint(.1,.2,.034)),"reject outside z");
            Check(a.Contains(new IsolatedPackagePoint(.111,.2,.03),.002),"explicit point tolerance expands reserve");
        }
        private static void RotatedContainment()
        {
            var a=Box(angle:Math.PI*.5);
            Check(a.Contains(new IsolatedPackagePoint(.001,.009,.002)),"inverse oriented point test");
            Check(!a.Contains(new IsolatedPackagePoint(.009,.001,.002)),"AABB-like unrotated point not accepted");
            Reject(()=>a.Contains(new IsolatedPackagePoint(),-.001),"negative containment tolerance");
            Reject(()=>a.Contains(new IsolatedPackagePoint(),double.NaN),"nonfinite containment tolerance");
        }
        private static void Touching()
        {
            var a=Box();
            Check(a.Intersects(Box(.02)),"body-face contact is collision");
            Check(a.Intersects(Box(0,.004)),"short-face contact is collision");
            Check(a.Intersects(Box(0,0,.006)),"vertical-face contact is collision");
            Check(!a.Intersects(Box(.020001)),"strictly separated long faces");
            Check(!a.Intersects(Box(0,.004001)),"strictly separated short faces");
        }
        private static void VerticalSeparation()
        {
            var a=Box();
            var b=Box(0,0,.007,Math.PI*.5);
            Check(!a.Intersects(b),"crossing plan view with separated height ranges");
            Check(a.Intersects(b,.0011),"positive z reserve margin considered");
            Check(!a.Intersects(Box(0,0,-.007)),"negative vertical separation");
        }
        private static void Margin()
        {
            var a=Box();
            var b=Box(.021);
            Check(!a.Intersects(b),"one millimetre gap at zero margin");
            Check(a.Intersects(b,.0011),"one pair margin, not per-body double inflation");
            Check(!a.Intersects(b,.0006),"margin not silently doubled");
            Check(a.Intersects(Box(-.021),.0011),"negative coordinate margin symmetry");
        }
        private static void ParallelSlenderBodies()
        {
            double angle=Math.PI*.25;
            double offset=.005;
            var a=Box(angle:angle);
            var b=Box(-offset*Math.Sin(angle),offset*Math.Cos(angle),0,angle);
            Check(a.Aabb().Intersects(b.Aabb()),"broad world bounds overlap for separated parallel bodies");
            Check(!a.Intersects(b),"oriented narrow phase rejects false AABB collision");
            Check(a.Intersects(b,.0011),"oriented short-axis margin closes real gap");
        }
        private static void CrossingBodies()
        {
            Check(Box().Intersects(Box(angle:Math.PI*.5)),"orthogonal long thin bodies crossing at centre");
            Check(Box().Intersects(Box(.009,0,0,Math.PI*.5)),"crossing near long-axis tip");
            Check(!Box().Intersects(Box(.013,0,0,Math.PI*.5)),"beyond sum of long and rotated short extents");
        }
        private static void Symmetry()
        {
            var boxes=new[] {Box(),Box(.03),Box(.01,.002,0,.31),Box(0,0,.01),Box(-.005,.006,0,-.71)};
            foreach(var a in boxes)
                foreach(var b in boxes)
                {
                    Check(a.Intersects(b)==b.Intersects(a),"SAT pair order symmetry");
                    Check(a.Intersects(b,.002)==b.Intersects(a,.002),"margin pair order symmetry");
                }
        }
        private static void InvalidDimensions()
        {
            Reject(()=>new PlanarBodyBox(0,0,0,0,.001,.001,0,"empty"),"zero long dimension");
            Reject(()=>new PlanarBodyBox(0,0,0,.001,-.001,.001,0,"negative"),"negative width");
            Reject(()=>new PlanarBodyBox(0,0,0,.001,.001,double.NaN,0,"nan"),"nonfinite height");
            Reject(()=>new PlanarBodyBox(0,0,0,.001,.001,.001,double.PositiveInfinity,"angle"),"nonfinite orientation");
            Reject(()=>new PlanarBodyBox(3,0,0,.001,.001,.001,0,"far"),"unbounded centre");
            Reject(()=>new PlanarBodyBox(0,0,0,2,.001,.001,0,"huge"),"unbounded dimension");
        }
        private static void InvalidAxes()
        {
            Reject(()=>Box().RadiusOn(0,0),"zero projection axis");
            Reject(()=>Box().RadiusOn(1,1),"unnormalized projection axis");
            Reject(()=>Box().RadiusOn(double.NaN,0),"nonfinite projection axis");
            Reject(()=>Box().RadiusOn(double.MaxValue,double.MaxValue),"overflowing projection axis");
        }
        private static void InvalidMargins()
        {
            Reject(()=>Box().Intersects(Box(),-.001),"negative SAT margin");
            Reject(()=>Box().Intersects(Box(),.021),"oversize SAT margin");
            Reject(()=>Box().Intersects(Box(),double.NaN),"nonfinite SAT margin");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>Box().Intersects(null),"null SAT body");
        }
        private static void InvalidRoles()
        {
            Reject(()=>new PlanarBodyBox(0,0,0,.01,.01,.01,0," "),"missing solid role");
            Reject(()=>new PlanarBodyBox(0,0,0,.01,.01,.01,0,new string('x',161)),"unbounded role");
        }
        private static void Union()
        {
            var union=PlanarBodyBox.Union(new[] {Box(),Box(.03,.02,.01,Math.PI*.5)});
            Near(union.MinX,-.01,"union minimum x");
            Near(union.MaxX,.032,"union rotated maximum x");
            Near(union.MinY,-.002,"union minimum y");
            Near(union.MaxY,.03,"union rotated maximum y");
            Near(union.MinZ,-.003,"union minimum z");
            Near(union.MaxZ,.013,"union maximum z");
        }
        private static void UnionRefusals()
        {
            Reject(()=>PlanarBodyBox.Union(Array.Empty<PlanarBodyBox>()),"empty union");
            Reject(()=>PlanarBodyBox.Union(new[] {Box(),null}),"null member union");
            Reject(()=>PlanarBodyBox.Union(Enumerable.Repeat(Box(),17)),"union count budget");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PlanarBodyBox.Union(null),"null union input");
        }
        private static void InvalidLocal()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PlanarBodyBox.FromLocal(null,new Placement(),"body"),"null local envelope");
            var pose=new Placement();
            pose.X=double.NaN;
            Reject(()=>PlanarBodyBox.FromLocal(new ProjectPhysicalEnvelope(-.01,.01,-.01,.01,-.01,.01),pose,"body"),"mutated nonfinite transform");
        }
    }
}
