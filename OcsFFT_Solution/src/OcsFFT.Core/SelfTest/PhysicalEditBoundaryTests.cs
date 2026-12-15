using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalEditBoundaryTests
    {
        public static void Run()
        {
            EncodedOwnersRemainDistinct();
            RemovingOneOwnerPreservesOtherSeats();
            PlacementMapRejectsMutatedNonfiniteValues();
            BoardPlacementRejectsMutatedNonfiniteValues();
            SeatedTerminalRequiresExplicitDetach();
            FreeTerminalReassignmentIsTransactional();
            UnknownTerminalRefusalIsTransactional();
        }
        private static BreadboardContactLocation Hole(int position)
        {
            return new BreadboardContactLocation(new NetId("fixture.strip"),position,BreadboardContactKind.TerminalStrip);
        }
        private static void EncodedOwnersRemainDistinct()
        {
            foreach(string name in new[] {"assembly.R1","assembly.R1.child","$pin$literal","plain"})
            {
                var owner=new ComponentInstanceId(name);
                var map=new BreadboardSeatMap();
                var pin=PinId.Of(owner,"IN+");
                map.Seat(pin,Hole(0));
                SelfTestHost.Check(map.ContainsOwner(owner),"seat identity: encoded owner is discoverable: "+name);
                SelfTestHost.Check(map.Contains(pin),"seat identity: exact terminal remains discoverable: "+name);
                SelfTestHost.Check(map.RemoveComponent(owner)==1,"seat identity: encoded owner removal removes its terminal: "+name);
                SelfTestHost.Check(!map.ContainsOwner(owner)&&map.Count==0,"seat identity: removed owner leaves no ghost contact: "+name);
            }
        }
        private static void RemovingOneOwnerPreservesOtherSeats()
        {
            var parent=new ComponentInstanceId("assembly");
            var child=new ComponentInstanceId("assembly.R1");
            var sibling=new ComponentInstanceId("assembly.R10");
            var map=new BreadboardSeatMap();
            var parentPin=PinId.Of(parent,"R1.A");
            var childPin=PinId.Of(child,"A");
            var siblingPin=PinId.Of(sibling,"A");
            map.Seat(parentPin,Hole(0));
            map.Seat(childPin,Hole(1));
            map.Seat(siblingPin,Hole(2));
            SelfTestHost.Check(map.RemoveComponent(child)==1,"seat ownership: decoded child removal has exact cardinality");
            SelfTestHost.Check(map.Contains(parentPin)&&map.Contains(siblingPin),"seat ownership: dotted pin on parent and sibling are not removed");
            SelfTestHost.Check(!map.Contains(childPin)&&map.Count==2,"seat ownership: only selected child disappears");
            SelfTestHost.Check(map.RemoveComponent(default(ComponentInstanceId))==0,"seat ownership: empty owner cannot clear inventory");
            SelfTestHost.Check(map.RemoveComponent(child)==0,"seat ownership: repeated removal is an explicit empty result");
            SelfTestHost.Check(map.ContainsOwner(parent)&&map.ContainsOwner(sibling),"seat ownership: surviving owners remain discoverable");
        }
        private static Placement Mutated(int field,double value)
        {
            var pose=new Placement(.01,.02,.03,.4);
            switch(field)
            {
                case 0: pose.X=value; break;
                case 1: pose.Y=value; break;
                case 2: pose.Z=value; break;
                case 3: pose.RotationRadians=value; break;
                default: throw new ArgumentOutOfRangeException(nameof(field));
            }
            return pose;
        }
        private static void PlacementMapRejectsMutatedNonfiniteValues()
        {
            var owner=new ComponentInstanceId("retained.part");
            var missing=new ComponentInstanceId("missing.part");
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                for(int field=0;field<4;field++)
                {
                    var map=new PlacementMap();
                    var original=new Placement(.1,.2,.3,.4);
                    map.Set(owner,original);
                    var invalid=Mutated(field,value);
                    SelfTestHost.CheckThrows<ArgumentException>(()=>map.Set(owner,invalid),"pose boundary: mutable nonfinite overwrite refused");
                    SelfTestHost.Check(map.TryGet(owner,out var retained)&&retained.Equals(original),"pose boundary: refused overwrite retains exact original pose");
                    SelfTestHost.CheckThrows<ArgumentException>(()=>map.Set(missing,invalid),"pose boundary: mutable nonfinite insertion refused");
                    SelfTestHost.Check(!map.TryGet(missing,out _),"pose boundary: refused insertion creates no ghost placement");
                }
        }
        private static void BoardPlacementRejectsMutatedNonfiniteValues()
        {
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                for(int field=0;field<4;field++)
                {
                    var original=new Placement(.01,.02,.03,.4);
                    var board=new BreadboardInstance(new BoardId("fixture.board"),"Fixture",BreadboardDefinition.CreateStandard830(),original,null);
                    var invalid=Mutated(field,value);
                    SelfTestHost.CheckThrows<ArgumentException>(()=>board.SetPlacement(invalid),"board pose boundary: invalid setter refused");
                    SelfTestHost.Check(board.Placement.Equals(original),"board pose boundary: setter refusal preserves original transform");
                    SelfTestHost.CheckThrows<ArgumentException>(()=>new BreadboardInstance(new BoardId("invalid.board"),"Fixture",BreadboardDefinition.CreateStandard830(),invalid,null),"board pose boundary: invalid constructor refused");
                }
        }
        private static void SeatedTerminalRequiresExplicitDetach()
        {
            var source=new LabProject();
            var owner=new ComponentInstanceId("fixture.seated");
            var template=PartLibrary.All.First();
            source.Graph.AddComponent(owner,template.Definition,"SEATED");
            source.Graph.SetPins(owner,template.Pins);
            var positions=new System.Collections.Generic.Dictionary<ComponentInstanceId,Placement>();
            bool found=BreadboardInsertion.FindFreePlacement(source.Graph,positions,source.Breadboards,
                source.BreadboardSeats,owner,BreadboardWorkspace.MainBoardId,out var plan);
            if(!found||plan==null) throw new InvalidOperationException("Seated-terminal fixture needs a complete existing insertion plan.");
            var inserted=BreadboardInsertion.Insert(source.Graph,positions,source.Breadboards,
                source.BreadboardSeats,owner,plan.Placement,false,out plan);
            if(!inserted.Ok) throw new InvalidOperationException(inserted.ToString());
            foreach(var pair in positions) source.Placements.Set(pair.Key,pair.Value);
            source=ProjectPhysicalEdits.Copy(source);
            var pin=source.BreadboardSeats.Seats.First().Pin;
            var net=source.Graph.NetOf(pin);
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Disconnect(source,pin),"seated terminal: free disconnect requires explicit detach");
            SelfTestHost.Check(source.ToJson()==saved,"seated terminal: disconnect refusal preserves graph, seats and pose");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Connect(source,pin,new NetId("forbidden.rehome"),true),"seated terminal: free reassignment requires explicit detach");
            SelfTestHost.Check(source.ToJson()==saved,"seated terminal: reassignment refusal does not leak its newly requested net");
            var unchanged=ProjectPhysicalEdits.Connect(source,pin,net);
            SelfTestHost.Check(unchanged.ToJson()==saved,"seated terminal: exact same-net assignment remains an identity operation");
            SelfTestHost.Check(unchanged.BreadboardSeats.Contains(pin),"seated terminal: identity operation retains declared contact");
        }
        private static void FreeTerminalReassignmentIsTransactional()
        {
            var source=PhysicalPersistenceFixture.Project();
            var owner=source.PhysicalParts.Ids.First();
            var pin=PinId.Of(owner,source.PhysicalParts.Require(owner).Pins.First());
            var original=source.Graph.NetOf(pin);
            string saved=source.ToJson();
            var destination=new NetId("edit.destination");
            var changed=ProjectPhysicalEdits.Connect(source,pin,destination,true);
            SelfTestHost.Check(changed.Graph.NetOf(pin)==destination,"free terminal: explicit reassignment changes returned graph");
            SelfTestHost.Check(source.ToJson()==saved&&source.Graph.NetOf(pin)==original,"free terminal: source document remains byte-stable");
            SelfTestHost.Check(source.Graph.Net(destination)==null,"free terminal: created destination is confined to returned document");
            var disconnected=ProjectPhysicalEdits.Disconnect(changed,pin);
            SelfTestHost.Check(disconnected.Graph.NetOf(pin).IsEmpty,"free terminal: disconnect clears returned assignment");
            SelfTestHost.Check(changed.Graph.NetOf(pin)==destination,"free terminal: disconnect does not mutate its input");
            SelfTestHost.Check(LabProject.FromJson(disconnected.ToJson()).Ok,"free terminal: disconnected result remains loadable");
        }
        private static void UnknownTerminalRefusalIsTransactional()
        {
            var source=PhysicalPersistenceFixture.Project();
            var owner=source.PhysicalParts.Ids.First();
            string saved=source.ToJson();
            foreach(var pin in new[] {default(PinId),PinId.Of(owner,"not-a-real-terminal"),PinId.Of(new ComponentInstanceId("missing.owner"),"A")})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Connect(source,pin,new NetId("must.not.exist"),true),"terminal identity: connect refuses unknown exact pin");
                SelfTestHost.Check(source.ToJson()==saved,"terminal identity: rejected connect preserves source including net inventory");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Disconnect(source,pin),"terminal identity: disconnect refuses unknown exact pin");
                SelfTestHost.Check(source.ToJson()==saved,"terminal identity: rejected disconnect preserves source");
            }
        }
    }
}
