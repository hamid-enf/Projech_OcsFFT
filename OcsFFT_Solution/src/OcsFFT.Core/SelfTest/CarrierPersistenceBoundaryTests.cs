using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CarrierPersistenceBoundaryTests
    {
        public static void Run()
        {
            BareRecord();
            AdaptedRecord();
            CompleteMap();
            PackageBytes();
            RepeatedWrite();
            RepeatedRead();
            CustomPitch();
            CustomGap();
            OriginalPose();
            OriginalNets();
            Settings();
            MissingMap();
            WrongMap();
            ReversedMap();
            DuplicateMap();
            InvalidPitch();
            InvalidGap();
            NoCompetingPlacement();
            RemovedCarrier();
            SourceUnchanged();
        }
        private static string Write(ProjectPhysicalPart part)
        {
            var parts=new ProjectPhysicalPartMap();
            parts.Set(Owner,part);
            return ProjectPhysicalJson.Write(parts,new ProjectPhysicalSettings());
        }
        private static ProjectPhysicalPart Read(string text)
        {
            return ProjectPhysicalJson.Read(text).parts.Require(Owner);
        }
        private static JsonObject Row(JsonObject root)
        {
            return root["Parts"][0].AsObject();
        }
        private static void BareRecord()
        {
            string text=Write(Part());
            Check(!text.Contains("\"Carrier\""),"legacy bare device output omits optional carrier extension");
            Check(Read(text).Carrier==null,"bare roundtrip cannot infer a carrier");
        }
        private static void AdaptedRecord()
        {
            var part=Adapted();
            var next=Read(Write(part));
            Check(next.Carrier!=null,"separate carrier survives independent physical persistence");
            Check(next.Carrier.Pitch==part.Carrier.Pitch,"header pitch roundtrips exactly");
            Check(next.Carrier.RowSpacing==part.Carrier.RowSpacing,"header row gap roundtrips exactly");
        }
        private static void CompleteMap()
        {
            var bare=Part();
            var next=Read(Write(bare.WithCarrier()));
            CheckPins(bare,next);
            Check(next.Carrier.Terminals.Select(t=>t.Number).SequenceEqual(Enumerable.Range(1,bare.Pins.Count)),"roundtrip does not reorder DIP numbering");
        }
        private static void PackageBytes()
        {
            var bare=Part();
            var next=Read(Write(bare.WithCarrier()));
            CheckOriginalPackage(bare,next);
            Check(Bytes(next)==Bytes(next.WithoutCarrier()),"carrier data not embedded by altering original package record");
        }
        private static void RepeatedWrite()
        {
            var p=Adapted();
            Check(Write(p)==Write(p),"carrier physical record deterministic across writes");
            Check(Write(Read(Write(p)))==Write(p),"carrier canonical wire record stable after reconstruction");
        }
        private static void RepeatedRead()
        {
            string text=Write(Adapted());
            var first=Read(text);
            var second=Read(text);
            Check(!ReferenceEquals(first,second),"independent imports own device objects");
            Check(!ReferenceEquals(first.Carrier,second.Carrier),"independent imports own carrier geometry");
            Check(first.Carrier.PinMap()==second.Carrier.PinMap(),"independent imports reconstruct same explicit map");
        }
        private static void CustomPitch()
        {
            var p=Part().WithCarrier(.002,.008);
            var next=Read(Write(p));
            Check(next.Carrier.Pitch==.002,"custom pitch not replaced by 2.54 mm on import");
            Check(next.LocalEndpoint(next.Pins[0]).X==p.LocalEndpoint(p.Pins[0]).X,"custom-pitch endpoint exact after import");
        }
        private static void CustomGap()
        {
            var p=Part().WithCarrier(.002,.012);
            var next=Read(Write(p));
            Check(next.Carrier.RowSpacing==.012,"wide carrier gap retained independently of pitch");
            Check(next.Carrier.Width==p.Carrier.Width,"wide carrier outline reconstructed deterministically");
        }
        private static void OriginalPose()
        {
            var source=Project(Adapted());
            var copy=ProjectPhysicalEdits.Copy(source);
            Check(copy.Placements.TryGet(Owner,out var actual),"project copy retains assembly placement");
            Check(source.Placements.TryGet(Owner,out var expected),"source pose present");
            Check(actual.Equals(expected),"carrier reconstruction cannot inject competing world pose");
        }
        private static void OriginalNets()
        {
            var source=Project(Adapted());
            var pin=PinId.Of(Owner,source.PhysicalParts.Require(Owner).Pins[0]);
            var net=new NetId("carrier.signal");
            source.Graph.AddNet(net,false);
            source.Graph.Connect(pin,net);
            var copy=ProjectPhysicalEdits.Copy(source);
            Check(copy.Graph.NetOf(pin)==net,"main graph net authoritative through carrier roundtrip");
            Check(copy.PhysicalParts.Require(Owner).Carrier.Terminal(pin.PinName).Pin==pin.PinName,"logical terminal remains exact mapped device pin");
        }
        private static void Settings()
        {
            var parts=new ProjectPhysicalPartMap();
            parts.Set(Owner,Adapted());
            var settings=new ProjectPhysicalSettings(.0001,.01);
            var next=ProjectPhysicalJson.Read(ProjectPhysicalJson.Write(parts,settings));
            Check(next.settings.Step==settings.Step,"carrier cannot change solver step");
            Check(next.settings.Duration==settings.Duration,"carrier cannot change requested run duration");
        }
        private static void MissingMap()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            Row(root)["Carrier"].AsObject().Remove("Pins");
            Reject(()=>Read(root.ToJsonString()),"carrier requires complete explicit pin map");
        }
        private static void WrongMap()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            Row(root)["Carrier"]["Pins"][0]="invented";
            Reject(()=>Read(root.ToJsonString()),"carrier map cannot name foreign device terminal");
        }
        private static void ReversedMap()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            var pins=Row(root)["Carrier"]["Pins"].AsArray();
            string first=pins[0].GetValue<string>();
            pins[0]=pins[1].GetValue<string>();
            pins[1]=first;
            Reject(()=>Read(root.ToJsonString()),"permuted map cannot silently exchange two device pins");
        }
        private static void DuplicateMap()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            var pins=Row(root)["Carrier"]["Pins"].AsArray();
            pins[1]=pins[0].GetValue<string>();
            Reject(()=>Read(root.ToJsonString()),"duplicate carrier pin cannot hide missing terminal");
        }
        private static void InvalidPitch()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            Row(root)["Carrier"]["Pitch"]=0.0;
            Reject(()=>Read(root.ToJsonString()),"persisted zero pitch cannot produce stacked headers");
        }
        private static void InvalidGap()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            Row(root)["Carrier"]["RowSpacing"]=.01;
            Reject(()=>Read(root.ToJsonString()),"off-lattice persisted carrier cannot silently snap different pin centres");
        }
        private static void NoCompetingPlacement()
        {
            var root=JsonNode.Parse(Write(Adapted())).AsObject();
            Row(root)["Carrier"]["WorldX"]=.1;
            Reject(()=>Read(root.ToJsonString()),"carrier refuses hidden world placement authority");
        }
        private static void RemovedCarrier()
        {
            var p=Adapted().WithoutCarrier();
            Check(Read(Write(p)).Carrier==null,"explicit carrier removal persists as bare package");
            Check(!Write(p).Contains("\"Carrier\""),"removed carrier leaves no stale mapping record");
        }
        private static void SourceUnchanged()
        {
            var p=Adapted();
            string before=Write(p);
            Read(before);
            Check(Write(p)==before,"loading another carrier record cannot mutate source object");
        }
    }
}
