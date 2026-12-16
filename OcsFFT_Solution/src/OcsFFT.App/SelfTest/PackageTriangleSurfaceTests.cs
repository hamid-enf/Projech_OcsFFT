using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App
{
    internal static class PackageTriangleSurfaceTests
    {
        internal static void Run()
        {
            FaceInterior();
            EdgesAndVertices();
            OppositeSide();
            SearchBound();
            DegenerateFaces();
            MultipleFaces();
            LargePanel();
            RigidFrame();
            InvalidInputs();
        }
        private static PackageTriangleSurface Triangle()=>new PackageTriangleSurface(
            new[]{new Point3D(0,0,0),new Point3D(.01,0,0),new Point3D(0,.01,0)},new[]{0,1,2});
        private static void FaceInterior()
        {
            var surface=Triangle();
            Near(surface.Distance(new Point3D(.002,.002,.001),.01),.001,"interior projection reaches actual face, not nearest vertex");
            Near(surface.Distance(new Point3D(.002,.002,0),.01),0,"point inside face has zero surface distance");
        }
        private static void EdgesAndVertices()
        {
            var surface=Triangle();
            Near(surface.Distance(new Point3D(.004,-.003,0),.01),.003,"nearest point on first edge");
            Near(surface.Distance(new Point3D(-.003,.004,0),.01),.003,"nearest point on second edge");
            Near(surface.Distance(new Point3D(.006,.006,0),.01),Math.Sqrt(2)*.001,"nearest point on opposite edge");
            Near(surface.Distance(new Point3D(-.003,-.004,0),.01),.005,"nearest point at first vertex");
            Near(surface.Distance(new Point3D(.013,-.004,0),.01),.005,"nearest point at second vertex");
            Near(surface.Distance(new Point3D(-.004,.013,0),.01),.005,"nearest point at third vertex");
        }
        private static void OppositeSide()
        {
            var surface=Triangle();
            Near(surface.Distance(new Point3D(.002,.002,-.001),.01),.001,
                "comparison distance is independent of front/back triangle winding");
        }
        private static void SearchBound()
        {
            var surface=Triangle();
            Check(double.IsPositiveInfinity(surface.Distance(new Point3D(.002,.002,.001),.0005)),
                "no surface inside permitted comparison tolerance is an explicit failure");
            Near(surface.Distance(new Point3D(0,0,.001),.001),.001,"search includes its exact bound");
            Near(surface.Distance(new Point3D(0,0,0),0),0,"zero-bound exact vertex query succeeds");
        }
        private static void DegenerateFaces()
        {
            var line=new PackageTriangleSurface(new[]{new Point3D(0,0,0),new Point3D(.01,0,0),
                new Point3D(.005,0,0)},new[]{0,1,2});
            Near(line.Distance(new Point3D(.005,.002,0),.01),.002,"collinear face reduces to its actual segments");
            var point=new PackageTriangleSurface(new[]{new Point3D(.001,.002,.003)},new[]{0,0,0});
            Near(point.Distance(new Point3D(.001,.002,.007),.01),.004,"collapsed sphere pole reduces to its actual point");
        }
        private static void MultipleFaces()
        {
            var surface=new PackageTriangleSurface(new[]{new Point3D(0,0,0),new Point3D(.01,0,0),
                new Point3D(0,.01,0),new Point3D(0,0,.004),new Point3D(.01,0,.004),
                new Point3D(0,.01,.004)},new[]{0,1,2,3,4,5});
            Near(surface.Distance(new Point3D(.002,.002,.003),.01),.001,"nearest of overlapping panel layers wins");
        }
        private static void LargePanel()
        {
            var points=new List<Point3D>();var indices=new List<int>();
            const int size=20;
            const double pitch=.001;
            for(int y=0;y<=size;y++)
                for(int x=0;x<=size;x++) points.Add(new Point3D(x*pitch,y*pitch,0));
            for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                {
                    int a=y*(size+1)+x,b=a+1,c=a+size+1,d=c+1;
                    indices.AddRange(new[]{a,b,c,b,d,c});
                }
            var surface=new PackageTriangleSurface(points,indices);
            // More than eight faces forces the bounding-volume hierarchy.
            // Every expected distance is independently the plane altitude.
            for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                {
                    double z=(x+y+1)*.000001;
                    Near(surface.Distance(new Point3D((x+.31)*pitch,(y+.63)*pitch,z),.0001),z,
                        "panel hierarchy retains exact nearest-face distance "+x+","+y);
                }
        }
        private static void RigidFrame()
        {
            for(int step=0;step<8;step++)
            {
                double c=Math.Cos(step*Math.PI/4),s=Math.Sin(step*Math.PI/4);
                Point3D Map(double x,double y,double z)=>new Point3D(.08+x*c-y*s,-.04+x*s+y*c,.03+z);
                var surface=new PackageTriangleSurface(new[]{Map(0,0,0),Map(.01,0,0),Map(0,.01,0)},new[]{0,1,2});
                Near(surface.Distance(Map(.002,.002,.0004),.001),.0004,
                    "surface distance is invariant under requested heading "+step);
            }
        }
        private static void InvalidInputs()
        {
            Bad(()=>new PackageTriangleSurface(new[]{new Point3D()},new[]{0,1,2}),"missing indexed vertex rejected");
            Bad(()=>new PackageTriangleSurface(new[]{new Point3D()},new[]{0,0}),"incomplete face rejected");
            Bad(()=>new PackageTriangleSurface(new[]{new Point3D(double.NaN,0,0)},new[]{0,0,0}),"nonfinite vertex rejected");
            var surface=Triangle();
            Bad(()=>surface.Distance(new Point3D(),-1),"negative tolerance rejected");
            Bad(()=>surface.Distance(new Point3D(),double.PositiveInfinity),"unbounded query rejected");
            Bad(()=>surface.Distance(new Point3D(double.NaN,0,0),.001),"nonfinite query point rejected");
        }
        private static void Bad(Action action,string text)
        {
            bool rejected=false;
            try { action(); } catch(ArgumentException) { rejected=true; }
            Check(rejected,text);
        }
        private static void Near(double actual,double expected,string text)
            =>Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-10,text);
        private static void Check(bool condition,string text)
            =>SelfTestHost.Check(condition,"actual triangle surface evidence query: "+text);
    }
}
