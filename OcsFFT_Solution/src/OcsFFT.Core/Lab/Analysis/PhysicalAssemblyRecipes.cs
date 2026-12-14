using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyRecipeBuilder
    {
        private readonly List<AssemblyNode> _nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
        private readonly List<AssemblyComponent> _parts=new List<AssemblyComponent>();
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Explicit educational arbitrary-node assembly recipe; no manufacturer qualification");
        public string Id { get; }
        public AssemblyRecipeBuilder(string id) {Id=id;}
        public AssemblyRecipeBuilder Node(string id,double initial=0)
        {
            _nodes.Add(new AssemblyNode(id,initial));
            return this;
        }
        public AssemblyRecipeBuilder Primitive(string id,AssemblyPrimitive kind,string plus,string minus,double value,double x,double y,AssemblyDrive drive=null,double seriesOhms=.1)
        {
            string unit=kind==AssemblyPrimitive.Resistor?"ohm":kind==AssemblyPrimitive.Capacitor?"F":kind==AssemblyPrimitive.Inductor?"H":"V";
            var links=new Dictionary<string,string> {{"P",plus},{"N",minus}};
            _parts.Add(new AssemblyComponent(id,kind,ParameterSpec.Exact("value",unit,value,Evidence),seriesOhms,.012,.005,.005,null,null,drive??AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(x,y,0,0),links));
            return this;
        }
        public AssemblyRecipeBuilder Source(string id,string plus,double volts,double x,double y,double sourceOhms=.1,AssemblyDrive drive=null)
        {
            return Primitive(id,AssemblyPrimitive.VoltageDriver,plus,"0",1000,x,y,drive??AssemblyDrive.Constant(volts),sourceOhms);
        }
        public AssemblyRecipeBuilder Instrumented(string id,InstrumentedExperiment model,double x,double y,IEnumerable<KeyValuePair<string,string>> terminals,AssemblyDrive drive=null)
        {
            _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,model,null,drive??AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(x,y,0,0),terminals));
            return this;
        }
        public AssemblyRecipeBuilder Coupled(string id,CoupledDeviceFamily family,double x,double y,IEnumerable<KeyValuePair<string,string>> terminals)
        {
            _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,CoupledFamilyExperiment.Educational(family),AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(x,y,0,0),terminals));
            return this;
        }
        public AssemblyRecipeBuilder Coupled(string id,CoupledFamilyExperiment construction,double x,double y,IEnumerable<KeyValuePair<string,string>> terminals,AssemblyDrive environment=null)
        {
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,construction,AssemblyDrive.Constant(0),environment??AssemblyDrive.Constant(298.15),new AssemblyPose(x,y,0,0),terminals));
            return this;
        }
        public AssemblyRecipeBuilder Analog(string id,AssemblyAnalogConstruction construction,double x,double y,IEnumerable<KeyValuePair<string,string>> terminals,AssemblyDrive environment=null)
        {
            _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),environment??AssemblyDrive.Constant(298.15),new AssemblyPose(x,y,0,0),terminals,analog:construction));
            return this;
        }
        public PhysicalAssemblyDocument Build(double step,double duration) => new PhysicalAssemblyDocument(Id,step,duration,_nodes,_parts);
        public static Dictionary<string,string> Links(params string[] alternating)
        {
            if(alternating.Length%2!=0) throw new ArgumentException("Explicit alternating pin/node pairs required.");
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            for(int index=0;index<alternating.Length;index+=2) map.Add(alternating[index],alternating[index+1]);
            return map;
        }
        public static AssemblyDrive Pulse(double before,double during,double on,double off,double ramp=0) => new AssemblyDrive(before,during,on,off,Evidence,ramp);
    }
    public static class PhysicalAssemblyRecipes
    {
        public static PhysicalAssemblyDocument SupplyConnectorRegulatorHall()
        {
            var b=new AssemblyRecipeBuilder("assembly.connector-regulator-hall");
            b.Node("raw",5).Node("input",5).Node("regulated",3.3).Node("sense",1.65);
            b.Source("supply","raw",5,-.10,.025);
            var original=InstrumentedExperiment.Educational(InstrumentedFamily.MatedConnector);
            var connector=new InstrumentedExperiment("single-path-connector",original.Family,original.Model.Export(),original.Fixture.Export(),InstrumentedPackage.Educational(original.Family,1),MatedConnectorConstruction.EducationalPaths(1));
            b.Instrumented("connector",connector,-.05,.025,AssemblyRecipeBuilder.Links("P1.A","raw","P1.B","input"),AssemblyDrive.Constant(connector.Model["fullEngagement"]));
            b.Instrumented("regulator",InstrumentedExperiment.Educational(InstrumentedFamily.LinearRegulator),0,.025,AssemblyRecipeBuilder.Links("IN","input","GND","0","OUT","regulated"));
            b.Primitive("reservoir",AssemblyPrimitive.Capacitor,"regulated","0",1e-4,.04,-.025);
            b.Instrumented("hall",InstrumentedExperiment.Educational(InstrumentedFamily.HallVoltageSensor),.055,.025,AssemblyRecipeBuilder.Links("VCC","regulated","GND","0","OUT","sense"),AssemblyRecipeBuilder.Pulse(-.01,.03,.0005,.0015));
            b.Primitive("sensor-load",AssemblyPrimitive.Resistor,"sense","0",10000,.10,.025);
            b.Primitive("sensor-cap",AssemblyPrimitive.Capacitor,"sense","0",1e-8,.10,-.025);
            return b.Build(2e-6,.002);
        }
        public static PhysicalAssemblyDocument Instrumented(InstrumentedFamily family)
        {
            var e=InstrumentedExperiment.Educational(family);
            var b=new AssemblyRecipeBuilder("assembly."+family);
            if(e.Temperature!=null)
            {
                b.Node("supply",1).Node("sense",.5);
                b.Source("supply-driver","supply",1,-.06,.025);
                b.Primitive("ballast",AssemblyPrimitive.Resistor,"supply","sense",family==InstrumentedFamily.NtcThermistor?10000:1000,-.02,.025);
                b.Instrumented("sensor",e,.03,.025,AssemblyRecipeBuilder.Links("1","sense","2","0"));
                return b.Build(1e-4,.02);
            }
            if(e.Photodiode!=null)
            {
                b.Node("bias",5).Node("anode");
                b.Source("bias-driver","bias",5,-.05,.025);
                b.Instrumented("photo",e,0,.025,AssemblyRecipeBuilder.Links("A","anode","K","bias"),AssemblyRecipeBuilder.Pulse(0,1e-5,.0001,.0007));
                b.Primitive("transimpedance",AssemblyPrimitive.Resistor,"anode","0",100000,.05,.025);
                return b.Build(1e-6,.001);
            }
            if(e.Hall!=null) return SupplyConnectorRegulatorHall();
            if(e.Connector!=null)
            {
                b.Node("source",5);
                b.Source("driver","source",5,-.07,0);
                var links=new Dictionary<string,string>();
                for(int index=1;index<=e.Connector.Paths.Count;index++)
                {
                    string node="load"+index;
                    b.Node(node);
                    links.Add("P"+index+".A","source");
                    links.Add("P"+index+".B",node);
                    b.Primitive("load"+index,AssemblyPrimitive.Resistor,node,"0",10*index,.06,(index-2)*.025);
                }
                b.Instrumented("connector",e,0,0,links,AssemblyRecipeBuilder.Pulse(0,e.Model["fullEngagement"],.002,.012,.001));
                return b.Build(1e-4,.02);
            }
            if(e.Regulator!=null)
            {
                b.Node("input",5).Node("output");
                b.Source("driver","input",5,-.06,0);
                b.Instrumented("regulator",e,0,0,AssemblyRecipeBuilder.Links("IN","input","GND","0","OUT","output"));
                b.Primitive("reservoir",AssemblyPrimitive.Capacitor,"output","0",1e-4,.045,-.025);
                b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",33,.045,.025);
                return b.Build(1e-5,.005);
            }
            if(e.Buck!=null)
            {
                b.Node("input",12).Node("output");
                b.Source("regenerative-driver","input",12,-.06,0,.01);
                b.Instrumented("buck",e,0,0,AssemblyRecipeBuilder.Links("VIN","input","GND","0","VOUT","output","EN","input"));
                b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",33,.06,0);
                return b.Build(1e-6,.002);
            }
            bool instrumentation=family==InstrumentedFamily.InstrumentationAmplifier;
            b.Node("positive",5).Node("negative",-5).Node("input",.001).Node("plus",.001).Node("minus").Node("output");
            b.Source("positive-driver","positive",5,-.085,.04);
            b.Source("negative-driver","negative",-5,-.085,-.04);
            b.Source("signal-driver","input",.001,-.085,0,1,AssemblyRecipeBuilder.Pulse(.001,.01,instrumentation?.0001:2e-7,instrumentation?.0007:1.5e-6));
            b.Primitive("source-resistor",AssemblyPrimitive.Resistor,"input","plus",100,-.04,0);
            var amplifierPins=AssemblyRecipeBuilder.Links("IN+","plus","IN-","minus","V-","negative","OUT","output","V+","positive");
            if(instrumentation)
            {
                b.Node("rg1",.001).Node("rg2");
                amplifierPins.Add("RG1","rg1");
                amplifierPins.Add("RG2","rg2");
                amplifierPins.Add("REF","0");
                b.Primitive("actual-gain-resistor",AssemblyPrimitive.Resistor,"rg1","rg2",5000,0,-.04);
                b.Primitive("minus-source-resistor",AssemblyPrimitive.Resistor,"minus","0",100,-.04,-.025);
            }
            else
            {
                b.Primitive("actual-feedback",AssemblyPrimitive.Resistor,"output","minus",1000,0,.04);
                b.Primitive("feedback-bottom",AssemblyPrimitive.Resistor,"minus","0",1000,-.04,-.025);
            }
            b.Instrumented("amplifier",e,0,0,amplifierPins);
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",1000,.055,.025);
            b.Primitive("load-cap",AssemblyPrimitive.Capacitor,"output","0",instrumentation?1e-8:1e-11,.055,-.025);
            return b.Build(instrumentation?1e-6:2e-9,instrumentation?.001:2e-6);
        }
        public static PhysicalAssemblyDocument Coupled(CoupledDeviceFamily family)
        {
            var b=new AssemblyRecipeBuilder("assembly."+family);
            double supply=family==CoupledDeviceFamily.Relay||family==CoupledDeviceFamily.Scr||family==CoupledDeviceFamily.Triac?12:family==CoupledDeviceFamily.Diac?40:5;
            b.Node("supply",supply);
            b.Source("supply-driver","supply",supply,-.075,.025,.1,family==CoupledDeviceFamily.Diac?AssemblyRecipeBuilder.Pulse(0,40,0,.0015):family==CoupledDeviceFamily.Relay?AssemblyRecipeBuilder.Pulse(0,12,0,.02):null);
            if(family==CoupledDeviceFamily.Relay)
            {
                b.Node("coil",12).Node("common",5).Node("no").Node("nc");
                b.Primitive("coil-ballast",AssemblyPrimitive.Resistor,"supply","coil",10,-.04,.025);
                b.Source("contact-driver","common",5,-.075,-.025);
                b.Coupled("relay",family,0,0,AssemblyRecipeBuilder.Links("coil+","coil","coil-","0","COM","common","NC","nc","NO","no"));
                b.Primitive("NO-load",AssemblyPrimitive.Resistor,"no","0",100,.06,.025);
                b.Primitive("NC-load",AssemblyPrimitive.Resistor,"nc","0",100,.06,-.025);
                return b.Build(2e-5,.03);
            }
            b.Node("terminal",family==CoupledDeviceFamily.PhototransistorOptocoupler?1.3:0);
            b.Primitive("ballast",AssemblyPrimitive.Resistor,"supply","terminal",family==CoupledDeviceFamily.Fuse?1:470,-.035,.025);
            if(family==CoupledDeviceFamily.Fuse) b.Coupled("device",family,.02,.025,AssemblyRecipeBuilder.Links("1","terminal","2","0"));
            else if(family==CoupledDeviceFamily.PhototransistorOptocoupler)
            {
                b.Node("collector",5);
                b.Primitive("pullup",AssemblyPrimitive.Resistor,"supply","collector",4700,.025,-.025);
                b.Coupled("device",family,.02,.025,AssemblyRecipeBuilder.Links("A","terminal","K","0","C","collector","E","0"));
            }
            else if(family==CoupledDeviceFamily.Diac) b.Coupled("device",family,.02,.025,AssemblyRecipeBuilder.Links("T1","0","T2","terminal"));
            else
            {
                b.Node("gate-source",3).Node("gate");
                b.Source("gate-driver","gate-source",3,-.075,-.025,.1,AssemblyRecipeBuilder.Pulse(0,3,0,.0005));
                b.Primitive("gate-resistor",AssemblyPrimitive.Resistor,"gate-source","gate",470,-.035,-.025);
                var pins=family==CoupledDeviceFamily.Scr?AssemblyRecipeBuilder.Links("G","gate","A","terminal","K","0"):AssemblyRecipeBuilder.Links("G","gate","MT1","0","MT2","terminal");
                b.Coupled("device",family,.02,.025,pins);
            }
            return b.Build(1e-6,.002);
        }
    }
}
