using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalNetEditBoundaryTests
    {
        private static readonly NetId Signal=CircuitReviewFixture.Signal;
        private static readonly NetId Return=CircuitReviewFixture.Return;
        private static readonly ComponentInstanceId A=CircuitReviewFixture.First;
        private static readonly ComponentInstanceId B=CircuitReviewFixture.Second;
        public static void Run()
        {
            MergeMovesExactInventory();
            MergePreservesConnectedRoutes();
            MergeGroundRules();
            MergeIdentityRefusals();
            MergeRefusalIsAtomic();
            SplitMovesExactSubset();
            SplitDropsOnlyCrossNetRoutes();
            SplitIdentityRefusals();
            SplitSubsetRefusals();
            SplitRefusalIsAtomic();
            DuplicateWithoutConnections();
            DuplicateWithConnections();
            DuplicateDoesNotDuplicateRoutes();
            DuplicateIdentityCollision();
            TransformSelectionRefusals();
            TransformScalarRefusals();
            TransformWorkspaceRefusal();
            TransformRoundtripTopology();
            RouteNetCreatesGraphBackedTree();
            RouteNetIsIdempotent();
            RouteNetRefusals();
        }
        private static PinId Pin(ComponentInstanceId owner,string name="P") => PinId.Of(owner,name);
        private static LabProject Project()
        {
            var p=CircuitReviewFixture.Create(route:true);
            p.Graph.Connect(Pin(B,"N"),Return);
            return p;
        }
        private static void MergeMovesExactInventory()
        {
            var source=Project();
            var moved=source.Graph.Net(Return).Pins.ToArray();
            string saved=source.ToJson();
            var after=ProjectPhysicalHarness.Merge(source,Signal,Return);
            SelfTestHost.Check(after.Graph.Net(Return)==null,"net merge: absorbed net is removed only after rewiring its terminals");
            foreach(var pin in moved)
                SelfTestHost.Check(after.Graph.NetOf(pin)==Signal,"net merge: every absorbed terminal moves to destination");
            SelfTestHost.Check(after.Graph.Net(Signal).Pins.Count==4,"net merge: destination retains its original terminals plus absorbed terminals");
            SelfTestHost.Check(source.ToJson()==saved,"net merge: source graph and route inventory remain unchanged");
            SelfTestHost.Check(after.PhysicalParts.Count==source.PhysicalParts.Count,"net merge: no part is synthesized or dropped");
        }
        private static void MergePreservesConnectedRoutes()
        {
            var source=Project();
            var returnRoute=new WireRoute(new WireRouteId("return.route"),Pin(A,"N"),Pin(B,"N"),new[] {new WireRoutePoint(.15,.06,.04)},WireRoutingMode.Orthogonal,0xFF123456,.0004);
            source.WireRoutes.Add(returnRoute);
            var after=ProjectPhysicalHarness.Merge(source,Signal,Return);
            SelfTestHost.Check(after.WireRoutes.Count==2,"net merge routes: existing same-net routes survive logical union");
            SelfTestHost.Check(after.WireRoutes.Validate(after.Graph).Count==0,"net merge routes: preserved routes remain backed by authoritative graph");
            SelfTestHost.Check(after.WireRoutes.TryGet(returnRoute.Id,out var retained)&&retained.ControlPoints.SequenceEqual(returnRoute.ControlPoints),"net merge routes: unaffected workspace controls stay exact");
            SelfTestHost.Check(after.WireRoutes.TryGet(CircuitReviewFixture.Route,out _),"net merge routes: destination route also survives");
        }
        private static void MergeGroundRules()
        {
            var source=Project();
            source.Graph.Net(Return).IsGround=true;
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,Signal,Return),"net merge datum: absorbing reference into nonreference destination refused");
            SelfTestHost.Check(source.ToJson()==saved,"net merge datum: refusal preserves original reference");
            var after=ProjectPhysicalHarness.Merge(source,Return,Signal);
            SelfTestHost.Check(after.Graph.Net(Return).IsGround,"net merge datum: explicit reference destination remains reference");
            SelfTestHost.Check(after.Graph.Net(Signal)==null,"net merge datum: nonreference absorbed net removed");
            SelfTestHost.Check(after.Graph.Nets.Count(n=>n.IsGround)==1,"net merge datum: merge does not introduce extra reference");
        }
        private static void MergeIdentityRefusals()
        {
            var source=Project();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,Signal,Signal),"net merge identity: two distinct actual nets required");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,new NetId("missing"),Return),"net merge identity: missing destination refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,Signal,new NetId("missing")),"net merge identity: missing absorbed net refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,default(NetId),Return),"net merge identity: empty destination refused");
        }
        private static void MergeRefusalIsAtomic()
        {
            var source=Project();
            source.PhysicalSettings=source.PhysicalSettings.WithInitial(Return,1);
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Merge(source,Signal,Return),"net merge atomicity: conflicting initial condition refuses whole merge");
            SelfTestHost.Check(source.ToJson()==saved,"net merge atomicity: no pin movement, route change or initial pruning leaks");
            SelfTestHost.Check(source.Graph.Net(Return).Pins.Count==2,"net merge atomicity: absorbed inventory remains original after refusal");
        }
        private static void SplitMovesExactSubset()
        {
            var source=Project();
            string saved=source.ToJson();
            var created=new NetId("split.node");
            var after=ProjectPhysicalHarness.Split(source,Signal,created,new[] {Pin(B)});
            SelfTestHost.Check(after.Graph.NetOf(Pin(B))==created,"net split: selected actual terminal moves to explicit new node");
            SelfTestHost.Check(after.Graph.NetOf(Pin(A))==Signal,"net split: unselected terminal stays on source node");
            SelfTestHost.Check(after.Graph.NetOf(Pin(A,"N"))==Return&&after.Graph.NetOf(Pin(B,"N"))==Return,"net split: unrelated net terminals stay unchanged");
            SelfTestHost.Check(after.Graph.Net(created).Pins.Count==1&&after.Graph.Net(Signal).Pins.Count==1,"net split: both resulting node inventories are exact");
            SelfTestHost.Check(!after.Graph.Net(created).IsGround,"net split: created node is not implicit datum");
            SelfTestHost.Check(source.ToJson()==saved,"net split: source project remains exact");
        }
        private static void SplitDropsOnlyCrossNetRoutes()
        {
            var source=Project();
            var route=new WireRoute(new WireRouteId("return.route"),Pin(A,"N"),Pin(B,"N"),null,WireRoutingMode.Polyline,0xFF000000,.0004);
            source.WireRoutes.Add(route);
            var after=ProjectPhysicalHarness.Split(source,Signal,new NetId("split.node"),new[] {Pin(B)});
            SelfTestHost.Check(!after.WireRoutes.TryGet(CircuitReviewFixture.Route,out _),"net split routes: route crossing newly separated nets removed");
            SelfTestHost.Check(after.WireRoutes.TryGet(route.Id,out _),"net split routes: unrelated graph-backed route remains");
            SelfTestHost.Check(after.WireRoutes.Validate(after.Graph).Count==0,"net split routes: no newly stale route is returned");
            SelfTestHost.Check(source.WireRoutes.Count==2,"net split routes: source route inventory unchanged");
        }
        private static void SplitIdentityRefusals()
        {
            var source=Project();
            var pins=new[] {Pin(B)};
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,new NetId("missing"),new NetId("created"),pins),"net split identity: missing original node refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,Return,pins),"net split identity: existing destination cannot be overwritten");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,Signal,pins),"net split identity: original cannot also be created identity");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,default(NetId),pins),"net split identity: empty destination refused");
        }
        private static void SplitSubsetRefusals()
        {
            var source=Project();
            var created=new NetId("created");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalHarness.Split(source,Signal,created,null),"net split subset: null selection refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,created,Array.Empty<PinId>()),"net split subset: empty selection refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,created,new[] {Pin(A),Pin(B)}),"net split subset: entire source inventory is not a proper split");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,created,new[] {Pin(A),Pin(A)}),"net split subset: duplicate terminal refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,created,new[] {Pin(A,"N")}),"net split subset: terminal from different original net refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,created,new[] {default(PinId)}),"net split subset: empty terminal refused");
        }
        private static void SplitRefusalIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Split(source,Signal,new NetId("created"),new[] {Pin(A,"N")}),"net split atomicity: wrong-net terminal refuses operation");
            SelfTestHost.Check(source.ToJson()==saved,"net split atomicity: failed request cannot leak new node or prune routes");
            SelfTestHost.Check(source.Graph.Net(new NetId("created"))==null,"net split atomicity: source retains no attempted destination");
        }
        private static void DuplicateWithoutConnections()
        {
            var source=Project();
            var created=new ComponentInstanceId("duplicate");
            var pose=new Placement(.25,.12,.04,.3);
            var after=ProjectPhysicalHarness.Duplicate(source,A,created,pose,"R3",false);
            SelfTestHost.Check(after.PhysicalParts.Count==source.PhysicalParts.Count+1,"part duplicate: exactly one retained part added");
            SelfTestHost.Check(after.Graph.Component(created).Reference=="R3","part duplicate: explicit new reference retained");
            SelfTestHost.Check(after.Placements.TryGet(created,out var retained)&&retained.Equals(pose),"part duplicate: explicit new pose retained");
            SelfTestHost.Check(after.Graph.NetOf(Pin(created)).IsEmpty&&after.Graph.NetOf(Pin(created,"N")).IsEmpty,"part duplicate: default copy introduces no hidden electrical connections");
            SelfTestHost.Check(source.Graph.Component(created)==null,"part duplicate: source inventory remains unchanged");
        }
        private static void DuplicateWithConnections()
        {
            var source=Project();
            var created=new ComponentInstanceId("duplicate.connected");
            var after=ProjectPhysicalHarness.Duplicate(source,A,created,new Placement(.25,.12,.04,0),"R3",true);
            foreach(string name in source.PhysicalParts.Require(A).Pins)
                SelfTestHost.Check(after.Graph.NetOf(Pin(created,name))==source.Graph.NetOf(Pin(A,name)),"part duplicate connected: explicit retainConnections copies actual net assignment for each real terminal");
            SelfTestHost.Check(after.PhysicalParts.Require(created).CatalogId==source.PhysicalParts.Require(A).CatalogId,"part duplicate connected: same independent construction identity retained");
            SelfTestHost.Check(after.BreadboardSeats.Seats.All(s=>s.Pin.Owner!=created),"part duplicate connected: electrical copying does not invent mechanical seating");
        }
        private static void DuplicateDoesNotDuplicateRoutes()
        {
            var source=Project();
            var created=new ComponentInstanceId("duplicate.routes");
            var after=ProjectPhysicalHarness.Duplicate(source,A,created,new Placement(.25,.12,.04,0),"R3",true);
            SelfTestHost.Check(after.WireRoutes.Count==source.WireRoutes.Count,"part duplicate routes: no route identities or geometry are cloned implicitly");
            SelfTestHost.Check(after.WireRoutes.Routes.All(r=>r.StartPin.Owner!=created&&r.EndPin.Owner!=created),"part duplicate routes: new pin topology has no fabricated visual wire");
            SelfTestHost.Check(after.WireRoutes.Validate(after.Graph).Count==0,"part duplicate routes: original graph-backed route stays valid");
        }
        private static void DuplicateIdentityCollision()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Duplicate(source,A,B,new Placement(0,0,.03,0),"collision",false),"part duplicate identity: existing component cannot be overwritten");
            SelfTestHost.Check(source.ToJson()==saved,"part duplicate identity: refusal preserves both original constructions");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Duplicate(source,new ComponentInstanceId("missing"),new ComponentInstanceId("created"),new Placement(0,0,.03,0),"R3",false),"part duplicate identity: missing original construction refused");
        }
        private static void TransformSelectionRefusals()
        {
            var source=Project();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalHarness.TransformGroup(source,null,0,0,0,0,0,0),"group transform selection: null inventory refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,Array.Empty<ComponentInstanceId>(),0,0,0,0,0,0),"group transform selection: empty inventory refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A,A},0,0,0,0,0,0),"group transform selection: duplicate owner refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {new ComponentInstanceId("missing")},0,0,0,0,0,0),"group transform selection: missing retained construction refused");
        }
        private static void TransformScalarRefusals()
        {
            var source=Project();
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},value,0,0,0,0,0),"group transform scalar: nonfinite X translation refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},0,value,0,0,0,0),"group transform scalar: nonfinite Y translation refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},0,0,value,0,0,0),"group transform scalar: nonfinite Z translation refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},0,0,0,value,0,0),"group transform scalar: nonfinite rotation refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},0,0,0,0,value,0),"group transform scalar: nonfinite X pivot refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},0,0,0,0,0,value),"group transform scalar: nonfinite Y pivot refused");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A},0,0,0,Math.PI*2+.01,0,0),"group transform scalar: rotation beyond one revolution refused");
        }
        private static void TransformWorkspaceRefusal()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.TransformGroup(source,new[] {A,B},.4,0,0,0,0,0),"group transform bounds: out-of-workspace pose refuses whole group");
            SelfTestHost.Check(source.ToJson()==saved,"group transform bounds: refused group preserves poses and route control points");
            SelfTestHost.Check(source.WireRoutes.Routes.Single().ControlPoints.Count==1,"group transform bounds: failure cannot partially reset route");
        }
        private static void TransformRoundtripTopology()
        {
            var source=Project();
            var owners=new[] {A,B};
            var moved=ProjectPhysicalHarness.TransformGroup(source,owners,.01,-.02,.005,0,0,0);
            var restored=ProjectPhysicalHarness.TransformGroup(moved,owners,-.01,.02,-.005,0,0,0);
            foreach(var owner in owners)
            {
                source.Placements.TryGet(owner,out var original);
                restored.Placements.TryGet(owner,out var final);
                SelfTestHost.Check(Math.Abs(final.X-original.X)<1e-12&&Math.Abs(final.Y-original.Y)<1e-12&&Math.Abs(final.Z-original.Z)<1e-12,"group transform inverse: translations roundtrip actual body pose within floating resolution");
                foreach(string pin in source.PhysicalParts.Require(owner).Pins)
                    SelfTestHost.Check(restored.Graph.NetOf(Pin(owner,pin))==source.Graph.NetOf(Pin(owner,pin)),"group transform inverse: exact terminal topology unchanged");
            }
        }
        private static void RouteNetCreatesGraphBackedTree()
        {
            var source=Project();
            source.WireRoutes.Remove(CircuitReviewFixture.Route);
            var after=ProjectPhysicalHarness.RouteNet(source,Signal,WireRoutingMode.Orthogonal,0xFF123456,.0005);
            SelfTestHost.Check(after.WireRoutes.Count==1,"net tree: two explicitly connected actual terminals need one visual edge");
            var route=after.WireRoutes.Routes.Single();
            SelfTestHost.Check(after.Graph.NetOf(route.StartPin)==Signal&&after.Graph.NetOf(route.EndPin)==Signal,"net tree: generated presentation references only actual same-net terminals");
            SelfTestHost.Check(route.Mode==WireRoutingMode.Orthogonal&&route.ColorArgb==0xFF123456&&route.RadiusMetres==.0005,"net tree: explicit appearance retained");
            SelfTestHost.Check(source.WireRoutes.Count==0,"net tree: original project is not mutated");
            SelfTestHost.Check(after.WireRoutes.Validate(after.Graph).Count==0,"net tree: authored tree is backed by graph topology");
        }
        private static void RouteNetIsIdempotent()
        {
            var source=Project();
            var after=ProjectPhysicalHarness.RouteNet(source,Signal,WireRoutingMode.SmoothCurve,0xFF000000,.0005);
            SelfTestHost.Check(after.WireRoutes.Count==1,"net tree idempotence: existing edge does not acquire duplicate visual route");
            SelfTestHost.Check(after.WireRoutes.TryGet(CircuitReviewFixture.Route,out var retained)&&retained.ControlPoints.Count==1,"net tree idempotence: existing authored edge and controls retained");
            SelfTestHost.Check(retained.ColorArgb==source.WireRoutes.Routes.Single().ColorArgb,"net tree idempotence: existing route appearance is not silently overwritten");
        }
        private static void RouteNetRefusals()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.RouteNet(source,new NetId("missing"),WireRoutingMode.Polyline,0xFF000000,.0004),"net tree refusal: missing actual net refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.RouteNet(source,CircuitReviewFixture.Empty,WireRoutingMode.Polyline,0xFF000000,.0004),"net tree refusal: empty net cannot acquire fabricated terminal tree");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectPhysicalHarness.RouteNet(source,Signal,(WireRoutingMode)999,0xFF000000,.0004),"net tree refusal: invalid mode rejected even when existing routes already cover selected tree");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectPhysicalHarness.RouteNet(source,Signal,WireRoutingMode.Polyline,0x00123456,.0004),"net tree refusal: invisible colour rejected even for pre-existing edge");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>ProjectPhysicalHarness.RouteNet(source,Signal,WireRoutingMode.Polyline,0xFF000000,double.NaN),"net tree refusal: invalid radius rejected even for pre-existing edge");
            SelfTestHost.Check(source.ToJson()==saved,"net tree refusal: failed tree request changes neither graph nor route inventory");
        }
    }
}
