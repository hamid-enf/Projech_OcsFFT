using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CarrierEditBoundaryTests
    {
        public static void Run()
        {
            AttachCopy();
            RemoveCopy();
            NullAttach();
            NullRemove();
            UnknownAttach();
            UnknownRemove();
            BareRemove();
            InvalidAttach();
            AttachGraph();
            AttachPose();
            AttachSettings();
            AttachTwice();
            RemoveRestores();
            FreeMove();
            FreeRotate();
            HeaderWorldEndpoints();
            ImmutableMap();
            BenchDrop();
            UnknownBoard();
            NoCarrierOption();
        }
        private static void AttachCopy()
        {
            var source=Project();
            string before=source.ToJson();
            var next=PhysicalCarrierPlacement.Attach(source,Owner);
            CheckNoSourceMutation(source,before,"carrier attachment");
            Check(!ReferenceEquals(source,next),"carrier attach returns independent document");
            Check(next.PhysicalParts.Require(Owner).Carrier!=null,"carrier attachment adopts separate mechanical record");
        }
        private static void RemoveCopy()
        {
            var source=Project(Adapted());
            string before=source.ToJson();
            var next=PhysicalCarrierPlacement.Remove(source,Owner);
            CheckNoSourceMutation(source,before,"carrier removal");
            Check(next.PhysicalParts.Require(Owner).Carrier==null,"carrier removal adopts original device endpoints");
            Check(!ReferenceEquals(source,next),"carrier removal transactional document independent");
        }
        private static void NullAttach()
        {
            Reject(()=>PhysicalCarrierPlacement.Attach(null,Owner),"null source cannot receive carrier");
        }
        private static void NullRemove()
        {
            Reject(()=>PhysicalCarrierPlacement.Remove(null,Owner),"null source cannot remove carrier");
        }
        private static void UnknownAttach()
        {
            var source=Project();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Attach(source,Other),"unknown component cannot receive carrier");
            CheckNoSourceMutation(source,before,"failed carrier attachment");
        }
        private static void UnknownRemove()
        {
            var source=Project(Adapted());
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Remove(source,Other),"unknown component cannot remove another owner's carrier");
            CheckNoSourceMutation(source,before,"failed carrier removal");
        }
        private static void BareRemove()
        {
            var source=Project();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Remove(source,Owner),"bare device removal reports absent carrier");
            CheckNoSourceMutation(source,before,"removing absent carrier");
        }
        private static void InvalidAttach()
        {
            var source=Project();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Attach(source,Owner,0,.01),"failed dimensions cannot partially replace part");
            CheckNoSourceMutation(source,before,"invalid carrier dimensions");
        }
        private static void AttachGraph()
        {
            var source=Project();
            var pin=PinId.Of(Owner,source.PhysicalParts.Require(Owner).Pins[0]);
            var net=new NetId("carrier.keep.net");
            source.Graph.AddNet(net,false);
            source.Graph.Connect(pin,net);
            var next=PhysicalCarrierPlacement.Attach(source,Owner);
            Check(next.Graph.NetOf(pin)==net,"carrier attachment preserves existing logical connection");
            Check(next.Graph.Component(Owner).Definition==source.Graph.Component(Owner).Definition,"carrier attachment not a device substitution");
            Check(next.Graph.Component(Owner).Pins.Count==source.Graph.Component(Owner).Pins.Count,"carrier adds no phantom graph pins");
        }
        private static void AttachPose()
        {
            var source=Project();
            var next=PhysicalCarrierPlacement.Attach(source,Owner);
            Check(source.Placements.TryGet(Owner,out var oldPose),"source has real pose");
            Check(next.Placements.TryGet(Owner,out var newPose),"carrier retains real pose");
            Check(oldPose.Equals(newPose),"attaching carrier cannot silently relocate assembly");
        }
        private static void AttachSettings()
        {
            var source=Project();
            var next=PhysicalCarrierPlacement.Attach(source,Owner);
            Check(source.PhysicalSettings.Step==next.PhysicalSettings.Step,"carrier edit cannot change numerical step");
            Check(source.PhysicalSettings.Duration==next.PhysicalSettings.Duration,"carrier edit cannot change physical duration");
            Check(source.PhysicalSettings.UseNominalInfrastructure==next.PhysicalSettings.UseNominalInfrastructure,"carrier cannot opt into nominal infrastructure");
        }
        private static void AttachTwice()
        {
            var first=PhysicalCarrierPlacement.Attach(Project(),Owner);
            string before=first.ToJson();
            var next=PhysicalCarrierPlacement.Attach(first,Owner,.002,.012);
            CheckNoSourceMutation(first,before,"carrier replacement");
            Check(next.PhysicalParts.Require(Owner).Carrier.Pitch==.002,"explicit carrier replacement retains requested pitch");
            CheckOriginalPackage(first.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
        }
        private static void RemoveRestores()
        {
            var source=Project();
            var next=PhysicalCarrierPlacement.Remove(PhysicalCarrierPlacement.Attach(source,Owner),Owner);
            Check(Bytes(source.PhysicalParts.Require(Owner))==Bytes(next.PhysicalParts.Require(Owner)),"attach/remove restores exact construction bytes");
            Check(source.PhysicalParts.Require(Owner).Pins.SequenceEqual(next.PhysicalParts.Require(Owner).Pins),"attach/remove retains ordered pin identity");
        }
        private static void FreeMove()
        {
            var source=Project(Adapted());
            string before=source.ToJson();
            var pose=new Placement(.21,.13,.04,0);
            var next=ProjectPhysicalEdits.Move(source,Owner,pose);
            CheckNoSourceMutation(source,before,"free carrier movement");
            Check(next.Placements.TryGet(Owner,out var actual)&&actual.Equals(pose),"free movement retains requested world pose");
            Check(next.PhysicalParts.Require(Owner).Carrier.PinMap()==source.PhysicalParts.Require(Owner).Carrier.PinMap(),"free movement cannot rewrite local device-to-header map");
        }
        private static void FreeRotate()
        {
            var source=Project(Adapted());
            var pose=new Placement(.2,.1,.03,Math.PI*.5);
            var next=ProjectPhysicalEdits.Move(source,Owner,pose);
            Check(next.Placements.TryGet(Owner,out var actual)&&actual.RotationRadians==Math.PI*.5,"carrier rotates rigidly with device");
            Check(Bytes(next.PhysicalParts.Require(Owner))==Bytes(source.PhysicalParts.Require(Owner)),"rotation not retained by rewriting original package");
        }
        private static void HeaderWorldEndpoints()
        {
            var source=Project(Adapted());
            var part=source.PhysicalParts.Require(Owner);
            source=ProjectPhysicalEdits.Move(source,Owner,new Placement(.21,.13,.04,Math.PI*.5));
            foreach(var terminal in part.Carrier.Terminals)
            {
                var end=ProjectPhysicalHarness.Endpoint(source,PinId.Of(Owner,terminal.Pin));
                Near(end.X,.21-terminal.HeaderEnd.Y,"routing endpoint uses rotated header x, not original package lead x");
                Near(end.Y,.13+terminal.HeaderEnd.X,"routing endpoint uses rotated header y, not original package lead y");
                Near(end.Z,.04+terminal.HeaderEnd.Z,"routing endpoint uses carrier insertion plane");
            }
        }
        private static void ImmutableMap()
        {
            var source=Project(Adapted());
            var copy=ProjectPhysicalEdits.Copy(source);
            string before=source.ToJson();
            PhysicalCarrierPlacement.Remove(copy,Owner);
            CheckNoSourceMutation(source,before,"editing independent copied carrier");
            Check(source.PhysicalParts.Require(Owner).Carrier!=null,"another document's edit cannot strip source carrier");
        }
        private static void BenchDrop()
        {
            var source=Project(Adapted());
            string before=source.ToJson();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),Board(source).Id);
            CheckNoSourceMutation(source,before,"off-board drop");
            Check(!result.Seated,"outside-board drop does not teleport assembly to distant holes");
            Check(result.UsesCarrier,"bench drop retains already attached carrier");
            Check(result.Project.Placements.TryGet(Owner,out var pose)&&pose.X==.3&&pose.Y==.2,"bench drop keeps proposed position");
        }
        private static void UnknownBoard()
        {
            var source=Project();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.TrySeat(source,Owner,new BoardId("missing.board")),"mounting needs existing actual board");
            CheckNoSourceMutation(source,before,"missing board refusal");
        }
        private static void NoCarrierOption()
        {
            var source=Project();
            string before=source.ToJson();
            var result=PhysicalCarrierPlacement.TrySeat(source,Owner,Board(source).Id,false);
            CheckNoSourceMutation(source,before,"direct-only insertion planning");
            Check(!result.UsesCarrier,"explicit direct-only insertion never adopts an adapter");
            Check(result.Project.PhysicalParts.Require(Owner).Carrier==null,"direct-only mount preserves original fixed pin pattern");
        }
    }
}
