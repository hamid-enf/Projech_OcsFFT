using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DoubleLayerCapacitorTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic double-layer fixture; not manufacturer qualification");
        public static void Run()
        {
            foreach(var template in PartLibrary.All.Where(t=>DoubleLayerCapacitorModel.Supports(t.Definition.Value)))
            {
                var value=template.NewValue(); var model=value.Passive.DoubleLayer;
                SelfTestHost.Check(model!=null&&value.Passive.LeakageAcrossPrimary,"double-layer storage owns internal leakage topology");
                model.ValidatePrimary(value.Primary); model.ValidatePackage(template.Footprint);
                var geometry=DoubleLayerCapacitorGeometry.Create(model,template.Footprint);
                SelfTestHost.Check(geometry.PositiveSpiral.Count==model.Turns*64+1&&geometry.NegativeSpiral.Count==geometry.PositiveSpiral.Count,"two complete independent collector inventories");
                foreach(bool positive in new[] {true,false})
                {
                    var path=geometry.ExternalTerminal(positive);
                    for(int i=1;i<path.Count;i++) SelfTestHost.Check(path[i].Distance(path[i-1])>1e-15,"no zero-length terminal tube");
                }
                var characteristic=DoubleLayerCapacitorCharacteristic.Create(template,value,1,.1,9);
                foreach(var row in characteristic.VoltagePoints)
                {
                    Close(row.StoredEnergyJoules,row.SummedInterfaceEnergyJoules,1e-14,"conditional summed interface energies close to aggregate field energy");
                    Close(model.CellCount*(row.ConditionalPositiveInterfaceVolts+row.ConditionalNegativeInterfaceVolts),row.ImposedTerminalStorageVolts,1e-14,"conditional series interface voltage division closes");
                }
                foreach(var row in characteristic.FrequencyPoints)
                {
                    double squared=row.ConditionalSeriesRmsAmps*row.ConditionalSeriesRmsAmps;
                    Close(row.AllCellsIonicLossWatts+row.AllCellsCollectorLossWatts+row.AllCellsContactLossWatts,squared*model.ResistanceOhms,1e-16,"ionic, collector and contact losses sum to actual aggregate ESR budget");
                }
                foreach(var row in characteristic.RelaxationPoints)
                    Close(row.StoredEnergyJoules+row.IntegratedLeakageJoules,.5*model.CapacitanceFarads,1e-14,"isolated analytic internal-leakage balance only");
                var owner=new ComponentInstanceId("cdoublelayer"); var project=new LabProject();
                project.Graph.AddComponent(owner,template.Definition,"C double layer"); project.Graph.SetPins(owner,template.Pins); project.Values.Set(owner,value);
                string json=project.ToJson(); var restored=LabProject.FromJson(json); PartValue copy=null;
                SelfTestHost.Check(restored.Ok&&restored.Project.Values.TryGet(owner,out copy),"schema41 double-layer retained construction round trip");
                if(copy!=null) foreach(string key in DoubleLayerCapacitorModel.Keys) Close(copy.Passive.DoubleLayer[key].Typ,model[key].Typ,0,"retained double-layer SI input "+key);
                SelfTestHost.Check(!LabProject.FromJson(json.Replace("matched-double-layer-v1","unknown-double-layer-law")).Ok,"unknown double-layer law rejected");
                Endpoint(template,value,1); Endpoint(template,value,-1);
            }
            var cell=DoubleLayerCapacitorModel.Educational("capacitor.supercap.cylindrical.educational");
            var module=DoubleLayerCapacitorModel.Educational("capacitor.supercap.module.educational");
            Close(module.CapacitanceFarads,cell.CapacitanceFarads*.5,0,"two matched cells halve aggregate storage C");
            Close(module.ResistanceOhms,cell.ResistanceOhms*2,0,"two matched cells double ESR");
            Close(module.LeakageOhms,cell.LeakageOhms*2,0,"two matched cells double internal leakage R");
            Close(module.RelaxationSeconds,cell.RelaxationSeconds,0,"matched series count preserves isolated homogeneous relaxation time");
            var enhanced=cell.With("surfaceEnhancement",cell["surfaceEnhancement"].Typ*2,Fixture);
            Close(enhanced.CapacitanceFarads,cell.CapacitanceFarads*2,1e-14,"accessible area input determines actual storage");
            Close(enhanced.ResistanceOhms,cell.ResistanceOhms,0,"accessible microscopic area does not fabricate a larger geometric separator cross section");
            var resistive=cell.With("ionicResistivity",cell["ionicResistivity"].Typ*2,Fixture);
            Close(resistive.CellIonicResistance,cell.CellIonicResistance*2,0,"electrolyte resistivity changes ionic ESR");
            Close(resistive.LeakageOhms,cell.LeakageOhms,0,"ionic conductivity must not become DC short-circuit leakage");
            Reject(()=>cell.With("turns",12.5,Fixture),"partial turn inventory rejected");
            Reject(()=>cell.With("maximumFrequency",1e6,Fixture),"uniform transport frequency budget cannot be bypassed");
            Reject(()=>cell.ValidateDefinition(module.Definition),"cell count cannot be remapped by changing package identity");
            Reject(()=>cell.ValidatePrimary(ParameterSpec.Exact("C","F",cell.CapacitanceFarads,Fixture)),"matching nominal C cannot erase frequency qualification interval");
        }
        private static void Endpoint(PartTemplate template,PartValue value,double voltage)
        {
            var owner=new ComponentInstanceId("cdouble-layer"); var a=new NetId("a"); var b=new NetId("b");
            var graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,true);
            var values=new ValueMap(); values.Set(owner,value);
            var network=PassiveNetwork.Compile(graph,new[] {new LabElement(owner,ElementKind.Capacitor,a,b,value.Primary)},values,25);
            var main=network.Elements.Single(e=>e.Owner.Value=="$passive.cdouble-layer.main");
            var series=network.Elements.Single(e=>e.Owner.Value=="$passive.cdouble-layer.rs");
            var leak=network.Elements.Single(e=>e.Owner.Value=="$passive.cdouble-layer.rp");
            SelfTestHost.Check(leak.NetA==main.NetA&&leak.NetB==main.NetB,"actual double-layer leakage compiles across internal main field");
            double energy=.5*main.Primary.Typ*voltage*voltage,current=.003;
            var field=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,.001,energy,true,kind:ElementKind.Capacitor);
            var loss=new TransientBranchState(series.Owner,series.NetA,series.NetB,1,current*series.Primary.Typ,current,0,false,kind:ElementKind.Resistor);
            var leakage=new TransientBranchState(leak.Owner,leak.NetA,leak.NetB,1,voltage,voltage/leak.Primary.Typ,0,false,kind:ElementKind.Resistor);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {field,loss,leakage}};
            var endpoint=DoubleLayerCapacitorEndpoint.Inspect(owner,template,value,network.Elements,run);
            Close(endpoint.AcceptedFieldEnergy,energy,0,"accepted field energy retained");
            Close(endpoint.AcceptedLeakagePower,voltage*voltage/leak.Primary.Typ,1e-20,"actual accepted internal leakage power retained");
            SelfTestHost.Check(endpoint.ReversePolarityObserved==(voltage<0),"accepted reverse voltage is flagged, not claimed safe or converted to damage");
            run.Time=new[] {2.0};
            Reject(()=>DoubleLayerCapacitorEndpoint.Inspect(owner,template,value,network.Elements,run),"stale accepted double-layer state refused");
        }
        private static void Close(double actual,double expected,double tolerance,string detail)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<=tolerance,detail);
        }
        private static void Reject(Action action,string detail)
        {
            bool refused=false;
            try { action(); } catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,detail);
        }
    }
}
