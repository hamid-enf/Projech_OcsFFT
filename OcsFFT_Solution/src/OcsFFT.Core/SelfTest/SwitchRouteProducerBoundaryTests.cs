using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchRouteProducerBoundaryTests
    {
        public static void Run()
        {
            ExactPositions();
            MaximumPositions();
            ExcessPositions();
            InfinitePositions();
            OnePassPositions();
            ThrowingPositions();
            NullPositions();
            EmptyPositions();
            DuplicatePositions();
            UnsupportedPositions();
            PositionSorting();
            PositionIsolation();
            ReadOnlyPositions();
            ExactRoutes();
            MaximumRoutes();
            ExcessRoutes();
            InfiniteRoutes();
            OnePassRoutes();
            ThrowingRoutes();
            NullRoutes();
            MissingRoutes();
            DuplicateRoutes();
            RouteIsolation();
            ReadOnlyRoutes();
        }
        private static void ExactPositions()
        {
            var r=Route();
            Check(r.ClosedPositions.Count==1,"one explicit route closure retained");
            Check(r.ClosedAt(0),"declared route closure active");
            Check(!r.ClosedAt(1),"undeclared route position open");
        }
        private static void MaximumPositions()
        {
            var r=Route(positions:Enumerable.Range(0,16));
            Check(r.ClosedPositions.Count==16,"maximum route position inventory accepted");
            Check(r.ClosedAt(0)&&r.ClosedAt(15),"maximum route retains both endpoint positions");
        }
        private static void ExcessPositions()
        {
            var p=new PackageBoundaryFixture.Producer<int>(i=>i,100);
            Reject(()=>Route(positions:p),"17th route closure refused before full materialization");
            Check(p.Reads==17,"route positions stop at first excess");
            Check(p.Disposed,"oversized route positions disposed");
        }
        private static void InfinitePositions()
        {
            var p=new PackageBoundaryFixture.Producer<int>(i=>i%16);
            Reject(()=>Route(positions:p),"infinite route closures bounded");
            Check(p.Reads==17,"infinite closure source stops at budget plus one");
            Check(p.Disposed,"infinite closure source disposed");
        }
        private static void OnePassPositions()
        {
            var p=new PackageBoundaryFixture.Producer<int>(i=>i,2);
            var r=Route(positions:p);
            Check(r.ClosedPositions.SequenceEqual(new[] {0,1}),"one-pass route closures retained");
            Check(p.Reads==2,"one-pass closures exact reads");
            Check(p.Enumerations==1,"closure source not reopened");
            Check(p.Disposed,"successful closure source disposed");
        }
        private static void ThrowingPositions()
        {
            var p=new PackageBoundaryFixture.Producer<int>(i=>i,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Route(positions:p),"closure producer failure refuses partial route");
            Check(p.Reads==2,"closure source stops at authored failure");
            Check(p.Disposed,"failed closure source disposed");
        }
        private static void NullPositions()
        {
            Reject(()=>new SwitchContactRoute("route",0,0,"c","t",null),"null closure source refused");
            Check(Route().ClosedAt(0),"null refusal cannot poison later route");
        }
        private static void EmptyPositions()
        {
            Reject(()=>Route(positions:Array.Empty<int>()),"route requires at least one explicit closure");
            Check(Route().ClosedPositions.Count==1,"empty refusal cannot erase default route");
        }
        private static void DuplicatePositions()
        {
            Reject(()=>Route(positions:new[] {0,0}),"duplicate route closures refused");
            Reject(()=>Route(positions:new[] {0,1,0}),"later duplicate closure refused");
        }
        private static void UnsupportedPositions()
        {
            Reject(()=>Route(positions:new[] {-1}),"negative closure position refused");
            Reject(()=>Route(positions:new[] {16}),"closure position above supported range refused");
        }
        private static void PositionSorting()
        {
            var r=Route(positions:new[] {15,0,7});
            Check(r.ClosedPositions.SequenceEqual(new[] {0,7,15}),"route closures canonical sorted");
            Check(r.ClosedAt(7)&&!r.ClosedAt(8),"sorting cannot change closure membership");
        }
        private static void PositionIsolation()
        {
            var p=new[] {0,1};
            var r=Route(positions:p);
            p[0]=15;
            Check(r.ClosedAt(0),"caller array cannot remove retained closure");
            Check(!r.ClosedAt(15),"caller array cannot add retained closure");
        }
        private static void ReadOnlyPositions()
        {
            var r=Route();
            var p=(IList<int>)r.ClosedPositions;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>p[0]=1,"route closure inventory externally read-only");
            Check(r.ClosedAt(0),"failed closure mutation retains route");
        }
        private static void ExactRoutes()
        {
            var m=Model();
            var next=Rebuild(m);
            Check(next.Routes.Count==2,"selector keeps explicit two throws");
            Check(next.TerminalIds.Count==3,"one common plus two independent terminals retained");
        }
        private static void MaximumRoutes()
        {
            var routes=Enumerable.Range(0,8).SelectMany(p=>Enumerable.Range(0,16).Select(t=>new SwitchContactRoute("p"+p+"t"+t,p,t,"c"+p,"t"+p+"x"+t,new[] {t})));
            var m=new ContactSwitchModel("maximum.selector",ContactSwitchAction.Maintained,ContactTransfer.BreakBeforeMake,8,16,0,routes,Inputs());
            Check(m.Routes.Count==128,"maximum existing route budget accepted");
            Check(m.TerminalIds.Count==136,"maximum explicit common/throw pin inventory retained");
            Check(m.Routes.Last().ClosedAt(15),"last supported route closure retained");
        }
        private static void ExcessRoutes()
        {
            var m=Model();
            var p=new PackageBoundaryFixture.Producer<SwitchContactRoute>(i=>m.Routes[i%2],200);
            Reject(()=>Rebuild(m,routes:p),"129th route refused before complete producer materialization");
            Check(p.Reads==129,"route source stops at first excess");
            Check(p.Disposed,"oversized route source disposed");
        }
        private static void InfiniteRoutes()
        {
            var m=Model();
            var p=new PackageBoundaryFixture.Producer<SwitchContactRoute>(i=>m.Routes[i%2]);
            Reject(()=>Rebuild(m,routes:p),"infinite route source bounded");
            Check(p.Reads==129,"infinite route source stops at budget plus one");
            Check(p.Disposed,"infinite route source disposed");
        }
        private static void OnePassRoutes()
        {
            var m=Model();
            var p=new PackageBoundaryFixture.Producer<SwitchContactRoute>(i=>m.Routes[i],2);
            var next=Rebuild(m,routes:p);
            Check(next.Routes.Count==2,"one-pass route inventory accepted");
            Check(p.Enumerations==1,"route source consumed once");
            Check(p.Reads==2,"route exact reads");
            Check(p.Disposed,"successful route source disposed");
        }
        private static void ThrowingRoutes()
        {
            var m=Model();
            var p=new PackageBoundaryFixture.Producer<SwitchContactRoute>(i=>m.Routes[i],2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Rebuild(m,routes:p),"route source failure cannot adopt partial model");
            Check(p.Disposed,"failed route source disposed");
            Check(m.Routes.Count==2,"failed route source cannot edit original");
        }
        private static void NullRoutes()
        {
            var m=Model();
            Reject(()=>new ContactSwitchModel(m.Id,m.Action,m.Transfer,1,2,0,null,Inputs(m)),"null route producer refused");
            Reject(()=>Rebuild(m,routes:new SwitchContactRoute[] {null}),"null route row refused");
        }
        private static void MissingRoutes()
        {
            var m=Model();
            Reject(()=>Rebuild(m,routes:Array.Empty<SwitchContactRoute>()),"empty route inventory refused");
            Check(m.Routes.Count==2,"missing route refusal leaves original topology");
        }
        private static void DuplicateRoutes()
        {
            var m=Model();
            Reject(()=>Rebuild(m,routes:new[] {m.Routes[0],m.Routes[0]}),"duplicate route identity refused");
            Check(m.TerminalIds.Distinct().Count()==3,"duplicate refusal cannot merge original pins");
        }
        private static void RouteIsolation()
        {
            var m=Model();
            var rows=m.Routes.ToArray();
            var next=Rebuild(m,routes:rows);
            rows[0]=null;
            Check(next.Routes[0]!=null,"caller route array cannot null retained route");
            Check(next.Routes.Count==2,"caller route array cannot resize retained topology");
        }
        private static void ReadOnlyRoutes()
        {
            var m=Model();
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<SwitchContactRoute>)m.Routes).Clear(),"route inventory externally read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<string>)m.TerminalIds).Clear(),"terminal inventory externally read-only");
            Check(m.TerminalIds.Count==3,"failed topology mutation preserves terminals");
        }
    }
}
