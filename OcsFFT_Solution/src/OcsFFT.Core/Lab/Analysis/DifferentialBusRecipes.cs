using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DifferentialBusRecipes
    {
        private static Provenance Evidence(string meaning) => new Provenance(SourceKind.UserDefined,meaning+"; explicit educational bus, no manufacturer or standard certification");
        public static AssemblyAnalogConstruction Construction() => Construction(DifferentialBusDesign.Educational(),false);
        public static AssemblyAnalogConstruction Construction(DifferentialBusDesign design,bool remote)
        {
            double l=design.V("bodyLength"),w=design.V("bodyWidth"),h=design.V("bodyHeight"),reach=design.V("leadReach"),radius=design.V("leadRadius");
            var pins=new List<AssemblyAnalogPin>();
            string[] left={"RO","REN","DE","D"},right={"VDD","B","A","VSS"};
            for(int index=0;index<4;index++)
            {
                double x=(index-1.5)*l*.23;
                pins.Add(new AssemblyAnalogPin(left[index],new IsolatedPackagePoint(x,-w*.5,0),new IsolatedPackagePoint(x,-w*.5-reach,-h*.4),radius));
                pins.Add(new AssemblyAnalogPin(right[3-index],new IsolatedPackagePoint(x,w*.5,0),new IsolatedPackagePoint(x,w*.5+reach,-h*.4),radius));
            }
            var package=new AssemblyAnalogEnvelope("educational.differential-link.eight-pin",l,w,h,"Assumed fixed molded insulating body with explanatory die","Assumed fixed copper-alloy terminals",
                Evidence("Independent eight-pin geometry and educational lead order; not numbered commercial pinout/CAD"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.DifferentialTransceiver,package,differentialLink:remote?design.Remote:design.Local);
        }
        public static PhysicalAssemblyDocument Create(DifferentialBusDesign design,bool single=false)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var b=new BusBuilder(design);
            b.Node("local-supply",design.V("supplyVolts"));
            b.Node("local-field",design.V("supplyVolts"));
            b.Node("local-data");
            b.Node("local-enable");
            b.Node("local-receiver-enable");
            b.Node("local-ro");
            b.Node("a-local");
            b.Node("b-local");
            b.Source("local-supply-source","local-supply","0",AssemblyDrive.Constant(design.V("supplyVolts")),"supplyOhms",-.17,.11);
            b.Passive("local-input-esr",AssemblyPrimitive.Resistor,"local-supply","local-field","inputEsr",-.13,.10);
            b.Passive("local-input-cap",AssemblyPrimitive.Capacitor,"local-field","0","inputDecoupling",-.13,.06);
            b.Source("local-data-source","local-data","0",Data(design,false),"logicOhms",-.18,-.01);
            b.Source("local-enable-source","local-enable","0",Enable(design,false),"logicOhms",-.18,-.05);
            b.Source("local-ren-source","local-receiver-enable","0",AssemblyDrive.Constant(0),"logicOhms",-.18,-.09);
            b.Passive("local-ro-load",AssemblyPrimitive.Resistor,"local-ro","0","receiverLoad",-.08,-.07);
            if(design.V("receiverFarads")>0) b.Passive("local-ro-cap",AssemblyPrimitive.Capacitor,"local-ro","0","receiverFarads",-.08,-.10);
            b.Analog("local-link",Construction(design,false),-.075,0,AssemblyRecipeBuilder.Links("VDD","local-supply","VSS","0","D","local-data","DE","local-enable","REN","local-receiver-enable","A","a-local","B","b-local","RO","local-ro"));
            if(single)
            {
                b.Passive("termination",AssemblyPrimitive.Resistor,"a-local","b-local","terminationOhms",.02,.035);
                b.Passive("differential-cap",AssemblyPrimitive.Capacitor,"a-local","b-local","differentialFarads",.02,-.035);
                return b.Finish();
            }
            double offset=design.Experiment==DifferentialBusExperiment.GroundOffset?design.V("groundOffsetVolts"):0;
            b.Node("remote-return",offset);
            b.Node("remote-supply",design.V("supplyVolts")+offset);
            b.Node("remote-field",design.V("supplyVolts")+offset);
            b.Node("remote-data",offset);
            b.Node("remote-enable",offset);
            b.Node("remote-receiver-enable",offset);
            b.Node("remote-ro",offset);
            b.Node("a-remote");
            b.Node("b-remote");
            b.Source("return-offset-source","remote-return","0",AssemblyDrive.Constant(offset),"returnOhms",.17,-.12);
            b.Source("remote-supply-source","remote-supply","remote-return",AssemblyDrive.Constant(design.V("supplyVolts")),"supplyOhms",.18,.11);
            b.Source("remote-data-source","remote-data","remote-return",Data(design,true),"logicOhms",.18,-.01);
            b.Source("remote-enable-source","remote-enable","remote-return",Enable(design,true),"logicOhms",.18,-.05);
            b.Source("remote-ren-source","remote-receiver-enable","remote-return",AssemblyDrive.Constant(0),"logicOhms",.18,-.09);
            b.Passive("remote-input-esr",AssemblyPrimitive.Resistor,"remote-supply","remote-field","inputEsr",.13,.10);
            b.Passive("remote-input-cap",AssemblyPrimitive.Capacitor,"remote-field","remote-return","inputDecoupling",.13,.06);
            b.Passive("remote-ro-load",AssemblyPrimitive.Resistor,"remote-ro","remote-return","receiverLoad",.09,-.07);
            if(design.V("receiverFarads")>0) b.Passive("remote-ro-cap",AssemblyPrimitive.Capacitor,"remote-ro","remote-return","receiverFarads",.09,-.10);
            b.Analog("remote-link",Construction(design,true),.075,0,AssemblyRecipeBuilder.Links("VDD","remote-supply","VSS","remote-return","D","remote-data","DE","remote-enable","REN","remote-receiver-enable","A","a-remote","B","b-remote","RO","remote-ro"));
            b.Conductor("conductor-a","a-local","a-remote",0,.045);
            b.Conductor("conductor-b","b-local","b-remote",0,-.045);
            foreach(bool far in new[] {false,true})
            {
                string suffix=far?"remote":"local",reference=far?"remote-return":"0";
                b.Passive("cable-a-"+suffix,AssemblyPrimitive.Capacitor,"a-"+suffix,reference,"conductorFarads",far?.04:-.04,.10);
                b.Passive("cable-b-"+suffix,AssemblyPrimitive.Capacitor,"b-"+suffix,reference,"conductorFarads",far?.04:-.04,-.10);
            }
            b.Passive("differential-cap",AssemblyPrimitive.Capacitor,"a-remote","b-remote","differentialFarads",.04,.055);
            if(design.Experiment!=DifferentialBusExperiment.OpenTermination)
                b.Passive("termination",AssemblyPrimitive.Resistor,"a-remote","b-remote","terminationOhms",.04,-.055);
            if(design.Experiment==DifferentialBusExperiment.BiasedIdle)
            {
                b.Passive("bias-high",AssemblyPrimitive.Resistor,"remote-supply","a-remote","idleBiasOhms",.125,.04);
                b.Passive("bias-low",AssemblyPrimitive.Resistor,"b-remote","remote-return","idleBiasOhms",.125,-.04);
            }
            return b.Finish();
        }
        public static AssemblyDrive Data(DifferentialBusDesign design,bool remote)
        {
            double high=design.V("supplyVolts"),period=design.V("bitSeconds");
            var edges=new List<AssemblyDriveEdge>();
            int count=(int)Math.Ceiling(design.Duration/period);
            for(int index=1;index<count;index++)
            {
                bool highBit=(index&1)!=0;
                if(remote) highBit=!highBit;
                edges.Add(new AssemblyDriveEdge(index*period,highBit?high:0));
            }
            return new AssemblyDrive(new AssemblyDriveTimeline(remote?high:0,edges,Evidence("Actual finite per-board D source plateau sequence, no protocol decoding or bus waveform imposed")));
        }
        public static AssemblyDrive Enable(DifferentialBusDesign design,bool remote)
        {
            double high=design.V("supplyVolts"),on=design.Duration*design.V("eventFraction"),off=design.Duration*design.V("recoveryFraction");
            if(design.Experiment==DifferentialBusExperiment.BiasedIdle) return AssemblyDrive.Constant(0);
            if(design.Experiment==DifferentialBusExperiment.Contention) return AssemblyDrive.Constant(high);
            if(design.Experiment==DifferentialBusExperiment.Turnaround)
                return new AssemblyDrive(new AssemblyDriveTimeline(remote?0:high,new[] {new AssemblyDriveEdge(on,0),new AssemblyDriveEdge(off,remote?high:0)},Evidence("Explicit board handover with all-off gap; no arbitration or collision suppression")));
            if(design.Experiment==DifferentialBusExperiment.EnableCycle&&!remote)
                return new AssemblyDrive(new AssemblyDriveTimeline(high,new[] {new AssemblyDriveEdge(on,0),new AssemblyDriveEdge(off,high)},Evidence("Actual DE disable/re-enable program")));
            return AssemblyDrive.Constant(remote?0:high);
        }
        private sealed class BusBuilder
        {
            private readonly DifferentialBusDesign _design;
            private readonly List<AssemblyNode> _nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
            private readonly List<AssemblyComponent> _parts=new List<AssemblyComponent>();
            internal BusBuilder(DifferentialBusDesign design) {_design=design;}
            internal void Node(string id,double volts=0) => _nodes.Add(new AssemblyNode(id,volts));
            internal void Source(string id,string p,string n,AssemblyDrive drive,string ohms,double x,double y)
            {
                _parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite source voltage support")),_design.V(ohms),.012,.005,.005,null,null,
                    drive,AssemblyDrive.Constant(_design.V("ambientKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            internal void Passive(string id,AssemblyPrimitive kind,string p,string n,string key,double x,double y)
            {
                _parts.Add(new AssemblyComponent(id,kind,_design.Scalar(key,"value",kind==AssemblyPrimitive.Resistor?"ohm":"F"),.1,.012,.005,.005,null,null,
                    AssemblyDrive.Constant(0),AssemblyDrive.Constant(_design.V("ambientKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            internal void Conductor(string id,string p,string n,double x,double y)
            {
                bool inductive=_design.V("conductorHenries")>0;
                var value=_design.Scalar(inductive?"conductorHenries":"conductorOhms","value",inductive?"H":"ohm");
                _parts.Add(new AssemblyComponent(id,inductive?AssemblyPrimitive.Inductor:AssemblyPrimitive.Resistor,value,_design.V("conductorOhms"),.04,.004,.004,null,null,
                    AssemblyDrive.Constant(0),AssemblyDrive.Constant(_design.V("ambientKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            internal void Analog(string id,AssemblyAnalogConstruction construction,double x,double y,Dictionary<string,string> pins)
            {
                _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(_design.V("ambientKelvin")),new AssemblyPose(x,y,0,0),pins,analog:construction));
            }
            internal PhysicalAssemblyDocument Finish() => new PhysicalAssemblyDocument("actual.differential-bus."+_design.Experiment,_design.Step,_design.Duration,_nodes,_parts);
        }
    }
}
