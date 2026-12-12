using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core
{
    internal static class CableSelfClearanceTests
    {
        private static BenchCablePoint P(double x,double y,double z=.02)=>new BenchCablePoint(x,y,z);
        public static void Run()
        {
            var bow=new[]{P(-.1,-.1),P(.1,.1),P(-.1,.1),P(.1,-.1)};
            var audit=new CableClearanceAudit(new List<BenchCableObstacle>()); audit.Add("bow",bow,.001);
            SelfTestHost.Check(audit.Complete&&audit.Findings.Count==1&&audit.Findings[0].Kind=="distant self-clearance"&&audit.Findings[0].SurfaceGapMetres.Value<0,
                "self-clearance: distant segments of one authored polyline crossing internally report insulation overlap");
            var straight=new List<BenchCablePoint>(); for(int i=0;i<=1000;i++) straight.Add(P(-.5+i*.001,0));
            var dense=new CableClearanceAudit(new List<BenchCableObstacle>()); dense.Add("dense straight",straight,.0007);
            SelfTestHost.Check(dense.Complete&&dense.Findings.Count==0&&dense.ComparisonCount<100000,
                "self-clearance: dense adjacent tube samples are not false self-collisions; spatial candidates avoid quadratic all-pairs work");
            var closed=new CableClearanceAudit(new List<BenchCableObstacle>());
            closed.Add("loop",new[]{P(0,0),P(.1,0),P(.1,.1),P(0,.1),P(0,0)},.0005);
            SelfTestHost.Check(closed.Complete&&closed.Findings.Count==0,"self-clearance: local closed-loop terminal access does not exempt a distant interior but permits the common endpoint");
            var raised=new CableClearanceAudit(new List<BenchCableObstacle>());
            raised.Add("3D",new[]{P(-.1,-.1),P(.1,.1),P(-.1,.1,.04),P(.1,-.1,.04)},.001);
            SelfTestHost.Check(raised.Complete&&raised.Findings.Count==0,"self-clearance: projected crossing separated in Z is not a self-collision");
            var router=new BenchCableRouter(new List<BenchCableObstacle>());
            router.Reserve(new[]{P(-.4,0,.02),P(.4,0,.02)},.004);
            var cross=router.Route(P(0,-.2,.004),P(0,.2,.004),.0005); double centre=0;
            foreach(var p in cross.Points) if(Math.Abs(p.Y)<.002) centre=Math.Max(centre,p.Z);
            SelfTestHost.Check(centre>=.0285-1e-10,"continuous reservation: sparse long manual polyline reserves its interior and top insulation surface; a thin crossing clears a thick earlier cable");
            var changed=new BenchCableRouter(new List<BenchCableObstacle>()); bool refused=false;
            try { changed.Reserve(new[]{P(-.4,0,.1),P(double.NaN,0,.1)},.004); } catch(ArgumentException) { refused=true; }
            var clean=changed.Route(P(0,-.2,.004),P(0,.2,.004),.0005);
            var baseline=new BenchCableRouter(new List<BenchCableObstacle>()).Route(P(0,-.2,.004),P(0,.2,.004),.0005);
            bool same=clean.Points.Count==baseline.Points.Count; for(int i=0;same&&i<clean.Points.Count;i++) same=clean.Points[i].Z==baseline.Points[i].Z;
            SelfTestHost.Check(refused&&same,"continuous reservation: invalid late input is rejected atomically, leaving no earlier hidden traffic/height reservation");
        }
    }
}
