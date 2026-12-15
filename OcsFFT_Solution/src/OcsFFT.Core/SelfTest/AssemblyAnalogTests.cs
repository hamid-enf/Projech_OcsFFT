using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class AssemblyAnalogTests
    {
        public static void Run()
        {
            RetainedRecords();
            VariantInventory();
            ImmutableEdits();
            ExplicitTimeline();
            PassiveEnergyReceipts();
            if(!CircuitLabScope.AnalogOnly) DigitalFrames();
            else SelfTestHost.Operation("[DEFERRED] SPI frames — " + CircuitLabScope.DeferredReason);
            RejectionBoundaries();
        }
        private static void RetainedRecords()
        {
            foreach(var family in Enum.GetValues<AssemblyAnalogFamily>())
            {
                if(CircuitLabScope.AnalogOnly && (family==AssemblyAnalogFamily.DigitalPotentiometer
                    || family==AssemblyAnalogFamily.DifferentialTransceiver || family==AssemblyAnalogFamily.WeightedResistorDac)) continue;
                var graph=AssemblyAnalogRecipes.Create(family);
                new AssemblyUnknownLayout(graph);
                string text=PhysicalAssemblyJson.Write(graph);
                var read=PhysicalAssemblyJson.Read(text);
                SelfTestHost.Check(PhysicalAssemblyJson.Write(read)==text,"analog shared graph JSON deterministically retains laws/packages/pins/boundaries");
                var part=read.Components.First(p=>p.Analog?.Family==family);
                SelfTestHost.Check(part.Analog.Family==family,"analog family never silently substitutes a primitive or another macro");
                SelfTestHost.Check(AssemblyAnalogEvidence.Rows(part).Count>part.PinIds.Count,"independent package/electrical evidence is populated");
                string model=AssemblyAnalogJson.Write(part.Analog);
                using var record=System.Text.Json.JsonDocument.Parse(model);
                string version="\"Version\": "+record.RootElement.GetProperty("Version").GetInt32();
                Reject(()=>AssemblyAnalogJson.Read(model.Replace(version,"\"Version\": 999")));
                Reject(()=>AssemblyAnalogJson.Read(model.Replace(version,version+", "+version)));
            }
        }
        private static void VariantInventory()
        {
            var all=AssemblyAnalogVariantLibrary.All;
            SelfTestHost.Check(all.Select(v=>v.Id).Distinct().Count()==all.Count,"physical variants have unique stable searchable identities");
            foreach(var variant in all)
            {
                var part=variant.Create();
                if(!CircuitLabScope.Includes(part)) continue;
                string json=AssemblyAnalogJson.Write(part);
                SelfTestHost.Check(AssemblyAnalogJson.Write(AssemblyAnalogJson.Read(json))==json,"every physical variant roundtrips actual construction rather than catalog metadata");
                SelfTestHost.Check(ReferenceEquals(AssemblyAnalogVariantLibrary.Find(variant.Id),variant),"stable variant lookup returns registered descriptor");
                if(part.Switch!=null) new AssemblyUnknownLayout(AssemblyAnalogVariantLibrary.SwitchGraph(variant));
                if(part.Transformer!=null) new AssemblyUnknownLayout(AssemblyAnalogVariantLibrary.TransformerGraph(variant));
            }
            SelfTestHost.Check(AssemblyAnalogVariantLibrary.Search("slide").Any(),"slider actuator is searchable independently of digital IC");
        }
        private static void ImmutableEdits()
        {
            var graph=AssemblyAnalogRecipes.Potentiometer();
            var prior=graph.Components.Single(p=>p.Id=="pot");
            var edited=AssemblyAnalogEdits.SetPotPosition(graph,"pot",.75);
            var after=edited.Components.Single(p=>p.Id=="pot");
            SelfTestHost.Check(prior.Analog.Potentiometer.Position!=after.Analog.Potentiometer.Position,"manual shaft edit creates independent electrical state");
            SelfTestHost.Check(prior.Terminals.SequenceEqual(after.Terminals),"changing shaft position never silently changes external wiring");
            SelfTestHost.Check(ReferenceEquals(prior.Analog.Package,after.Analog.Package),"manual position does not alter fixed package dimensions");
            var moved=PhysicalAssemblyEdits.Move(edited,"pot",new AssemblyPose(.1,.1,0,90));
            SelfTestHost.Check(ReferenceEquals(moved.Components.Single(p=>p.Id=="pot").Analog,after.Analog),"generic pose edit preserves actual analog construction");
            var transformer=AssemblyAnalogRecipes.Transformer();
            var reversed=AssemblyAnalogEdits.ReverseWinding(transformer,"transformer",1);
            var p=transformer.Components.Single(p=>p.Id=="transformer");
            var q=reversed.Components.Single(p=>p.Id=="transformer");
            SelfTestHost.Check(p.Node("W2D")==q.Node("W2E")&&p.Node("W2E")==q.Node("W2D"),"winding reversal is an actual terminal connection swap");
            SelfTestHost.Check(ReferenceEquals(p.Analog,q.Analog),"connection-dependent transformer operation does not retune turns or core");
        }
        private static void ExplicitTimeline()
        {
            var source=new Provenance(SourceKind.UserDefined,"Synthetic deterministic timeline regression");
            var t=new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.001,5),new AssemblyDriveEdge(.002,0)},source);
            SelfTestHost.Check(t.At(0)==0&&t.At(.001)==5&&t.At(.002)==0,"source timeline has explicit right-sided edges");
            Reject(()=>new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.002,0),new AssemblyDriveEdge(.001,5)},source));
            var graph=AssemblyAnalogEdits.SetDrive(AssemblyAnalogRecipes.Potentiometer(),"source",new AssemblyDrive(t),false);
            string text=PhysicalAssemblyJson.Write(graph);
            var legacyBase=PhysicalAssemblyJson.Write(PhysicalAssemblyRecipes.SupplyConnectorRegulatorHall());
            string legacy=legacyBase.Replace("\"version\": 2","\"version\": 1").Replace("explicit-physical-node-state-assembly-v2","explicit-physical-node-state-assembly-v1");
            SelfTestHost.Check(PhysicalAssemblyJson.Read(legacy).Components.Count>0,"original version-one assembly records remain importable");
            string falseLegacy=text.Replace("\"version\": 2","\"version\": 1").Replace("explicit-physical-node-state-assembly-v2","explicit-physical-node-state-assembly-v1");
            Reject(()=>PhysicalAssemblyJson.Read(falseLegacy));
            var read=PhysicalAssemblyJson.Read(text);
            SelfTestHost.Check(read.Components.Single(p=>p.Id=="source").Drive.At(.0015)==5,"source edge program survives complete graph persistence");
        }
        private static void PassiveEnergyReceipts()
        {
            foreach(var graph in new[] {AssemblyAnalogRecipes.Potentiometer(),AssemblyAnalogRecipes.Transformer(),AssemblyAnalogRecipes.Lamp()})
            {
                var run=PhysicalAssemblyRun.Solve(graph);
                SelfTestHost.Check(run.IsComplete,"passive energy evidence requires a complete analog trajectory");
                SelfTestHost.Check(run.Samples.Count>=2,"passive energy evidence requires at least one accepted interval");
                var receipts=AssemblyAnalogReceipts.Reconstruct(run);
                SelfTestHost.Check(receipts.Count>0,"empty passive receipt collections cannot certify conservation");
                SelfTestHost.Check(receipts.Count==run.Samples.Count-1,"each actual accepted analog interval has an independent energy receipt");
                foreach(var row in receipts)
                {
                    SelfTestHost.Check(row.HasPhysicalEnergyIdentity,"passive retained model declares its restricted field/thermal identity");
                    double scale=Math.Abs(row.TerminalWork)+Math.Abs(row.StorageIncrement)+Math.Abs(row.DissipatedOrExported)+Math.Abs(row.MethodDefect);
                    SelfTestHost.Check(Math.Abs(row.Closure)<1e-10+1e-5*scale,"accepted passive analog work closes including BE method defect");
                }
            }
        }
        private static void DigitalFrames()
        {
            var graph=AssemblyDigitalFrameProgram.Example();
            var copy=PhysicalAssemblyJson.Read(PhysicalAssemblyJson.Write(graph));
            var run=PhysicalAssemblyRun.Solve(copy);
            var last=run.Samples.Last();
            SelfTestHost.Check(last.Observation("digital-pot","register-code")==224,"two actual SPI writes update independent volatile register");
            SelfTestHost.Check(last.Observation("digital-pot","committed-commands")==4,"write/write/shutdown/wake each commit exactly one complete educational frame");
            SelfTestHost.Check(last.Observation("digital-pot","shutdown")==0,"wake keeps retained wiper code and reengages W contact");
            var state=last.NextMemory.Digital("digital-pot");
            SelfTestHost.Check(state!=null&&state.Code==224,"hybrid memory retains cloneable actual IC frame state");
            var state2=last.NextMemory.Digital("digital-pot");
            SelfTestHost.Check(!ReferenceEquals(state,state2),"reading IC memory never grants a mutable reference into accepted history");
        }
        private static void RejectionBoundaries()
        {
            var pot=AssemblyAnalogRecipes.Potentiometer();
            Reject(()=>AssemblyAnalogEdits.SetPotPosition(pot,"pot",1.1));
            if(!CircuitLabScope.AnalogOnly) Reject(()=>AssemblyAnalogEdits.SetPotPosition(AssemblyAnalogRecipes.DigitalPot(),"digital-pot",.5));
            Reject(()=>AssemblyAnalogEdits.ReverseWinding(AssemblyAnalogRecipes.Transformer(),"transformer",4));
            if(!CircuitLabScope.AnalogOnly)
            {
            var spec=DigitalPotentiometerSpecification.Educational();
            Reject(()=>new AssemblyDigitalFrameProgram(spec,5,.00001,new[] {new AssemblyDigitalFrame(.0001,0x11,2),new AssemblyDigitalFrame(.0002,0x11,3)}));
            Reject(()=>new AssemblyDigitalFrame(.001,0x44,1));
            }
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); }
            catch(ArgumentException) { rejected=true; }
            catch(InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,"unsupported or ambiguous retained analog operation is explicitly refused");
        }
    }
}
