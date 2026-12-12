using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class BenchCableRoutingTests
    {
        private static BenchCablePoint P(double x,double y,double z=.004) { return new BenchCablePoint(x,y,z); }
        private static void CleanRoutesAndExactVisibility()
        {
            var start=P(-.173,-.121); var end=P(.267,.179);
            var direct=new BenchCableRouter(new List<BenchCableObstacle>()).Route(start,end,.0007);
            double length=0,maxDeviation=0;
            for(int i=0;i<direct.Points.Count;i++)
            {
                var p=direct.Points[i];
                maxDeviation=Math.Max(maxDeviation,Math.Abs((end.X-start.X)*(p.Y-start.Y)-(end.Y-start.Y)*(p.X-start.X)));
                if(i>0) { var old=direct.Points[i-1]; length+=Math.Sqrt(Math.Pow(p.X-old.X,2)+Math.Pow(p.Y-old.Y,2)); }
            }
            double expected=Math.Sqrt(Math.Pow(end.X-start.X,2)+Math.Pow(end.Y-start.Y,2));
            SelfTestHost.Check(!direct.ElevatedFallback&&maxDeviation<1e-12&&Math.Abs(length-expected)<1e-12,
                "cable router: unobstructed default is the exact shortest XY line, with no artificial bends");
            var obstacle=new BenchCableObstacle {Left=.0001,Right=.0002,Bottom=-.01,Top=.01,Height=.08,Block=true};
            var obstacles=new List<BenchCableObstacle> {obstacle}; var isolated=new BenchCableRouter(obstacles);
            obstacle.Left=-1; obstacle.Right=1; // Must not alter router's snapshot.
            var detour=isolated.Route(P(-.1,0),P(.1,0),.0007);
            bool outside=true;
            foreach(var p in detour.Points) if(p.X>=-.0059&&p.X<=.0062) outside&=Math.Abs(p.Y)>.0159;
            SelfTestHost.Check(!detour.ElevatedFallback&&outside,
                "cable router: thin obstacles use exact segment-box visibility and immutable obstacle snapshots");
            bool rejected=false;
            try { new BenchCableRouter(new[]{new BenchCableObstacle {Left=1,Right=-1}}); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"cable router: inverted obstacle geometry is refused");
        }
        private static void DirectAndSearchTransitions()
        {
            foreach (var mode in new[] { WireRoutingMode.SmoothCurve, WireRoutingMode.Orthogonal, WireRoutingMode.Pcb45 })
            {
                var obstacles = new[] { new BenchCableObstacle { Left = -.06, Right = .06,
                    Bottom = -.08, Top = .08, Height = .08, Block = true } };
                var searched = new BenchCableRouter(obstacles);
                var primed = new BenchCableRouter(obstacles);
                var first = searched.Route(P(-.2, 0), P(.2, 0), .0007, mode);
                // Prime identical physical reservations without initializing the
                // second router's A* scratch grids. Scratch state is not physics.
                primed.Reserve(first.Points, .0007);
                var a = searched.Route(P(-.3, -.3), P(.3, -.3), .0007, mode);
                var b = primed.Route(P(-.3, -.3), P(.3, -.3), .0007, mode);
                bool same = SamePath(a, b);
                a = searched.Route(P(-.2, .01), P(.2, .01), .0007, mode);
                b = primed.Route(P(-.2, .01), P(.2, .01), .0007, mode);
                same &= SamePath(a, b);
                SelfTestHost.Check(same, "cable router optimization: search/direct/search transitions depend only on reservations, not stale scratch arrays");
            }
        }
        private static bool SamePath(BenchCableRoute a, BenchCableRoute b)
        {
            if (a.ElevatedFallback != b.ElevatedFallback || a.Points.Count != b.Points.Count)
                return false;
            for (int i = 0; i < a.Points.Count; i++)
                if (a.Points[i].X != b.Points[i].X || a.Points[i].Y != b.Points[i].Y || a.Points[i].Z != b.Points[i].Z)
                    return false;
            return true;
        }
        public static void Run()
        {
            CleanRoutesAndExactVisibility();
            DirectAndSearchTransitions();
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
