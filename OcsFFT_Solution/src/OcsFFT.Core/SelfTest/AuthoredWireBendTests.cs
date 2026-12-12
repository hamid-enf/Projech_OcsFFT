using System;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core
{
    internal static class AuthoredWireBendTests
    {
        private static BenchCablePoint P(double x,double y)=>new BenchCablePoint(x,y,.01);
        private static WireRoute Route(WireRoutingMode mode=WireRoutingMode.Polyline)
        {
            return new WireRoute(new WireRouteId("wire"),new PinId("a.1"),new PinId("b.1"),
                new[]{new WireRoutePoint(.02,0,.01)},mode,0xff00ff00,.00036);
        }
        public static void Run()
        {
            var route=Route(); var start=P(0,0); var end=P(.02,.02);
            var plan=AuthoredWireBendPlan.Create(route,start,end,.004,.00005);
            SelfTestHost.Check(plan.Bends.AllCornersRounded&&plan.Change.After.ControlPoints.Count>1&&plan.Change.After.ControlPoints.Count<=64
                &&plan.Change.After.StartPin.Equals(route.StartPin)&&plan.Change.After.EndPin.Equals(route.EndPin)&&plan.SelfCheck.Passed,
                "authored bends: bounded sampled arc controls preserve route/pin identity and pass supplied nonlocal chord self-check");
            var routes=new WireRouteMap(); routes.Add(route); var history=new WireRouteGeometryHistory(2);
            history.Commit(plan.Change,routes,start,end); WireRoute current; routes.TryGet(route.Id,out current);
            SelfTestHost.Check(WireRouteGeometryChange.Same(current,plan.Change.After)&&history.UndoCount==1&&history.RedoCount==0,
                "authored bends: apply mutates only selected route map after full validation");
            history.Undo(routes,start,end); routes.TryGet(route.Id,out current);
            SelfTestHost.Check(WireRouteGeometryChange.Same(current,route)&&history.RedoCount==1,"authored bends: exact original controls/style restored by bounded session undo");
            history.Redo(routes,start,end); routes.TryGet(route.Id,out current);
            routes.Set(current.WithAppearance(0xff112233,current.RadiusMetres)); bool refused=false;
            try { history.Undo(routes,start,end); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused&&history.UndoCount==1,"authored bends: intervening appearance edit blocks stale undo without consuming history");
            var moved=AuthoredWireBendPlan.Create(route,start,end,.004,.00005); var clean=new WireRouteMap(); clean.Add(route); refused=false;
            try { moved.Change.Apply(clean,P(.001,0),end); } catch(InvalidOperationException) { refused=true; }
            clean.TryGet(route.Id,out current);
            SelfTestHost.Check(refused&&WireRouteGeometryChange.Same(current,route),"authored bends: changed resolved endpoints refuse before route mutation");
            refused=false; try { AuthoredWireBendPlan.Create(Route(WireRoutingMode.SmoothCurve),start,end,.004,.00005); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"authored bends: no silent baking/reinterpretation of smooth/automatic route modes");
            refused=false; try { AuthoredWireBendPlan.Create(route,start,end,.0001,.00005); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"authored bends: target tube inner radius cannot be nonpositive");
            var token=new CancellationTokenSource(); token.Cancel(); refused=false;
            try { AuthoredWireBendPlan.Create(route,start,end,.004,.00005,token.Token); } catch(OperationCanceledException) { refused=true; } token.Dispose();
            SelfTestHost.Check(refused,"authored bends: cancelled preparation writes no route");
            var budget=AuthoredWireSelfCheck.Analyze(route,new[]{start,P(.02,0),end},plan.Bends.Points,1);
            SelfTestHost.Check(!budget.Complete&&!budget.Passed,"authored self-check: exhausted geometric work budget is not a clearance pass");
            SelfTestHost.Check(plan.ToCsv().Contains("before")&&plan.ToCsv().Contains("after")&&plan.ToText().Contains("POLYLINE"),
                "authored bend export: before/after coordinates and sampled-not-analytic persistence are explicit");
            history.Clear(); SelfTestHost.Check(history.UndoCount==0&&history.RedoCount==0,"authored bends: document replacement can clear session history completely");
        }
    }
}
