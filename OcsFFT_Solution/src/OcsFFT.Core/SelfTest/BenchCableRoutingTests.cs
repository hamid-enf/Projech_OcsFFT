using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class BenchCableRoutingTests
    {
        private static BenchCablePoint P(double x,double y,double z=.004) { return new BenchCablePoint(x,y,z); }
        public static void Run()
        {
            var obstacles=new List<BenchCableObstacle> {new BenchCableObstacle {Left=-.06,Right=.06,Bottom=-.08,Top=.08,Height=.08,Block=true}};
            var route=new BenchCableRouter(obstacles).Route(P(-.2,0),P(.2,0),.0007);
            SelfTestHost.Check(!route.ElevatedFallback&&route.Points.Count>2,"cable router: a bounded obstacle detour is found");
            bool clear=true,finite=true;
            foreach(var p in route.Points)
            {
                clear&=!obstacles[0].Contains(p.X,p.Y,.002);
                finite&=!double.IsNaN(p.X)&&!double.IsNaN(p.Y)&&!double.IsNaN(p.Z)&&!double.IsInfinity(p.Z);
            }
            SelfTestHost.Check(clear&&finite,"cable router: sampled detour avoids the body and remains finite");
            var second=new BenchCableRouter(obstacles).Route(P(-.2,0),P(.2,0),.0007); bool same=second.Points.Count==route.Points.Count;
            for(int i=0;same&&i<route.Points.Count;i++) same=route.Points[i].X==second.Points[i].X&&route.Points[i].Y==second.Points[i].Y&&route.Points[i].Z==second.Points[i].Z;
            SelfTestHost.Check(same,"cable router: identical scene/priority yields identical paths, without random jitter");
            var first=route.Points[0]; var last=route.Points[route.Points.Count-1];
            SelfTestHost.Check(first.X==-.2&&first.Y==0&&first.Z==.004&&last.X==.2&&last.Y==0&&last.Z==.004,
                "cable router: exact socket/probe endpoints are not snapped to the search grid");
            var router=new BenchCableRouter(new List<BenchCableObstacle>());
            var reserved=new List<BenchCablePoint>(); for(int i=0;i<=200;i++) reserved.Add(P(-1+i*.01,0,.02)); router.Reserve(reserved);
            var crossing=router.Route(P(0,-.2),P(0,.2),.0007); bool separated=true,crosses=false;
            foreach(var p in crossing.Points) if(Math.Abs(p.Y)<.006) { crosses=true; separated&=p.Z>=.025; }
            SelfTestHost.Check(crosses&&separated,"cable router: a crossing over a reserved manual wire has real vertical clearance");
            var wall=new List<BenchCableObstacle> {new BenchCableObstacle {Left=-.03,Right=.03,Bottom=-.7,Top=.7,Height=.08,Block=true}};
            var fallback=new BenchCableRouter(wall).Route(P(-.2,0),P(.2,0),.0007); double high=0;
            foreach(var p in fallback.Points) high=Math.Max(high,p.Z);
            SelfTestHost.Check(fallback.ElevatedFallback&&high>=.15,"cable router: impossible planar route is explicitly marked as elevated fallback");
            bool refused=false; try { router.Route(P(double.NaN,0),P(0,0),.001); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"cable router: invalid geometry is rejected, never silently drawn as valid");
        }
    }
}
