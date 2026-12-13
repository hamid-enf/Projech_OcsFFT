using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core
{
    internal static class CableClearanceAuditTests
    {
        private static BenchCablePoint P(double x,double y,double z=.02)=>new BenchCablePoint(x,y,z);
        public static void Run()
        { CableClearanceOptimizationTests.Run(); SegmentGeometry(); ContinuousInteriorCrossing(); BodiesAndTerminalAccess(); ReservationSymmetryAndBudget(); }
        private static void SegmentGeometry()
        {
            BenchCablePoint a,b;
            double d=CableClearanceAudit.SegmentDistance(P(-1,0),P(1,0),P(0,-1),P(0,1),out a,out b);
            SelfTestHost.Check(d==0&&a.X==0&&a.Y==0&&b.X==0&&b.Y==0,"cable clearance: closest finite 3D segments find interior/interior crossing, not just endpoint distances");
            d=CableClearanceAudit.SegmentDistance(P(0,0),P(1,0),P(.2,.003),P(.8,.003),out a,out b);
            SelfTestHost.Check(Math.Abs(d-.003)<1e-12,"cable clearance: parallel overlapping projections retain actual transverse spacing");
            d=CableClearanceAudit.SegmentDistance(P(0,0),P(0,0),P(-1,0,.03),P(1,0,.03),out a,out b);
            SelfTestHost.Check(Math.Abs(d-.01)<1e-12,"cable clearance: zero-length cable segment uses point/segment distance without division by zero");
            d=CableClearanceAudit.SegmentDistance(P(0,0),P(.1,0),P(.2,.1),P(.2,.2),out a,out b);
            SelfTestHost.Check(Math.Abs(d-Math.Sqrt(.02))<1e-12,"cable clearance: skew finite segments clamp closest points to actual endpoints");
        }
        private static void ContinuousInteriorCrossing()
        {
            var audit=new CableClearanceAudit(new List<BenchCableObstacle>());
            var first=new[]{P(-.1,0),P(.1,0)}; audit.Add("a",first,.001);
            audit.Add("b",new[]{P(0,-.1),P(0,.1)},.001);
            SelfTestHost.Check(audit.Complete&&audit.Findings.Count==1&&audit.Findings[0].SurfaceGapMetres.HasValue&&Math.Abs(audit.Findings[0].SurfaceGapMetres.Value+.002)<1e-12,
                "cable clearance: two unsampled long segments crossing internally report insulation overlap with signed surface gap");
            var clear=new CableClearanceAudit(new List<BenchCableObstacle>()); clear.Add("a",first,.001);
            clear.Add("above",new[]{P(0,-.1,.03),P(0,.1,.03)},.001);
            SelfTestHost.Check(clear.Findings.Count==0&&clear.Complete,"cable clearance: a real vertical crossing gap avoids a false XY-only collision");
            SelfTestHost.Check(first[0].X==-.1&&first[1].X==.1,"cable clearance: validation never moves authored geometry or changes electrical connectivity");
        }
        private static void BodiesAndTerminalAccess()
        {
            var body=new BenchCableObstacle {Left=-.01,Right=.01,Bottom=-.01,Top=.01,Height=.05};
            var list=new List<BenchCableObstacle>{body}; var audit=new CableClearanceAudit(list);
            body.Left=-2; // Must not change captured envelope.
            audit.Add("through",new[]{P(-.1,0),P(.1,0)},.001);
            SelfTestHost.Check(audit.Findings.Count==1&&audit.Findings[0].Other=="body-envelope:0","cable clearance: continuous slab intersection detects thin body crossing; obstacle snapshot cannot change after construction");
            var endpoint=new CableClearanceAudit(new[]{new BenchCableObstacle {Left=0,Right=.002,Bottom=-.01,Top=.01,Height=.05}});
            endpoint.Add("tip",new[]{P(.001,0),P(-.1,0)},.0005,terminalAccess:.008);
            SelfTestHost.Check(endpoint.Findings.Count==0,"cable clearance: local terminal-access allowance permits a lead to leave its own body envelope");
            var bad=new CableClearanceAudit(new[]{new BenchCableObstacle {Left=-.05,Right=.05,Bottom=-.01,Top=.01,Height=.05}});
            bad.Add("long-through",new[]{P(0,0),P(.1,0)},.0005,terminalAccess:.008);
            SelfTestHost.Check(bad.Findings.Count==1,"cable clearance: endpoint inside body does not exempt the entire route, only its bounded local access length");
            var shared=new CableClearanceAudit(new List<BenchCableObstacle>());
            shared.Add("horizontal",new[]{P(0,0),P(.1,0)},.0005);
            shared.Add("vertical",new[]{P(0,0),P(0,.1)},.0005);
            SelfTestHost.Check(shared.Findings.Count==0,"cable clearance: exact shared endpoint has a bounded termination allowance, not a false full-length overlap");
        }
        private static void ReservationSymmetryAndBudget()
        {
            var a=new[]{P(-.1,0),P(.1,0)}; var b=new[]{P(-.1,.003),P(.1,.003)};
            var forward=new CableClearanceAudit(new List<BenchCableObstacle>()); forward.Add("a",a,.0005,clearance:.004); forward.Add("b",b,.0005,clearance:0);
            var reverse=new CableClearanceAudit(new List<BenchCableObstacle>()); reverse.Add("b",b,.0005,clearance:0); reverse.Add("a",a,.0005,clearance:.004);
            SelfTestHost.Check(forward.Findings.Count==1&&reverse.Findings.Count==1,"cable clearance: pair uses the stricter requested gap, independent of reservation order");
            var budget=new CableClearanceAudit(new List<BenchCableObstacle>(),1); budget.Add("a",a,.0005); budget.Add("b",b,.0005); budget.Add("third",new[]{P(-.1,.1),P(.1,.1)},.0005);
            SelfTestHost.Check(!budget.Complete&&budget.ComparisonCount==1&&budget.ToText().Contains("INCOMPLETE"),"cable clearance: exhausted work budget reports incomplete, never silently means all routes safe");
            int count=forward.Findings.Count; bool refused=false;
            try { forward.Add("invalid",new[]{P(double.NaN,0),P(0,0)},.001); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused&&forward.Findings.Count==count,"cable clearance: malformed inputs are refused before changing diagnostic state");
            refused=false; try { forward.Add("a",a,.001); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"cable clearance: duplicate route identities are refused instead of comparing a path accidentally with itself");
        }
    }
}
