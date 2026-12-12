using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class PassiveTemperatureTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Analytic ambient-only C/L temperature regression")); }
        private static PassiveModel Model(ElementKind kind,PassiveTemperatureModel temperature)
        {
            var coefficients=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys)
            {
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                coefficients.Add(key,P(key,unit,0));
            }
            return new PassiveModel(kind,"explicit test equivalent",false,coefficients,null,temperature);
        }
        public static void Run()
        {
            var law=new PassiveTemperatureModel(P("alpha","1/K",.01),0,100);
            foreach(var kind in new[]{ElementKind.Capacitor,ElementKind.Inductor}) SolvedResponse(kind,law);
            var uncertain=new PassiveTemperatureModel(new ParameterSpec("alpha","1/K",.001,.002,.003,
                new Provenance(SourceKind.UserDefined,"test coefficient bounds")),0,100);
            var nominal=new ParameterSpec("C","F",.9e-6,1e-6,1.1e-6,new Provenance(SourceKind.UserDefined,"test nominal bounds")).ValidWithinFrequency(1,10000);
            var adjusted=uncertain.AtAmbient(nominal,0);
            SelfTestHost.Check(Math.Abs(adjusted.Min-.9e-6*.925)<1e-20&&Math.Abs(adjusted.Typ-1e-6*.95)<1e-20
                &&Math.Abs(adjusted.Max-1.1e-6*.975)<1e-20&&adjusted.FrequencyValidity!=null&&nominal.Typ==1e-6,
                "C/L temperature: coefficient bounds reverse correctly below reference, frequency metadata retained, nominal untouched");
            bool refused=false; try { law.AtAmbient(P("C","F",1e-6),101); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"C/L temperature: declared interval forbids silent extrapolation");
            refused=false; try { new PassiveTemperatureModel(P("alpha","1/K",-.02),0,100); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"C/L temperature: nonpositive C/L anywhere in validity range is refused");
            refused=false; try { Model(ElementKind.Resistor,law); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"C/L temperature: resistor cannot accidentally combine this law with TCR");
            var value=new PartValue(P("C","F",1e-6),null,null,Model(ElementKind.Capacitor,law));
            SelfTestHost.Check(value.All().Contains(law.Coefficient),"C/L temperature: coefficient participates in parameter quality attribution");
            var project=new LabProject(); var id=new ComponentInstanceId("ct"); project.Values.Set(id,value);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json); PartValue restored=null;
            bool found=loaded.Ok&&loaded.Project.Values.TryGet(id,out restored);
            SelfTestHost.Check(found&&restored.Passive.Temperature.Coefficient.Typ==.01&&restored.Passive.Temperature.MinimumCelsius==0
                &&restored.Passive.Temperature.MaximumCelsius==100&&loaded.Project.ToJson()==json,
                "C/L temperature: coefficient provenance and validity interval round-trip",loaded.Detail);
            var legacy=new LabProject(); legacy.Values.Set(id,new PartValue(P("C","F",1e-6),null,null,Model(ElementKind.Capacitor,null)));
            var migrated=LabProject.FromJson(legacy.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 21"));
            PartValue old=null; bool hasOld=migrated.Ok&&migrated.Project.Values.TryGet(id,out old);
            SelfTestHost.Check(hasOld&&old.Passive.Temperature==null,"C/L temperature: legacy nonideal model gains no invented law",migrated.Detail);
        }
        private static void SolvedResponse(ElementKind kind,PassiveTemperatureModel law)
        {
            bool capacitor=kind==ElementKind.Capacitor;
            double nominal=capacitor?1e-6:.001,resistance=capacitor?1000:10,dt=capacitor?1e-5:1e-6,actual=nominal*1.5;
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("gnd");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); var device=new ComponentInstanceId("dut");
            var primary=P(capacitor?"C":"L",capacitor?"F":"H",nominal);
            var elements=new List<LabElement> {
                new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,P("R","ohm",resistance)),
                new LabElement(device,kind,output,ground,primary)};
            var values=new ValueMap(); values.Set(device,new PartValue(primary,null,null,Model(kind,law)));
            var network=PassiveNetwork.Compile(graph,elements,values,75);
            double stamped=0; foreach(var e in network.Elements) if(e.Owner.Value=="$passive.dut.main") stamped=e.Primary.Typ;
            SelfTestHost.Check(stamped==actual&&primary.Typ==nominal,"C/L temperature: "+kind+" actual stamped primary changes at ambient without editing nominal");
            AssemblyFailure failure; string detail;
            const double frequency=1000;
            var ac=AcAnalysis.AtFrequency(network.Elements,network.Graph,frequency,output,ground,out failure,out detail);
            double reactance=capacitor?1/(2*Math.PI*frequency*actual):2*Math.PI*frequency*actual;
            double magnitude=reactance/Math.Sqrt(resistance*resistance+reactance*reactance);
            SelfTestHost.Check(ac.HasValue&&Math.Abs(ac.Value.Magnitude-magnitude)<1e-9,
                "C/L temperature: "+kind+" ambient coefficient changes solved AC transfer",detail);
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:1}};
            var session=new TransientSession(network.Elements,network.Graph,drives,dt,100*dt); session.Play(); session.Advance(100);
            var run=session.Snapshot(); double tau=capacitor?resistance*actual:actual/resistance;
            double decay=Math.Pow(1+dt/tau,-100),expected=capacitor?1-decay:decay;
            var trace=run.Voltage(device);
            SelfTestHost.Check(run.Ok&&trace.Length==101&&Math.Abs(trace[trace.Length-1]-expected)<1e-8,
                "C/L temperature: "+kind+" coefficient changes integrated step response",run.FailureDetail);
            var reference=PassiveNetwork.Compile(graph,elements,values,25); double atReference=0;
            foreach(var e in reference.Elements) if(e.Owner.Value=="$passive.dut.main") atReference=e.Primary.Typ;
            SelfTestHost.Check(atReference==nominal,"C/L temperature: recompile at 25 C resets nominal rather than compounding adjustment");
        }
    }
}
