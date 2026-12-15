using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalAssemblyTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Synthetic arbitrary physical graph regression, not manufacturer or runtime qualification");
        public static void Run()
        {
            Records();
            Editing();
            DriverResistor();
            ActualCapacitorHistory();
            FloatingZeroResidual();
            ExternalInstrumentationGain();
            foreach(var family in Enum.GetValues<InstrumentedFamily>()) Structural(PhysicalAssemblyRecipes.Instrumented(family));
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>()) Structural(PhysicalAssemblyRecipes.Coupled(family));
            SharedSupplyGraph();
        }
        private static void Records()
        {
            var dottedOwner=new ComponentInstanceId("assembly.fixture");
            var dottedPin=PinId.Of(dottedOwner,"w1.dot");
            SelfTestHost.Check(dottedPin.Owner.Equals(dottedOwner)&&dottedPin.PinName=="w1.dot","dotted owner and dotted winding pin decompose without guessing the separator");
            var restoredPin=new PinId(dottedPin.Value);
            SelfTestHost.Check(restoredPin.Owner.Equals(dottedOwner)&&restoredPin.PinName=="w1.dot","serialized compound pin retains its explicit owner encoding");
            SelfTestHost.Check(dottedPin!=PinId.Of(new ComponentInstanceId("assembly"),"fixture.w1.dot"),"different owner/pin partitions cannot alias one identity");
            var escapedOwner=new ComponentInstanceId("$pin$fixture.$d$s");
            SelfTestHost.Check(PinId.Of(escapedOwner,"P").Owner.Equals(escapedOwner),"reserved-prefix and dollar owner text roundtrips through pin encoding");
            SelfTestHost.Check(PinId.Of(new ComponentInstanceId("r3"),"1").Value=="r3.1","legacy simple-owner pin text is unchanged");
            foreach(string label in new[] {"IN+","IN-","V+","$name$0041","w1.dot","sense/return"})
            {
                var encoded=PinId.Of(dottedOwner,label);
                var restored=new PinId(encoded.Value);
                SelfTestHost.Check(restored.Owner==dottedOwner&&restored.PinName==label,"arbitrary physical terminal label roundtrips without weakening identifier alphabet: "+label);
            }
            SelfTestHost.Check(PinId.Of(dottedOwner,"IN+")!=PinId.Of(dottedOwner,"IN-"),"signed amplifier pins remain distinct identities");
            var firstPin=new PinId("component.P");
            var samePin=new PinId("component.P");
            var otherPin=new PinId("component.N");
            SelfTestHost.Check(firstPin==samePin&&firstPin.Equals(samePin),"PinId equality operator agrees with value equality");
            SelfTestHost.Check(firstPin!=otherPin&&!firstPin.Equals(otherPin),"PinId inequality distinguishes actual terminal identities");
            SelfTestHost.Check(default(PinId)==default(PinId)&&firstPin!=default(PinId),"default PinId operator comparison preserves empty identity semantics");
            SelfTestHost.Check(firstPin.GetHashCode()==samePin.GetHashCode(),"equal PinId values retain matching dictionary hashes");
            foreach(var document in Enum.GetValues<InstrumentedFamily>().Select(PhysicalAssemblyRecipes.Instrumented).Concat(Enum.GetValues<CoupledDeviceFamily>().Select(PhysicalAssemblyRecipes.Coupled)))
            {
                string text=PhysicalAssemblyJson.Write(document);
                var copy=PhysicalAssemblyJson.Read(text);
                SelfTestHost.Check(PhysicalAssemblyJson.Write(copy)==text,"complete graph/model/package/boundary/pose/terminal JSON roundtrip is deterministic");
                SelfTestHost.Check(copy.Components.All(c=>c.Terminals.Count==c.PinIds.Count),"every physical terminal retains one explicit node identity");
                Reject(()=>PhysicalAssemblyJson.Read(text.Replace("\"version\": 2","\"version\": 99")));
                Reject(()=>PhysicalAssemblyJson.Read(text.Replace("\"version\": 2","\"version\": 2, \"version\": 2")));
                Reject(()=>PhysicalAssemblyJson.Read(text.Replace("\"law\":","\"unexpected\":1, \"law\":")));
                SelfTestHost.Check(AssemblyConstructionLedger.Csv(copy).Contains("source_reference"),"construction ledger retains physical/electrical source fields separately");
            }
        }
        private static void Editing()
        {
            var original=PhysicalAssemblyRecipes.SupplyConnectorRegulatorHall();
            var part=original.Components.Single(c=>c.Id=="hall");
            var moved=PhysicalAssemblyEdits.Move(original,"hall",new AssemblyPose(.12,.07,.01,90));
            var after=moved.Components.Single(c=>c.Id=="hall");
            SelfTestHost.Check(part.Terminals.SequenceEqual(after.Terminals),"physical movement/rotation never changes terminal connectivity");
            SelfTestHost.Check(ReferenceEquals(part.Instrumented,after.Instrumented),"moving a package never silently retunes its electrical model");
            SelfTestHost.Check(original.Components.Single(c=>c.Id=="hall").Pose.X!=after.Pose.X,"edit is immutable and leaves retained original graph untouched");
            var split=PhysicalAssemblyEdits.SplitTerminal(original,"sensor-load","P","separate-load",1.25);
            SelfTestHost.Check(split.Components.Single(c=>c.Id=="sensor-load").Node("P")=="separate-load","split changes only selected explicit terminal node");
            Close(split.Nodes.Single(n=>n.Id=="separate-load").InitialVolts,1.25,0,"new node's initial potential is explicit, not guessed from placement");
            var rejoined=PhysicalAssemblyEdits.MergeNodes(split,"sense","separate-load",.4);
            SelfTestHost.Check(rejoined.Components.Single(c=>c.Id=="sensor-load").Node("P")=="sense","node merge changes actual topology, not just wire geometry");
            Close(rejoined.Nodes.Single(n=>n.Id=="sense").InitialVolts,.4,0,"merge initial voltage requires explicit replacement");
            Reject(()=>PhysicalAssemblyEdits.MergeNodes(original,"sense","0",0));
            Reject(()=>PhysicalAssemblyEdits.Move(original,"hall",new AssemblyPose(.9,0,0,0)));
            var removed=PhysicalAssemblyEdits.Remove(original,"sensor-cap");
            SelfTestHost.Check(removed.Components.Count==original.Components.Count-1,"component removal changes actual graph inventory");
        }
        private static void DriverResistor()
        {
            var builder=new AssemblyRecipeBuilder("driver-resistor-regression");
            builder.Node("supply",5);
            builder.Source("driver","supply",5,-.03,0,.1);
            builder.Primitive("load",AssemblyPrimitive.Resistor,"supply","0",1000,.03,0);
            var document=builder.Build(1e-4,.001);
            var run=PhysicalAssemblyRun.Solve(document);
            double expected=5/(1000+.1);
            var end=run.Samples.Last();
            Close(end.TerminalCurrents["load:P"],expected,1e-8,"load current includes actual graph-connected driver source resistance");
            Close(end.TerminalCurrents["driver:P"],-expected,1e-8,"source delivery is negative into-device current, not mislabeled load current");
            Close(end.NodeVolts["supply"],1000*expected,1e-7,"actual source terminal droop is solved at its explicit node");
            SelfTestHost.Check(PhysicalAssemblyAudit.Inspect(run).Contains("Tellegen"),"independent all-terminal network power receipt is available");
            var voltage=new AssemblyProbeDefinition("voltage",AssemblyProbeKind.DifferentialVoltage,null,"supply","0").Extract(run);
            var current=new AssemblyProbeDefinition("current",AssemblyProbeKind.TerminalCurrent,"driver","P").Extract(run);
            SelfTestHost.Check(voltage.Values[0].HasValue&&!current.Values[0].HasValue,"explicit initial voltage is available but initial interval current is not invented");
            Close(current.AcceptedIntervalMean,-expected,1e-8,"probe accepted-interval hold uses actual driver current direction");
            SelfTestHost.Check(current.Csv().Split('\n')[2].Contains(",,\"A\",false"),"unavailable initial current CSV entry is blank, not zero");
            var fine=PhysicalAssemblyRun.Solve(document,maximumStep:document.Step*.5);
            SelfTestHost.Check(run.Compare(fine).Contains("NOT convergence"),"same-graph refinement comparison does not certify accuracy");
            Reject(()=>run.Compare(PhysicalAssemblyRun.Solve(PhysicalAssemblyJson.Read(PhysicalAssemblyJson.Write(document)))));
        }
        private static void ActualCapacitorHistory()
        {
            var b=new AssemblyRecipeBuilder("actual-graph-capacitor-history");
            b.Node("output",0);
            b.Source("driver","output",1,-.03,0,1000);
            b.Primitive("capacitor",AssemblyPrimitive.Capacitor,"output","0",1e-6,.03,0);
            var document=b.Build(1e-4,3e-4);
            var run=PhysicalAssemblyRun.Solve(document);
            Close(run.Samples[1].NodeVolts["output"],1.0/11,1e-7,"first actual capacitor step uses its explicit uncharged initial node voltage");
            Close(run.Samples.Last().NodeVolts["output"],1-Math.Pow(10.0/11,3),1e-7,"successive actual graph steps preserve capacitor history");
            SelfTestHost.Check(run.Samples.Last().Observation("capacitor","stored")>0,"actual capacitor field energy is retained as a physical observation");
            var probe=new AssemblyProbeDefinition("output",AssemblyProbeKind.DifferentialVoltage,null,"output","0").Extract(run);
            var crossing=probe.RepresentedCrossings(.1,true).Single();
            SelfTestHost.Check(crossing.LinearRepresentationSeconds>=crossing.BracketStart&&crossing.LinearRepresentationSeconds<=crossing.BracketEnd,"threshold interpolation stays in actual accepted endpoint bracket");
            Close(probe.AcceptedIntervalHoldAt(5e-5).Value,run.Samples[1].NodeVolts["output"],1e-12,"interval hold uses accepted end of preceding physical interval");
            SelfTestHost.Check(probe.LinearRepresentationAt(5e-5).Value<probe.AcceptedIntervalHoldAt(5e-5).Value,"linear plot representation is explicitly separate from interval receipt hold");
            Reject(()=>probe.LinearRepresentationAt(1));
        }
        private static void FloatingZeroResidual()
        {
            var b=new AssemblyRecipeBuilder("floating-zero-is-not-a-solution");
            b.Node("a").Node("b");
            b.Primitive("floating-resistor",AssemblyPrimitive.Resistor,"a","b",1000,0,0);
            var document=b.Build(1e-4,.001);
            SelfTestHost.Check(PhysicalAssemblyAudit.Topology(document).Contains("Potentially floating"),"structural review identifies an island without invented ground");
            Reject(()=>PhysicalAssemblyRun.Solve(document));
        }
        private static void ExternalInstrumentationGain()
        {
            var original=PhysicalAssemblyRecipes.Instrumented(InstrumentedFamily.InstrumentationAmplifier);
            var actual=original.Components.Single(c=>c.Id=="actual-gain-resistor");
            var replacement=new AssemblyComponent(actual.Id,actual.Primitive,ParameterSpec.Exact("value","ohm",2500,Evidence),actual.SeriesOhms,actual.Length,actual.Width,actual.Height,null,null,actual.Drive,actual.Environment,actual.Pose,actual.Terminals,actual.BodyMaterial,actual.LeadMaterial,actual.BodyEvidence);
            var changed=new PhysicalAssemblyDocument(original.Id,original.Step,original.Duration,original.Nodes,original.Components.Select(c=>c.Id==actual.Id?replacement:c));
            SelfTestHost.Check(ReferenceEquals(original.Components.Single(c=>c.Id=="amplifier").Instrumented,changed.Components.Single(c=>c.Id=="amplifier").Instrumented),"gain experiment keeps SAME amplifier law and changes only externally wired gain resistor");
            var a=PhysicalAssemblyRun.Solve(original);
            var b=PhysicalAssemblyRun.Solve(changed);
            SelfTestHost.Check(Math.Abs(a.Samples.Last().NodeVolts["output"]-b.Samples.Last().NodeVolts["output"])>1e-4,"external RG network affects solved output instead of ignored decorative pins");
        }
        private static void Structural(PhysicalAssemblyDocument document)
        {
            var layout=new AssemblyUnknownLayout(document);
            SelfTestHost.Check(layout.Count>0&&layout.Count<=160,"complete bounded nodal and physical-state inventory compiles from explicit graph");
            SelfTestHost.Check(layout.Initial().All(double.IsFinite),"explicit initial node/reservoir conditions are finite");
            SelfTestHost.Check(PhysicalAssemblyAudit.Topology(document).Contains("Physical terminal"),"all recipes use same actual terminal/node graph audit, not fixture dispatch");
        }
        private static void SharedSupplyGraph()
        {
            var document=PhysicalAssemblyRecipes.SupplyConnectorRegulatorHall();
            var run=PhysicalAssemblyRun.Solve(document);
            var end=run.Samples.Last();
            SelfTestHost.Check(end.NodeVolts["input"]<end.NodeVolts["raw"],"actual connector drops voltage under downstream regulator/sensor load");
            SelfTestHost.Check(end.NodeVolts["regulated"]>3&&end.NodeVolts["regulated"]<3.3,"actual finite pass resistance loads regulator output seen by Hall supply pins");
            SelfTestHost.Check(run.Samples.All(s=>s.ResidualNorm<=1),"accepted histories retain dimensionally scaled residual bound, not a generic success label");
            SelfTestHost.Check(end.TerminalCurrents.Count==document.Components.Sum(c=>c.PinIds.Count),"every actual physical terminal current including ground returns is retained");
        }
        private static void Close(double actual,double expected,double tolerance,string message) => SelfTestHost.Check(Math.Abs(actual-expected)<=tolerance,message);
        private static void Reject(Action action)
        {
            bool refused=false;
            try { action(); } catch(ArgumentException) { refused=true; } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"unsupported/incomplete/ambiguous physical assembly is explicitly refused");
        }
    }
}
