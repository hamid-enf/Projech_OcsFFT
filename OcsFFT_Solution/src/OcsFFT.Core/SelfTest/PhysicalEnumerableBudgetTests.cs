using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalEnumerableBudgetTests
    {
        private sealed class Inventory<T> : IEnumerable<T>
        {
            private readonly Func<int,T> _item;
            private readonly int _count;
            private readonly int _maximumReads;
            internal int Reads;
            internal int Disposals;
            internal Inventory(int count,int maximumReads,Func<int,T> item)
            {
                _count=count;
                _maximumReads=maximumReads;
                _item=item;
            }
            public IEnumerator<T> GetEnumerator()
            {
                try
                {
                    for(int i=0;i<_count;i++)
                    {
                        Reads++;
                        if(Reads>_maximumReads) throw new InvalidOperationException("Boundary consumer read beyond the first excess item.");
                        yield return _item(i);
                    }
                }
                finally
                {
                    Disposals++;
                }
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private static readonly PinId Start=PinId.Of(new ComponentInstanceId("budget.start"),"P");
        private static readonly PinId End=PinId.Of(new ComponentInstanceId("budget.end"),"N");
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Authored unrun bounded-enumeration witness");
        public static void Run()
        {
            RoutePointsExactBudget();
            RoutePointsStopAtFirstExcess();
            RoutePointsCopied();
            RoutePointsThrowingProducer();
            HarnessAssignmentsExactBudget();
            HarnessAssignmentsStopAtFirstExcess();
            HarnessNetsExactBudget();
            HarnessNetsStopAtFirstExcess();
            HarnessRoutesExactBudget();
            HarnessRoutesStopAtFirstExcess();
            TimelineExactBudget();
            TimelineStopsAtFirstExcess();
            TimelineNullStopsImmediately();
            InitialConditionsExactBudget();
            InitialConditionsStopAtFirstExcess();
        }
        private static WireRoute Route(IEnumerable<WireRoutePoint> points,string id="budget.route")
        {
            return new WireRoute(new WireRouteId(id),Start,End,points,WireRoutingMode.Polyline,0xFF123456,.0004);
        }
        private static ProjectPhysicalConnection Connection(int index)
        {
            return new ProjectPhysicalConnection(PinId.Of(new ComponentInstanceId("owner"+index),"P"),new NetId("net"+index));
        }
        private static void RoutePointsExactBudget()
        {
            var points=new Inventory<WireRoutePoint>(64,64,i=>new WireRoutePoint(i*.001,0,.01));
            var route=Route(points);
            SelfTestHost.Check(route.ControlPoints.Count==64,"route enumeration: exact 64-point budget accepted");
            SelfTestHost.Check(points.Reads==64&&points.Disposals==1,"route enumeration: accepted sequence consumed once and disposed");
            SelfTestHost.Check(route.ControlPoints[63].X==.063,"route enumeration: final allowed point retained");
            SelfTestHost.Check(Route(null).ControlPoints.Count==0,"route enumeration: null keeps established direct-route semantics");
        }
        private static void RoutePointsStopAtFirstExcess()
        {
            var points=new Inventory<WireRoutePoint>(int.MaxValue,65,i=>new WireRoutePoint(0,0,.01));
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>Route(points),"route enumeration: unbounded point producer refused at first excess item");
            SelfTestHost.Check(points.Reads==65,"route enumeration: rejection never scans beyond point 65");
            SelfTestHost.Check(points.Disposals==1,"route enumeration: over-budget producer disposed on refusal");
        }
        private static void RoutePointsCopied()
        {
            var points=new List<WireRoutePoint> {new WireRoutePoint(.01,.02,.03)};
            var route=Route(points);
            points[0]=new WireRoutePoint(.04,.05,.06);
            points.Add(new WireRoutePoint(.07,.08,.09));
            SelfTestHost.Check(route.ControlPoints.Count==1,"route enumeration: caller list growth cannot expand retained route");
            SelfTestHost.Check(route.ControlPoints[0].X==.01,"route enumeration: caller list replacement cannot mutate retained point");
            SelfTestHost.Check(route.WithControlPoints(null).ControlPoints.Count==0,"route enumeration: explicit clear remains available");
            SelfTestHost.Check(route.ControlPoints.Count==1,"route enumeration: clearing copied route does not alter original");
        }
        private static void RoutePointsThrowingProducer()
        {
            var source=Route(new[] {new WireRoutePoint(.01,0,0)});
            var points=new Inventory<WireRoutePoint>(2,2,i=>i==1?throw new InvalidOperationException("authored producer refusal"):new WireRoutePoint(0,0,0));
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>source.WithControlPoints(points),"route enumeration: producer exception propagates without partial route replacement");
            SelfTestHost.Check(source.ControlPoints.Count==1&&source.ControlPoints[0].X==.01,"route enumeration: failed WithControlPoints leaves original intact");
            SelfTestHost.Check(points.Disposals==1,"route enumeration: producer disposed even when item production throws");
        }
        private static void HarnessAssignmentsExactBudget()
        {
            var assignments=new Inventory<ProjectPhysicalConnection>(256,256,Connection);
            var plan=new ProjectPhysicalHarnessPlan(assignments);
            SelfTestHost.Check(plan.Connections.Count==256,"harness enumeration: exact terminal assignment budget accepted");
            SelfTestHost.Check(assignments.Reads==256&&assignments.Disposals==1,"harness enumeration: accepted assignments consumed once and disposed");
            SelfTestHost.Check(plan.Connections[255].Pin==Connection(255).Pin,"harness enumeration: final allowed terminal retained");
            SelfTestHost.Check(plan.CreateNets.Count==0&&plan.Routes.Count==0,"harness enumeration: optional inventories remain empty when absent");
        }
        private static void HarnessAssignmentsStopAtFirstExcess()
        {
            var assignments=new Inventory<ProjectPhysicalConnection>(int.MaxValue,257,Connection);
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(assignments),"harness enumeration: oversized terminal producer refused before full materialization");
            SelfTestHost.Check(assignments.Reads==257,"harness enumeration: first excess terminal is sufficient for rejection");
            SelfTestHost.Check(assignments.Disposals==1,"harness enumeration: excess terminal producer disposed");
        }
        private static void HarnessNetsExactBudget()
        {
            var nets=new Inventory<NetId>(64,64,i=>new NetId("created"+i));
            var plan=new ProjectPhysicalHarnessPlan(new[] {Connection(0)},nets);
            SelfTestHost.Check(plan.CreateNets.Count==64,"harness enumeration: exact created-net budget accepted");
            SelfTestHost.Check(nets.Reads==64&&nets.Disposals==1,"harness enumeration: accepted created nets consumed once and disposed");
            SelfTestHost.Check(plan.CreateNets[63]==new NetId("created63"),"harness enumeration: final allowed net identity retained");
        }
        private static void HarnessNetsStopAtFirstExcess()
        {
            var nets=new Inventory<NetId>(int.MaxValue,65,i=>new NetId("created"+i));
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {Connection(0)},nets),"harness enumeration: oversized net producer refused before full materialization");
            SelfTestHost.Check(nets.Reads==65,"harness enumeration: net budget checked at first excess item");
            SelfTestHost.Check(nets.Disposals==1,"harness enumeration: excess net producer disposed");
        }
        private static void HarnessRoutesExactBudget()
        {
            var routes=new Inventory<WireRoute>(256,256,i=>Route(null,"route"+i));
            var plan=new ProjectPhysicalHarnessPlan(new[] {Connection(0)},routes:routes);
            SelfTestHost.Check(plan.Routes.Count==256,"harness enumeration: exact declared-route budget accepted");
            SelfTestHost.Check(routes.Reads==256&&routes.Disposals==1,"harness enumeration: accepted routes consumed once and disposed");
            SelfTestHost.Check(plan.Routes[255].Id==new WireRouteId("route255"),"harness enumeration: final allowed route retained");
        }
        private static void HarnessRoutesStopAtFirstExcess()
        {
            var routes=new Inventory<WireRoute>(int.MaxValue,257,i=>Route(null,"route"+i));
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {Connection(0)},routes:routes),"harness enumeration: oversized route producer refused before full materialization");
            SelfTestHost.Check(routes.Reads==257,"harness enumeration: route budget checked at first excess item");
            SelfTestHost.Check(routes.Disposals==1,"harness enumeration: excess route producer disposed");
        }
        private static void TimelineExactBudget()
        {
            var edges=new Inventory<AssemblyDriveEdge>(2048,2048,i=>new AssemblyDriveEdge((i+1)*.001,i%2));
            var timeline=new AssemblyDriveTimeline(0,edges,Evidence);
            SelfTestHost.Check(timeline.Edges.Count==2048,"timeline enumeration: exact edge inventory budget accepted");
            SelfTestHost.Check(edges.Reads==2048&&edges.Disposals==1,"timeline enumeration: accepted edges consumed once and disposed");
            SelfTestHost.Check(timeline.Edges[2047].Seconds==2.048,"timeline enumeration: final allowed edge retained");
            SelfTestHost.Check(timeline.At(10)==1,"timeline enumeration: complete bounded edge set remains sampleable");
        }
        private static void TimelineStopsAtFirstExcess()
        {
            var edges=new Inventory<AssemblyDriveEdge>(int.MaxValue,2049,i=>new AssemblyDriveEdge((i+1)*.001,i%2));
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,edges,Evidence),"timeline enumeration: oversized edge producer refused before full materialization");
            SelfTestHost.Check(edges.Reads==2049,"timeline enumeration: first excess edge triggers refusal");
            SelfTestHost.Check(edges.Disposals==1,"timeline enumeration: excess edge producer disposed");
        }
        private static void TimelineNullStopsImmediately()
        {
            var edges=new Inventory<AssemblyDriveEdge>(int.MaxValue,1,i=>null);
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,edges,Evidence),"timeline enumeration: first null edge refused without scanning tail");
            SelfTestHost.Check(edges.Reads==1,"timeline enumeration: null record stops enumeration immediately");
            SelfTestHost.Check(edges.Disposals==1,"timeline enumeration: null-record producer disposed");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new AssemblyDriveTimeline(0,null,Evidence),"timeline enumeration: null edge inventory refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,Array.Empty<AssemblyDriveEdge>(),Evidence),"timeline enumeration: empty edge inventory refused");
        }
        private static void InitialConditionsExactBudget()
        {
            var values=new Inventory<KeyValuePair<string,double>>(64,64,i=>new KeyValuePair<string,double>("net"+i,i));
            var settings=new ProjectPhysicalSettings(initial:values);
            SelfTestHost.Check(settings.InitialVolts.Count==64,"initial enumeration: exact net-initial inventory budget accepted");
            SelfTestHost.Check(values.Reads==64&&values.Disposals==1,"initial enumeration: accepted records consumed once and disposed");
            SelfTestHost.Check(settings.Initial(new NetId("net63"))==63,"initial enumeration: final allowed initial potential retained");
        }
        private static void InitialConditionsStopAtFirstExcess()
        {
            var values=new Inventory<KeyValuePair<string,double>>(int.MaxValue,65,i=>new KeyValuePair<string,double>("net"+i,0));
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalSettings(initial:values),"initial enumeration: unbounded initial producer refused at nodal inventory limit");
            SelfTestHost.Check(values.Reads==65,"initial enumeration: only first excess record is inspected");
            SelfTestHost.Check(values.Disposals==1,"initial enumeration: oversized producer disposed on refusal");
        }
    }
}
