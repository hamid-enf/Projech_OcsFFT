using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class PassiveNetworkTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"passive equivalent analytic regression")); }
        private static PassiveModel Model(ElementKind kind,string coefficient,double value,string second=null,double other=0)
        {
            var parameters=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys)
            {
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                parameters.Add(key,P(key,unit,key==coefficient?value:key==second?other:0));
            }
            return new PassiveModel(kind,"analytic equivalent",false,parameters);
        }
        public static void Run()
        {
            var graph=new CircuitGraph(); var input=new NetId("input"); var output=new NetId("output"); var ground=new NetId("gnd");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); var cap=new ComponentInstanceId("c"); var values=new ValueMap();
            var elements=new List<LabElement>
            {
                new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,P("R","ohm",1000)),
                new LabElement(cap,ElementKind.Capacitor,output,ground,P("C","F",1e-6))
            };
            values.Set(cap,new PartValue(P("C","F",1e-6),null,null,Model(ElementKind.Capacitor,"parallelR",1000)));
            var compiled=PassiveNetwork.Compile(graph,elements,values,25);
            var op=DcAnalysis.OperatingPoint(compiled.Graph,compiled.Elements,null);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(output)-.5)<1e-10,"passives: leakage changes actual DC voltage",op.FailureDetail);
            SelfTestHost.Check(graph.Nets.Count==3&&graph.ComponentCount==0,"passives: compilation never mutates authoritative graph");
            values.Set(cap,new PartValue(P("C","F",1e-6),null,null,Model(ElementKind.Capacitor,"seriesR",1000)));
            compiled=PassiveNetwork.Compile(graph,elements,values,25);
            SelfTestHost.Check(compiled.Graph.Nets.Count==4&&graph.Nets.Count==3,"passives: ESR internal node exists only in derived solver graph");
            int readers=0; foreach(var e in compiled.Elements) if(e.Owner==cap&&e.Kind==ElementKind.CurrentSource&&e.Source.Typ==0) readers++;
            SelfTestHost.Check(readers==1,"passives: user component ID observes terminal voltage without loading");
            AssemblyFailure failure; string detail;
            var ac=AcAnalysis.AtFrequency(compiled.Elements,compiled.Graph,1000,output,ground,out failure,out detail);
            double reactance=1/(2*Math.PI*1000*1e-6);
            double magnitude=Math.Sqrt((1e6+reactance*reactance)/(4e6+reactance*reactance));
            SelfTestHost.Check(ac.HasValue&&Math.Abs(ac.Value.Magnitude-magnitude)<1e-9,
                "passives: ESR participates in complex AC impedance, not just transient display",detail);
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:1}};
            var session=new TransientSession(compiled.Elements,compiled.Graph,drives,1e-5,.0001);
            session.Play(); session.Advance(10); var run=session.Snapshot();
            double expected=1-.5*Math.Pow(1.005,-10);
            SelfTestHost.Check(run.Ok&&Math.Abs(run.Voltage(cap)[run.Time.Length-1]-expected)<1e-9,
                "passives: capacitor ESR changes the integrated step terminal voltage",run.FailureDetail);
            values.Set(cap,new PartValue(P("C","F",1e-6),null,null,Model(ElementKind.Capacitor,"absorptionR",1e6,"absorptionC",1e-8)));
            compiled=PassiveNetwork.Compile(graph,elements,values,25);
            bool absorption=false; foreach(var e in compiled.Elements) if(e.Owner.Value=="$passive.c.daC"&&e.Kind==ElementKind.Capacitor) absorption=true;
            var memory=new TransientSession(compiled.Elements,compiled.Graph,drives,.00001,.0001);
            memory.Play(); memory.Advance(4); memory.Pause(); double before=memory.Time; memory.Play(); memory.Advance(6);
            SelfTestHost.Check(absorption&&memory.Snapshot().Ok&&memory.Time>before,
                "passives: absorption is a solved storage branch in the resumable trajectory",memory.FailureDetail);
            var memoryRun=memory.Snapshot();
            double[] absorbed=memoryRun.Voltage(cap);
            SelfTestHost.Check(absorbed.Length>0&&Math.Abs(absorbed[absorbed.Length-1]-(1-Math.Pow(1.01,-10)))>1e-8,
                "passives: dielectric absorption changes the actual solved terminal voltage");
            var inductorElements=new List<LabElement>(elements); inductorElements[2]=new LabElement(cap,ElementKind.Inductor,output,ground,P("L","H",.001));
            var windingValues=new ValueMap(); windingValues.Set(cap,new PartValue(P("L","H",.001),null,null,Model(ElementKind.Inductor,"seriesR",2)));
            var winding=PassiveNetwork.Compile(graph,inductorElements,windingValues,25);
            var windingOp=DcAnalysis.OperatingPoint(winding.Graph,winding.Elements,null);
            SelfTestHost.Check(windingOp.Ok&&Math.Abs(windingOp.VoltsAt(output)-2.0/1002)<1e-8,
                "passives: winding DCR changes the inductor DC operating point",windingOp.FailureDetail);
            var resistor=new ComponentInstanceId("rt"); var thermalValues=new ValueMap();
            thermalValues.Set(resistor,new PartValue(P("R","ohm",1000),null,null,Model(ElementKind.Resistor,"tcr",.001)));
            var thermal=PassiveNetwork.Compile(graph,new[]{new LabElement(resistor,ElementKind.Resistor,input,ground,P("R","ohm",1000))},thermalValues,75);
            double adjusted=0; foreach(var e in thermal.Elements) if(e.Kind==ElementKind.Resistor) adjusted=e.Primary.Typ;
            SelfTestHost.Check(adjusted==1050,"passives: ambient TCR changes stamped resistance about the explicit 25 C reference");
            var ideal=PassiveModel.Estimated(PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r")),true);
            values.Set(cap,new PartValue(P("C","F",1e-6),null,null,ideal));
            compiled=PassiveNetwork.Compile(graph,elements,values,25);
            SelfTestHost.Check(compiled.Elements.Count==elements.Count&&compiled.Graph.Nets.Count==graph.Nets.Count,
                "passives: explicit ideal mode adds no parasitic branches");
            var project=new LabProject(); project.Values.Set(cap,new PartValue(P("C","F",1e-6),null,null,Model(ElementKind.Capacitor,"seriesR",1)));
            string json=project.ToJson(); var loaded=LabProject.FromJson(json); PartValue restored=null;
            bool restoredValue=loaded.Ok&&loaded.Project.Values.TryGet(cap,out restored);
            SelfTestHost.Check(restoredValue&&restored.Passive!=null&&restored.Passive["seriesR"].Typ==1&&loaded.Project.ToJson()==json,
                "passives: coefficients, technology and provenance round-trip in current schema",loaded.Detail);
            bool rejected=false;
            try { Model(ElementKind.Capacitor,"absorptionC",1e-8); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"passives: incomplete dielectric absorption branch is rejected");
            rejected=false; try { Model(ElementKind.Inductor,"seriesR",-1); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"passives: negative loss cannot become an active element silently");
            var legacy=new LabProject(); legacy.Values.Set(cap,new PartValue(P("C","F",1e-6)));
            string old=legacy.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 13"); var migrated=LabProject.FromJson(old); PartValue oldValue=null;
            bool legacyValue=migrated.Ok&&migrated.Project.Values.TryGet(cap,out oldValue);
            SelfTestHost.Check(legacyValue&&oldValue.Passive==null,"passives: schema-13 migration never invents nonideal coefficients for an existing circuit",migrated.Detail);
        }
    }
}
