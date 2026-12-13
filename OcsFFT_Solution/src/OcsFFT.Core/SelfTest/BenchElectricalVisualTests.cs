using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchElectricalVisualTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("r");
        private static readonly NetId A=new NetId("a"),B=new NetId("b");
        private static ParameterSpec P(string name,string unit,double value)
        {
            return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"electrical graphics mapping fixture, not solver validation"));
        }
        private static CircuitGraph Graph()
        {
            var graph=new CircuitGraph();
            graph.AddNet(A,false);
            graph.AddNet(B,true);
            graph.AddComponent(Owner,new ComponentDefinitionId("resistor.metal-film"),"R");
            graph.SetPins(Owner,new[]{new PinDefinition("1",PinElectricalType.Passive,1),new PinDefinition("2",PinElectricalType.Passive,2)});
            graph.Connect(PinId.Of(Owner,"1"),A);
            graph.Connect(PinId.Of(Owner,"2"),B);
            return graph;
        }
        private static TransientResult Run(double time,double voltage,double current,bool determined=true)
        {
            var states=new[]{new TransientBranchState(Owner,A,B,time,voltage,current,0,false,currentDetermined:determined,kind:ElementKind.Resistor)};
            return new TransientResult {Ok=true,Time=new[]{time},BranchStates=states,InstantaneousBalance=new TransientInstantaneousBalance(states)};
        }
        private static BenchElectricalVisualFrame Frame(double time,double voltage=1,double current=.001,double period=1,bool determined=true)
        {
            return BenchElectricalVisualFrame.Create(Run(time,voltage,current,determined),Graph(),new BreadboardWorkspace(),new ValueMap(),
                Array.Empty<PassiveTerminalBinding>(),null,null,null,period,5,.02);
        }
        public static void Run()
        {
            SignedAndUnknown();
            PassiveTerminalCurrent();
            PublicationLedger();
            PathGeometry();
            Preferences();
            var original=Frame(.25);
            var selected=BenchElectricalVisualSelection.Find(original,BenchVisualTargetKind.Component,"r");
            SelfTestHost.Check(selected!=null&&selected.TerminalAbsorbedWatts==.001,"graphics selection pairs signed terminal quantities at the original endpoint");
            var files=BenchElectricalVisualExport.Create(original);
            SelfTestHost.Check(files["electrical-graphics.json"].Contains("\"wallClockMotion\": false"),"graphics export denies a wall-clock motion claim");
            SelfTestHost.Check(files["README.txt"].Contains("NOT electron motion"),"graphics export is not an electron/propagation model");
            var invalid=Run(1,1,.001);
            invalid.Time[0]=2;
            bool refused=false;
            try { BenchElectricalVisualFrame.Create(invalid,Graph(),new BreadboardWorkspace(),new ValueMap(),null,null,null,null,1,5,.02); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"graphics refuses stale accepted branch clock instead of relabeling it");
        }
        private static void SignedAndUnknown()
        {
            var negative=Frame(.25,-2,-.003);
            var item=negative.Items[0];
            SelfTestHost.Check(item.CurrentDirection==-1&&item.VoltagePolarity==-1&&negative.Phase==.25,"graphics preserves signed endpoint direction/polarity and physical phase");
            SelfTestHost.Check(item.VoltageLevel>0&&item.VoltageLevel<1&&item.CurrentLevel>0&&item.CurrentLevel<1,"graphics magnitude mapping is bounded, not a changed physical value");
            var unknown=Frame(0,0,0,determined:false);
            SelfTestHost.Check(!unknown.Items[0].CurrentAmps.HasValue&&unknown.Items[0].CurrentLevel==0,"undetermined current is absent, not a known zero");
            var zero=Frame(0,0,0);
            SelfTestHost.Check(zero.Items[0].CurrentAmps==0&&zero.Items[0].CurrentDirection==0,"exact zero remains distinguishable from unavailable current");
            var run=Run(.5,3,.002);
            var frozen=BenchElectricalVisualFrame.Create(run,Graph(),new BreadboardWorkspace(),new ValueMap(),null,null,null,null,1,5,.02);
            run.Time[0]=5;
            run.BranchStates=Array.Empty<TransientBranchState>();
            SelfTestHost.Check(frozen.PhysicalSeconds==.5&&frozen.Items[0].VoltageVolts==3,"graphics frame does not borrow mutable trajectory containers");
        }
        private static void PassiveTerminalCurrent()
        {
            var graph=Graph();
            var values=new ValueMap();
            var coefficients=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys)
            {
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                coefficients.Add(key,P(key,unit,key=="parallelR"?100:0));
            }
            var model=new PassiveModel(ElementKind.Resistor,"explicit mapping fixture",false,coefficients);
            values.Set(Owner,new PartValue(P("R","ohm",1000),passive:model));
            var network=PassiveNetwork.Compile(graph,new[]{new LabElement(Owner,ElementKind.Resistor,A,B,P("R","ohm",1000))},values,25);
            var states=new List<TransientBranchState>();
            foreach(var primitive in network.Elements)
            {
                double current=primitive.Kind==ElementKind.CurrentSource?0:10/primitive.Primary.Typ;
                states.Add(new TransientBranchState(primitive.Owner,primitive.NetA,primitive.NetB,1,10,current,0,false,kind:primitive.Kind));
            }
            var run=new TransientResult {Ok=true,Time=new[]{1.0},BranchStates=states,InstantaneousBalance=new TransientInstantaneousBalance(states)};
            var frame=BenchElectricalVisualFrame.Create(run,graph,new BreadboardWorkspace(),values,network.TerminalBindings,null,null,null,1,5,.02);
            SelfTestHost.Check(Math.Abs(frame.Items[0].CurrentAmps.Value-.11)<1e-15,"nonideal current sums main and parallel input paths, not zero readout current");
            var missing=BenchElectricalVisualFrame.Create(run,graph,new BreadboardWorkspace(),values,null,null,null,null,1,5,.02);
            SelfTestHost.Check(!missing.Items[0].CurrentAmps.HasValue,"missing nonideal ownership binding withholds current rather than showing fake zero");
        }
        private static void PublicationLedger()
        {
            var ledger=new BenchElectricalVisualLedger();
            string refusal;
            SelfTestHost.Check(ledger.Observe(Frame(1),out refusal),"first graphics publication accepted");
            SelfTestHost.Check(ledger.Observe(Frame(1,period:2),out refusal)&&ledger.RepeatedEndpoints==1&&ledger.MappingChanges==1,"visual remap at the same accepted endpoint changes no electrical value");
            SelfTestHost.Check(!ledger.Observe(Frame(1,voltage:2),out refusal)&&ledger.RefusedFrames==1,"conflicting same-time electrical frame is refused without replacing the previous endpoint");
            SelfTestHost.Check(!ledger.Observe(Frame(.5),out refusal)&&ledger.LastPhysicalSeconds==1,"backwards presentation publication requires an explicit reset");
            for(int i=2;i<300;i++) ledger.Observe(Frame(i),out refusal);
            SelfTestHost.Check(ledger.Receipts.Count==BenchElectricalVisualLedger.Capacity&&ledger.DroppedReceipts>0,"graphics publication receipts are bounded with explicit drops");
            SelfTestHost.Check(ledger.OwnerChecks().Contains("NOT all solver steps"),"graphics receipts are not misrepresented as all accepted integration steps");
        }
        private static void PathGeometry()
        {
            var path=new BenchVisualPath(new[]{new WireRoutePoint(0,0,0),new WireRoutePoint(0,0,0),new WireRoutePoint(3,0,0),new WireRoutePoint(3,4,0)});
            var endpoint=path.Sample(1);
            var halfway=path.Sample(.5);
            SelfTestHost.Check(path.VertexCount==3&&path.LengthMetres==7,"graphics geometry removes repeated vertices and uses routed arc length");
            SelfTestHost.Check(endpoint.Position.Equals(new WireRoutePoint(3,4,0)),"graphics path preserves endpoint identity exactly");
            SelfTestHost.Check(halfway.Position.Equals(new WireRoutePoint(3,.5,0))&&halfway.UnitTangent.Equals(new WireRoutePoint(0,1,0)),"graphics marker follows real polyline segments, not a straight endpoint shortcut");
            var copy=path.CopyVertices();
            copy[0]=new WireRoutePoint(99,99,99);
            SelfTestHost.Check(path.Sample(0).Position.Equals(new WireRoutePoint(0,0,0)),"graphics path owns immutable point storage");
        }
        private static void Preferences()
        {
            var config=AppConfig.Defaults();
            SelfTestHost.Check(!config.CircuitLabAppearance.ElectricalVisualsEnabled,"old/new default configuration does not silently enable electrical motion");
            config.CircuitLabAppearance.ElectricalVisualsEnabled=true;
            config.CircuitLabAppearance.ElectricalMotionEnabled=false;
            config.CircuitLabAppearance.ElectricalCurrentVisible=false;
            config.CircuitLabAppearance.ElectricalVoltageReference=12;
            var loaded=AppConfig.FromDict(Json.Read(Json.Write(config.ToDict()))).CircuitLabAppearance;
            SelfTestHost.Check(loaded.ElectricalVisualsEnabled&&!loaded.ElectricalMotionEnabled&&!loaded.ElectricalCurrentVisible&&loaded.ElectricalVoltageReference==12,"global electrical graphics settings roundtrip independently of circuit documents");
            loaded.ElectricalCurrentReference=double.NaN;
            loaded.RepairStudio();
            SelfTestHost.Check(loaded.ElectricalCurrentReference==.02,"nonfinite graphics reference is repaired without altering the circuit");
        }
    }
}
