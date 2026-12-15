using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalWireRouteBoundaryTests
    {
        private static readonly PinId A=PinId.Of(new ComponentInstanceId("a"),"P");
        private static readonly PinId B=PinId.Of(new ComponentInstanceId("b"),"N");
        private static readonly WireRouteId Id=new WireRouteId("route");
        public static void Run()
        {
            TransparentColoursRefused();
            VisibleColoursRetained();
            AppearanceCopyBoundaries();
            IdentityRefusals();
            RadiusRefusals();
            ModeRefusals();
            PointFiniteBoundaries();
            PointValueSemantics();
            CopyMethodsPreserveTopology();
            MapAddSetRemove();
            MapCloneIsolation();
            MapOrdering();
            OrphanWarning();
            DisconnectedWarning();
            DifferentNetWarning();
            ConnectedRouteHasNoWarning();
            RouteMapDoesNotCreateConnectivity();
        }
        private static WireRoute Route(uint colour=0xFF123456,double radius=.0004,WireRoutingMode mode=WireRoutingMode.Polyline)
        {
            return new WireRoute(Id,A,B,new[] {new WireRoutePoint(.1,.2,.3)},mode,colour,radius);
        }
        private static void TransparentColoursRefused()
        {
            foreach(uint colour in new uint[] {0,0x00000001,0x0000FF00,0x00FF0000,0x00FFFFFF})
            {
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>Route(colour),"route alpha: every alpha-zero colour is refused, not only integer zero");
                var original=Route();
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>original.WithAppearance(colour,.0004),"route alpha: appearance update cannot introduce invisible route");
                SelfTestHost.Check(original.ColorArgb==0xFF123456,"route alpha: rejected appearance update preserves original colour");
            }
        }
        private static void VisibleColoursRetained()
        {
            foreach(uint colour in new uint[] {0x01000000,0x01123456,0x7F123456,0xFF000000,0xFFFFFFFF})
            {
                var route=Route(colour);
                SelfTestHost.Check(route.ColorArgb==colour,"route alpha: every nonzero alpha is retained exactly without forced opacity");
                SelfTestHost.Check(route.WithControlPoints(null).ColorArgb==colour,"route alpha: control replacement preserves partial opacity");
                SelfTestHost.Check(route.WithMode(WireRoutingMode.Orthogonal).ColorArgb==colour,"route alpha: mode replacement preserves partial opacity");
            }
        }
        private static void AppearanceCopyBoundaries()
        {
            var original=Route();
            var copy=original.WithAppearance(0x7F765432,WireRoute.MaximumRadiusMetres);
            SelfTestHost.Check(copy.ColorArgb==0x7F765432&&copy.RadiusMetres==WireRoute.MaximumRadiusMetres,"route appearance: explicit new colour and maximum radius retained");
            SelfTestHost.Check(original.ColorArgb==0xFF123456&&original.RadiusMetres==.0004,"route appearance: original object unchanged");
            SelfTestHost.Check(copy.Id==original.Id&&copy.StartPin==A&&copy.EndPin==B,"route appearance: visual editing does not change route or terminal identity");
            SelfTestHost.Check(copy.ControlPoints.SequenceEqual(original.ControlPoints),"route appearance: changing colour/radius preserves authored bends");
        }
        private static void IdentityRefusals()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>new WireRoute(default(WireRouteId),A,B,null,WireRoutingMode.Polyline,0xFF000000,.0004),"route identity: empty route ID refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new WireRoute(Id,default(PinId),B,null,WireRoutingMode.Polyline,0xFF000000,.0004),"route identity: empty start refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new WireRoute(Id,A,default(PinId),null,WireRoutingMode.Polyline,0xFF000000,.0004),"route identity: empty end refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new WireRoute(Id,A,A,null,WireRoutingMode.Polyline,0xFF000000,.0004),"route identity: self route refused");
            SelfTestHost.Check(Id==new WireRouteId("route")&&Id!=new WireRouteId("Route"),"route identity: stable ordinal equality");
            SelfTestHost.Check(Id.GetHashCode()==new WireRouteId("route").GetHashCode(),"route identity: equal IDs have equal hashes");
            SelfTestHost.Check(default(WireRouteId).IsEmpty&&default(WireRouteId).ToString()=="","route identity: empty typed ID has safe display");
        }
        private static void RadiusRefusals()
        {
            foreach(double radius in new[] {0,-.001,double.NaN,double.PositiveInfinity,double.NegativeInfinity,WireRoute.MinimumRadiusMetres*.99,WireRoute.MaximumRadiusMetres*1.01})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>Route(radius:radius),"route radius: outside declared insulation-radius support refused");
            SelfTestHost.Check(Route(radius:WireRoute.MinimumRadiusMetres).RadiusMetres==WireRoute.MinimumRadiusMetres,"route radius: exact minimum accepted");
            SelfTestHost.Check(Route(radius:WireRoute.MaximumRadiusMetres).RadiusMetres==WireRoute.MaximumRadiusMetres,"route radius: exact maximum accepted");
            var original=Route();
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>original.WithAppearance(0xFF000000,double.NaN),"route radius: appearance copy revalidates radius");
            SelfTestHost.Check(original.RadiusMetres==.0004,"route radius: failed copy preserves original radius");
        }
        private static void ModeRefusals()
        {
            foreach(var mode in Enum.GetValues<WireRoutingMode>())
            {
                var route=Route(mode:mode);
                SelfTestHost.Check(route.Mode==mode,"route mode: every existing mode remains supported");
                SelfTestHost.Check(route.WithAppearance(0xFF000000,.0005).Mode==mode,"route mode: appearance copy preserves selected existing mode");
            }
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>Route(mode:(WireRoutingMode)999),"route mode: unknown enum value refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>Route().WithMode((WireRoutingMode)(-1)),"route mode: copy cannot bypass enum validation");
        }
        private static void PointFiniteBoundaries()
        {
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>new WireRoutePoint(value,0,0),"route point: nonfinite X refused");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>new WireRoutePoint(0,value,0),"route point: nonfinite Y refused");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>new WireRoutePoint(0,0,value),"route point: nonfinite Z refused");
            }
            var zero=default(WireRoutePoint);
            SelfTestHost.Check(zero.Equals(new WireRoutePoint(0,0,0)),"route point: default origin is valid finite geometry");
            var signed=new WireRoutePoint(-.1,.2,-.3);
            SelfTestHost.Check(signed.X==-.1&&signed.Y==.2&&signed.Z==-.3,"route point: signed finite workspace coordinates preserved");
        }
        private static void PointValueSemantics()
        {
            var a=new WireRoutePoint(.1,.2,.3);
            var b=new WireRoutePoint(.1,.2,.3);
            var c=new WireRoutePoint(.1,.2,.4);
            SelfTestHost.Check(a.Equals(b)&&a.Equals((object)b),"route point identity: exact coordinate equality agrees for typed and boxed values");
            SelfTestHost.Check(a.GetHashCode()==b.GetHashCode(),"route point identity: equal coordinates have equal hash");
            SelfTestHost.Check(!a.Equals(c)&&!a.Equals(null),"route point identity: distinct point and null are unequal");
            SelfTestHost.Check(new HashSet<WireRoutePoint> {a,b,c}.Count==2,"route point identity: set deduplicates only identical coordinate triples");
        }
        private static void CopyMethodsPreserveTopology()
        {
            var original=Route();
            var variants=new[] {original.WithControlPoints(null),original.WithAppearance(0xFF000000,.0005),original.WithMode(WireRoutingMode.SmoothCurve)};
            foreach(var copy in variants)
            {
                SelfTestHost.Check(copy.Id==Id&&copy.StartPin==A&&copy.EndPin==B,"route copy: all visual copy methods preserve external topology identities");
                SelfTestHost.Check(!ReferenceEquals(original,copy),"route copy: copy methods return distinct objects");
            }
            SelfTestHost.Check(original.ControlPoints.Count==1&&original.Mode==WireRoutingMode.Polyline,"route copy: all copies leave original controls and mode intact");
        }
        private static void MapAddSetRemove()
        {
            var map=new WireRouteMap();
            var original=Route();
            map.Add(original);
            SelfTestHost.Check(map.Count==1&&map.TryGet(Id,out var found)&&ReferenceEquals(found,original),"route map: exact route retained on Add");
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Add(Route()),"route map: Add refuses existing stable identity");
            map.Set(original.WithMode(WireRoutingMode.Orthogonal));
            SelfTestHost.Check(map.Count==1&&map.TryGet(Id,out found)&&found.Mode==WireRoutingMode.Orthogonal,"route map: Set replaces exact identity without growing inventory");
            SelfTestHost.Check(!map.TryGet(default(WireRouteId),out found)&&found==null,"route map: empty lookup reports missing record");
            SelfTestHost.Check(!map.Remove(default(WireRouteId)),"route map: empty removal does not clear inventory");
            SelfTestHost.Check(map.Remove(Id)&&map.Count==0,"route map: exact removal removes one route");
            SelfTestHost.Check(!map.Remove(Id),"route map: repeated removal reports absence");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>map.Add(null),"route map: null Add refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>map.Set(null),"route map: null Set refused");
        }
        private static void MapCloneIsolation()
        {
            var map=new WireRouteMap();
            map.Add(Route());
            var clone=map.Clone();
            clone.Set(Route().WithControlPoints(null));
            SelfTestHost.Check(map.TryGet(Id,out var original)&&original.ControlPoints.Count==1,"route clone: replacing immutable route in clone does not alter source");
            SelfTestHost.Check(clone.TryGet(Id,out var replacement)&&replacement.ControlPoints.Count==0,"route clone: replacement belongs only to clone");
            clone.Remove(Id);
            SelfTestHost.Check(map.Count==1&&clone.Count==0,"route clone: inventory removal is independent");
            var snapshot=map.Routes;
            map.Remove(Id);
            SelfTestHost.Check(snapshot.Count==1,"route map snapshot: returned inventory does not shrink after map edit");
        }
        private static void MapOrdering()
        {
            var map=new WireRouteMap();
            foreach(string name in new[] {"z","a","A"})
                map.Add(new WireRoute(new WireRouteId(name),A,B,null,WireRoutingMode.Polyline,0xFF000000,.0004));
            SelfTestHost.Check(map.Routes.Select(r=>r.Id.Value).SequenceEqual(new[] {"A","a","z"}),"route map order: serialization inventory is ordinal and deterministic");
            map.Set(new WireRoute(new WireRouteId("a"),B,A,null,WireRoutingMode.Orthogonal,0xFF000000,.0005));
            SelfTestHost.Check(map.Routes.Select(r=>r.Id.Value).SequenceEqual(new[] {"A","a","z"}),"route map order: replacement does not perturb stable key order");
        }
        private static CircuitGraph Graph(bool connectA,bool connectB,bool sameNet=true)
        {
            var graph=new CircuitGraph();
            foreach(var owner in new[] {A.Owner,B.Owner})
            {
                graph.AddComponent(owner,new ComponentDefinitionId("fixture"),owner.Value);
                graph.SetPins(owner,new[] {new PinDefinition(owner==A.Owner?"P":"N",PinElectricalType.Passive,1)});
            }
            var net=new NetId("signal");
            graph.AddNet(net,false);
            graph.AddNet(new NetId("other"),false);
            if(connectA) graph.Connect(A,net);
            if(connectB) graph.Connect(B,sameNet?net:new NetId("other"));
            return graph;
        }
        private static WireRouteMap Map()
        {
            var map=new WireRouteMap();
            map.Add(Route());
            return map;
        }
        private static void OrphanWarning()
        {
            var graph=new CircuitGraph();
            var map=Map();
            var problems=map.Validate(graph);
            SelfTestHost.Check(problems.Count==1&&problems[0].Severity=="warning","route validation: missing endpoint owner is a retained repairable warning");
            SelfTestHost.Check(problems[0].Object==Id.Value,"route validation: warning identifies actual route");
            SelfTestHost.Check(map.Count==1,"route validation: reporting orphan does not delete authored presentation");
        }
        private static void DisconnectedWarning()
        {
            var graph=Graph(true,false);
            var map=Map();
            var problems=map.Validate(graph);
            SelfTestHost.Check(problems.Count==1&&problems[0].Severity=="warning","route validation: disconnected endpoint is not presented as actual connection");
            SelfTestHost.Check(graph.NetOf(B).IsEmpty,"route validation: validation cannot repair disconnected pin by geometry");
            SelfTestHost.Check(map.Count==1,"route validation: disconnected route remains available for explicit repair");
        }
        private static void DifferentNetWarning()
        {
            var graph=Graph(true,true,false);
            var problems=Map().Validate(graph);
            SelfTestHost.Check(problems.Count==1&&problems[0].Severity=="warning","route validation: different endpoint nets remain a stale-route warning");
            SelfTestHost.Check(graph.NetOf(A)!=graph.NetOf(B),"route validation: checking visual route never merges distinct nets");
        }
        private static void ConnectedRouteHasNoWarning()
        {
            var graph=Graph(true,true);
            var map=Map();
            SelfTestHost.Check(map.Validate(graph).Count==0,"route validation: exact existing same-net endpoints have no route warning");
            SelfTestHost.Check(map.Count==1,"route validation: valid route retained");
            SelfTestHost.Check(map.Validate(null).Count==0,"route validation: established optional graph-audit behavior retained");
        }
        private static void RouteMapDoesNotCreateConnectivity()
        {
            var graph=Graph(false,false);
            var map=Map();
            map.Set(Route().WithControlPoints(new[] {new WireRoutePoint(0,0,0),new WireRoutePoint(.2,.2,.2)}));
            SelfTestHost.Check(graph.NetOf(A).IsEmpty&&graph.NetOf(B).IsEmpty,"route authority: drawing a path never creates logical pin assignments");
            map.Remove(Id);
            SelfTestHost.Check(graph.PinConnectionCount==0,"route authority: removing presentation never edits logical topology");
        }
    }
}
