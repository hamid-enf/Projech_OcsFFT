using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalAtomicEditTests
    {
        private static readonly ComponentInstanceId A=CircuitReviewFixture.First;
        private static readonly ComponentInstanceId B=CircuitReviewFixture.Second;
        public static void Run()
        {
            CopyProducesIndependentDocument();
            CopyRejectsNull();
            CopyRejectsInconsistentPhysicalInventory();
            AddDoesNotMutateSource();
            AddCollisionIsAtomic();
            AddInvalidPoseIsAtomic();
            AddMissingConstructionIsAtomic();
            ReplaceDoesNotMutateSource();
            ReplaceMissingOwnerIsAtomic();
            ReplaceIncompatiblePinsIsAtomic();
            MoveDoesNotMutateSource();
            MoveInvalidPoseIsAtomic();
            MoveMissingOwnerIsAtomic();
            RemoveDoesNotMutateSource();
            RemoveMissingOwnerIsAtomic();
            ConnectCreatesOnlyRequestedNet();
            ConnectUnknownNetNeedsConsent();
            ConnectCannotSilentlyGroundExistingNet();
            DisconnectTwiceIsRefused();
            EditHistoryWrapsCompoundOperation();
        }
        private static LabProject Project() => CircuitReviewFixture.Create(route:true);
        private static void CopyProducesIndependentDocument()
        {
            var source=Project();
            string saved=source.ToJson();
            var copy=ProjectPhysicalEdits.Copy(source);
            SelfTestHost.Check(copy.ToJson()==saved,"physical copy: exact persisted document reproduced");
            SelfTestHost.Check(!ReferenceEquals(copy,source)&&!ReferenceEquals(copy.Graph,source.Graph),"physical copy: graph and root are independent instances");
            copy.Title="copy only";
            copy.Graph.AddNet(new NetId("copy.only"),false);
            copy.WireRoutes.Remove(CircuitReviewFixture.Route);
            SelfTestHost.Check(source.ToJson()==saved,"physical copy: later copy edits cannot alter source title, nets or routes");
            SelfTestHost.Check(source.Graph.Net(new NetId("copy.only"))==null,"physical copy: graph creation is isolated");
        }
        private static void CopyRejectsNull()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalEdits.Copy(null),"physical copy: null authoritative document refused");
        }
        private static void CopyRejectsInconsistentPhysicalInventory()
        {
            var source=Project();
            source.PhysicalParts.Remove(A);
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Copy(source),"physical copy: graph definition cannot survive without actual retained law record");
            SelfTestHost.Check(source.Graph.Component(A)!=null&&!source.PhysicalParts.TryGet(A,out _),"physical copy: refusal reports malformed source without silently repairing it");
        }
        private static void AddDoesNotMutateSource()
        {
            var source=Project();
            string saved=source.ToJson();
            var id=new ComponentInstanceId("new.owner");
            var part=CircuitReviewFixture.Part();
            var pose=new Placement(.25,.1,.04,.5);
            var after=ProjectPhysicalEdits.Add(source,id,part,pose,"R3");
            SelfTestHost.Check(after.Graph.Component(id).Reference=="R3","physical add: explicit reference retained");
            SelfTestHost.Check(after.PhysicalParts.Require(id).Definition==part.Definition,"physical add: actual law is retained under explicit graph identity");
            SelfTestHost.Check(after.Placements.TryGet(id,out var placed)&&placed.Equals(pose),"physical add: actual explicit pose retained");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(id,"P")).IsEmpty,"physical add: no hidden terminal wiring");
            SelfTestHost.Check(source.ToJson()==saved,"physical add: source graph, metadata and routes unchanged");
        }
        private static void AddCollisionIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Add(source,A,CircuitReviewFixture.Part(),new Placement(0,0,0,0),"collision"),"physical add collision: existing graph owner refused");
            SelfTestHost.Check(source.ToJson()==saved,"physical add collision: original owner, reference and route retained exactly");
        }
        private static void AddInvalidPoseIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            var invalid=new Placement(0,0,0,0);
            invalid.Z=double.NaN;
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Add(source,new ComponentInstanceId("invalid.owner"),CircuitReviewFixture.Part(),invalid,"R3"),"physical add pose: mutable nonfinite placement cannot bypass storage boundary");
            SelfTestHost.Check(source.ToJson()==saved,"physical add pose: failure after tentative graph insertion leaks no partial component");
            SelfTestHost.Check(source.Graph.Component(new ComponentInstanceId("invalid.owner"))==null,"physical add pose: attempted owner remains absent");
        }
        private static void AddMissingConstructionIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalEdits.Add(source,new ComponentInstanceId("new.owner"),null,new Placement(0,0,0,0),"R3"),"physical add construction: null law refused");
            SelfTestHost.Check(source.ToJson()==saved,"physical add construction: refusal preserves complete source");
        }
        private static void ReplaceDoesNotMutateSource()
        {
            var source=Project();
            string saved=source.ToJson();
            var replacement=source.PhysicalParts.Require(A).WithConstruction(source.PhysicalParts.Require(A).Construction());
            var after=ProjectPhysicalEdits.Replace(source,A,replacement);
            SelfTestHost.Check(after.Graph.Component(A).Id==A&&after.Graph.Component(A).Reference==source.Graph.Component(A).Reference,"physical replace: actual owner and human reference preserved");
            SelfTestHost.Check(after.PhysicalParts.Require(A).CatalogId==replacement.CatalogId,"physical replace: replacement model adopted under existing owner");
            SelfTestHost.Check(source.ToJson()==saved,"physical replace: source construction and routes untouched");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(A,"P"))==source.Graph.NetOf(PinId.Of(A,"P")),"physical replace: terminal topology preserved independently of model record");
        }
        private static void ReplaceMissingOwnerIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Replace(source,new ComponentInstanceId("missing"),CircuitReviewFixture.Part()),"physical replace owner: missing retained owner refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalEdits.Replace(source,A,null),"physical replace owner: null replacement refused");
            SelfTestHost.Check(source.ToJson()==saved,"physical replace owner: refused replacement creates no owner or model");
        }
        private static void ReplaceIncompatiblePinsIsAtomic()
        {
            var source=Project();
            var analog=PhysicalPersistenceFixture.Project();
            var replacement=analog.PhysicalParts.Require(analog.PhysicalParts.Ids.Single(id=>analog.PhysicalParts.Require(id).Construction().Analog?.Potentiometer!=null));
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Replace(source,A,replacement),"physical replace pins: different external inventory cannot reuse old graph pins");
            SelfTestHost.Check(source.ToJson()==saved,"physical replace pins: refused model-family substitution preserves real graph and package");
        }
        private static void MoveDoesNotMutateSource()
        {
            var source=Project();
            string saved=source.ToJson();
            var pose=new Placement(.2,.1,.04,.3);
            var after=ProjectPhysicalEdits.Move(source,A,pose);
            SelfTestHost.Check(after.Placements.TryGet(A,out var retained)&&retained.Equals(pose),"physical move: explicit finite pose adopted");
            SelfTestHost.Check(after.PhysicalParts.Require(A).CatalogId==source.PhysicalParts.Require(A).CatalogId,"physical move: retained constitutive model identity unchanged");
            SelfTestHost.Check(source.ToJson()==saved,"physical move: source pose and authored controls remain exact");
        }
        private static void MoveInvalidPoseIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            foreach(double invalid in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                var pose=new Placement(0,0,0,0);
                pose.RotationRadians=invalid;
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Move(source,A,pose),"physical move pose: nonfinite mutable rotation refused");
                SelfTestHost.Check(source.ToJson()==saved,"physical move pose: refused angle cannot clear routes or alter source");
            }
        }
        private static void MoveMissingOwnerIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Move(source,new ComponentInstanceId("missing"),new Placement(0,0,0,0)),"physical move owner: missing retained component refused");
            SelfTestHost.Check(source.ToJson()==saved,"physical move owner: refusal creates no ghost placement");
        }
        private static void RemoveDoesNotMutateSource()
        {
            var source=Project();
            string saved=source.ToJson();
            var after=ProjectPhysicalEdits.Remove(source,A);
            SelfTestHost.Check(after.Graph.Component(A)==null&&!after.PhysicalParts.TryGet(A,out _),"physical removal: graph owner and retained record removed together");
            SelfTestHost.Check(!after.Placements.TryGet(A,out _),"physical removal: no stale visual body placement");
            SelfTestHost.Check(after.Graph.Component(B)!=null,"physical removal: unrelated peer retained");
            SelfTestHost.Check(source.ToJson()==saved,"physical removal: source retains original component and routes");
        }
        private static void RemoveMissingOwnerIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Remove(source,new ComponentInstanceId("missing")),"physical removal owner: missing retained owner refused instead of reporting false success");
            SelfTestHost.Check(source.ToJson()==saved,"physical removal owner: refusal cannot prune unrelated empty nets");
        }
        private static void ConnectCreatesOnlyRequestedNet()
        {
            var source=Project();
            var pin=PinId.Of(B,"N");
            var created=new NetId("explicit.created");
            int nets=source.Graph.Nets.Count;
            var after=ProjectPhysicalEdits.Connect(source,pin,created,true);
            SelfTestHost.Check(after.Graph.Nets.Count==nets+1&&after.Graph.NetOf(pin)==created,"physical connect: explicit creation introduces exactly requested net and assignment");
            SelfTestHost.Check(!after.Graph.Net(created).IsGround,"physical connect: ordinary created net is not implicit reference");
            SelfTestHost.Check(source.Graph.Net(created)==null&&source.Graph.NetOf(pin).IsEmpty,"physical connect: source remains unconnected and has no created destination");
        }
        private static void ConnectUnknownNetNeedsConsent()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Connect(source,PinId.Of(B,"N"),new NetId("missing")),"physical connect consent: missing destination requires explicit creation");
            SelfTestHost.Check(source.ToJson()==saved,"physical connect consent: refusal cannot leak a new net");
        }
        private static void ConnectCannotSilentlyGroundExistingNet()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Connect(source,PinId.Of(B,"N"),CircuitReviewFixture.Signal,false,true),"physical connect datum: existing nonreference net cannot be grounded through wiring side effect");
            SelfTestHost.Check(source.ToJson()==saved,"physical connect datum: refusal preserves existing ground flags and disconnected pin");
        }
        private static void DisconnectTwiceIsRefused()
        {
            var source=Project();
            var pin=PinId.Of(A,"P");
            var disconnected=ProjectPhysicalEdits.Disconnect(source,pin);
            string saved=disconnected.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalEdits.Disconnect(disconnected,pin),"physical disconnect: already disconnected exact terminal is not falsely reported as changed");
            SelfTestHost.Check(disconnected.ToJson()==saved,"physical disconnect: repeated refusal preserves disconnected document");
        }
        private static void EditHistoryWrapsCompoundOperation()
        {
            var source=Project();
            string saved=source.ToJson();
            var session=new ProjectPhysicalEditSession(source);
            session.Apply("move and rewire",p=> {
                var moved=ProjectPhysicalEdits.Move(p,A,new Placement(.2,.1,.04,.3));
                return ProjectPhysicalEdits.Connect(moved,PinId.Of(B,"N"),CircuitReviewFixture.Return);
            });
            SelfTestHost.Check(session.Revision==1&&session.UndoLabel=="move and rewire","physical compound history: multiple actual edits adopt as one named receipt");
            string adopted=session.Snapshot().ToJson();
            SelfTestHost.Check(session.Undo().ToJson()==saved,"physical compound history: undo restores pose, topology and routes together");
            SelfTestHost.Check(session.Redo().ToJson()==adopted,"physical compound history: redo restores entire compound result");
            SelfTestHost.Check(source.ToJson()==saved,"physical compound history: staged compound operation never mutates caller source");
        }
    }
}
