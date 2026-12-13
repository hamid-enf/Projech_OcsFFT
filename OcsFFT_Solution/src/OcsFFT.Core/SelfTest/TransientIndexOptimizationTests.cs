using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class TransientIndexOptimizationTests
    {
        private static ParameterSpec P(string name, string unit, double value) { return NonlinearStorageModelTests.P(name,unit,value); }
        internal static void Run()
        {
            foreach (var kind in new[] { ElementKind.Capacitor, ElementKind.Inductor })
                foreach (bool bad in new[] { false, true })
                {
                    var graph = new CircuitGraph(); var input = new NetId("in"); var output = new NetId("out"); var ground = new NetId("g");
                    graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
                    var source = new ComponentInstanceId("v"); var resistor = new ComponentInstanceId("r"); var storage = new ComponentInstanceId("s");
                    var primary = P(kind==ElementKind.Capacitor?"C":"L",kind==ElementKind.Capacitor?"F":"H",kind==ElementKind.Capacitor?1e-6:1);
                    var elements = new List<LabElement>
                    {
                        new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",0)),
                        new LabElement(resistor,ElementKind.Resistor,input,output,P("R","ohm",1000)),
                        new LabElement(storage,kind,output,ground,primary)
                    };
                    var coefficients = new Dictionary<string,ParameterSpec>();
                    foreach (string key in PassiveModel.Keys)
                    {
                        string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                        coefficients.Add(key,P(key,unit,key=="tcr"?.004:0));
                    }
                    var thermal = new ResistorThermalModel(P("theta","K/W",100),P("Cth","J/K",.01),P("maximum","degC",125));
                    var values = new ValueMap();
                    values.Set(resistor,new PartValue(elements[1].Primary,null,null,new PassiveModel(ElementKind.Resistor,"Thermal index regression",false,coefficients,thermal)));
                    var network=PassiveNetwork.Compile(graph,elements,values,25);
                    var binding=new NonlinearStorageBinding(storage,storage,primary,NonlinearStorageModelTests.Law(kind,kind==ElementKind.Capacitor?.1:.001,.4,kind==ElementKind.Capacitor?1:.05));
                    var live=new List<LabElement>(network.Elements); live.Insert(0,null);
                    var drives=new Dictionary<ComponentInstanceId,Func<double,double>>
                    { { source,t=>bad&&t>=.0002?double.NaN:t==0?0:.2 } };
                    var actual=new TransientSession(live,network.Graph,drives,1e-5,.0004,capacity:8,thermal:network.ThermalBindings,storage:new[]{binding});
                    var expected=new LegacyTransientSession(live,network.Graph,drives,1e-5,.0004,capacity:8,thermal:network.ThermalBindings,storage:new[]{binding});
                    SelfTestHost.Check(actual.State==SimulationRunState.Ready&&expected.State==SimulationRunState.Ready,
                        "indexed transient: nonlinear/thermal reference fixture starts from accepted state");
                    Compare(actual.Snapshot(),expected.Snapshot());
                    actual.Play(); expected.Play();
                    for(int chunk=0;chunk<8;chunk++)
                    {
                        int a=actual.Advance(5),b=expected.Advance(5);
                        SelfTestHost.Check(a==b&&actual.State==expected.State&&actual.AcceptedSteps==expected.AcceptedSteps,
                            "indexed transient: original step count/state retained through rolling history and invalid-drive refusal");
                        Compare(actual.Snapshot(),expected.Snapshot());
                        if(chunk==1)
                        {
                            actual.Pause(); expected.Pause();
                            SelfTestHost.Check(actual.Advance(1)==expected.Advance(1),"indexed transient: paused steps remain uncommitted");
                            actual.Play(); expected.Play();
                        }
                    }
                }
            SourceSamplingCopyParity();
        }
        internal static void Compare(TransientResult actual,TransientResult expected)
        {
            bool same=actual.Ok==expected.Ok&&actual.FailureDetail==expected.FailureDetail&&actual.Time.Length==expected.Time.Length&&
                actual.InitialEnergyStored==expected.InitialEnergyStored&&actual.EnergyStored==expected.EnergyStored&&
                actual.EnergySupplied==expected.EnergySupplied&&actual.EnergyDissipated==expected.EnergyDissipated&&actual.EnergyImbalance==expected.EnergyImbalance&&
                actual.VoltageByComponent.Count==expected.VoltageByComponent.Count&&actual.TemperatureCelsiusByComponent.Count==expected.TemperatureCelsiusByComponent.Count;
            for(int i=0;same&&i<actual.Time.Length;i++) same&=actual.Time[i]==expected.Time[i];
            foreach(var pair in actual.VoltageByComponent)
            {
                double[] old; same&=expected.VoltageByComponent.TryGetValue(pair.Key,out old)&&old.Length==pair.Value.Length;
                if(old!=null) for(int i=0;same&&i<pair.Value.Length;i++) same&=pair.Value[i]==old[i];
            }
            foreach(var pair in actual.TemperatureCelsiusByComponent)
            { double old; same&=expected.TemperatureCelsiusByComponent.TryGetValue(pair.Key,out old)&&old==pair.Value; }
            same&=actual.NonlinearStorageByComponent.Count==expected.NonlinearStorageByComponent.Count;
            foreach(var pair in actual.NonlinearStorageByComponent)
            {
                NonlinearStorageReadback old;
                bool present=expected.NonlinearStorageByComponent.TryGetValue(pair.Key,out old); same&=present;
                if(present) same&=pair.Value.Kind==old.Kind&&pair.Value.State==old.State&&pair.Value.StoredChargeOrFlux==old.StoredChargeOrFlux&&
                    pair.Value.DifferentialValue==old.DifferentialValue&&pair.Value.StoredEnergyJoules==old.StoredEnergyJoules;
            }
            SelfTestHost.Check(same,"indexed transient: complete original voltage/temperature/storage/energy snapshots retained");
        }
        private static void SourceSamplingCopyParity()
        {
            var owner=new ComponentInstanceId("v"); var a=new NetId("a"); var g=new NetId("g");
            var elements=new List<LabElement>
            {
                new LabElement(owner,ElementKind.VoltageSource,a,g,null,P("first","V",0)),null,
                new LabElement(new ComponentInstanceId("other"),ElementKind.Resistor,a,g,P("R","ohm",100)),
                new LabElement(owner,ElementKind.VoltageSource,g,a,null,P("second","V",0))
            };
            int calls=0; var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{owner,t=>++calls}};
            var sampled=TransientSolver.AtTime(elements,drives,.1);
            SelfTestHost.Check(calls==2&&sampled.Count==4&&sampled[1]==null&&sampled[0].Source.Typ==2&&sampled[3].Source.Typ==2&&
                sampled[0].Source.Name=="first"&&sampled[3].Source.Name=="second"&&elements[0].Source.Typ==0&&elements[3].Source.Typ==0&&ReferenceEquals(elements[2],sampled[2]),
                "single-copy source sampling: duplicate-owner callback order, per-entry provenance and caller immutability retained");
        }
    }
}
