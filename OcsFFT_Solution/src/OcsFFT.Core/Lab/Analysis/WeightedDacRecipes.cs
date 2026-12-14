using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class WeightedDacRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent educational weighted DAC, not commercial pinout");
        public static AssemblyAnalogConstruction Construction() => Construction(WeightedDacDesign.Educational());
        public static AssemblyAnalogConstruction Construction(WeightedDacDesign d)
        {
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),radius=d.V("leadRadius");
            var pins=new List<AssemblyAnalogPin>();
            string[] left={"VDD","EN","D0","D1","VSS"},right={"D2","D3","VREF","OUT"};
            for(int i=0;i<left.Length;i++)
            {
                double x=(i-2)*l*.18;
                pins.Add(new AssemblyAnalogPin(left[i],new IsolatedPackagePoint(x,-w*.5,0),new IsolatedPackagePoint(x,-w*.5-reach,-h*.4),radius));
            }
            for(int i=0;i<right.Length;i++)
            {
                double x=(i-1.5)*l*.22;
                pins.Add(new AssemblyAnalogPin(right[3-i],new IsolatedPackagePoint(x,w*.5,0),new IsolatedPackagePoint(x,w*.5+reach,-h*.4),radius));
            }
            var package=new AssemblyAnalogEnvelope("educational.nine-pin.weighted-dac",l,w,h,"Assumed insulating molded body","Assumed fixed copper-alloy leads",Evidence("Independent fixed asymmetric nine-pin geometry and explanatory resistor die"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.WeightedResistorDac,package,weightedDac:d.Model);
        }
        public static PhysicalAssemblyDocument Create(WeightedDacDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0),new AssemblyNode("supply",d.V("supplyVolts")),new AssemblyNode("enable",d.V("supplyVolts")),new AssemblyNode("reference",d.V("referenceVolts")),new AssemblyNode("output",d.V("initialOutputVolts"))};
            var parts=new List<AssemblyComponent>();
            void Source(string id,string node,AssemblyDrive drive,string ohms,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite DAC circuit EMF support")),d.V(ohms),.013,.005,.005,null,null,drive,Environment(d),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",node,"N","0")));
            }
            void Passive(string id,AssemblyPrimitive kind,string p,string key,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,kind,d.Scalar(key,"value",kind==AssemblyPrimitive.Resistor?"ohm":"F"),.1,.013,.005,.005,null,null,AssemblyDrive.Constant(0),Environment(d),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N","0")));
            }
            Source("supply-source","supply",Supply(d),"sourceOhms",-.14,.1);
            Source("reference-source","reference",AssemblyDrive.Constant(d.V("referenceVolts")),"referenceOhms",.14,.1);
            Source("enable-source","enable",Enable(d),"logicOhms",-.14,.05);
            for(int bit=0;bit<4;bit++)
            {
                string node="d"+bit;
                nodes.Add(new AssemblyNode(node,(Code(d,0)&(1<<bit))!=0?d.V("supplyVolts"):0));
                Source("data-source-"+bit,node,Data(d,bit),"logicOhms",-.14,-.01-bit*.035);
            }
            Passive("load",AssemblyPrimitive.Resistor,"output","loadOhms",.14,-.02);
            Passive("output-field",AssemblyPrimitive.Capacitor,"output","outputFarads",.14,-.07);
            Passive("supply-field",AssemblyPrimitive.Capacitor,"supply","reservoirFarads",-.05,.12);
            Passive("reference-field",AssemblyPrimitive.Capacitor,"reference","referenceFarads",.06,.12);
            parts.Add(new AssemblyComponent("dac",null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),Environment(d),new AssemblyPose(0,0,0,0),
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","EN","enable","D0","d0","D1","d1","D2","d2","D3","d3","VREF","reference","OUT","output"),analog:Construction(d)));
            return new PhysicalAssemblyDocument("actual.five-gate.weighted-dac."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static int Code(WeightedDacDesign d,int dwell)
        {
            if(dwell<0) throw new ArgumentException("Nonnegative actual code dwell required.");
            return d.Experiment==WeightedDacExperiment.MajorCarry?(dwell%2==0?7:8):dwell%16;
        }
        public static AssemblyDrive Data(WeightedDacDesign d,int bit)
        {
            if(bit<0||bit>3) throw new ArgumentException("Actual bit index zero through three required.");
            var edges=new List<AssemblyDriveEdge>();
            double initial=(Code(d,0)&(1<<bit))!=0?d.V("supplyVolts"):0,prior=initial;
            for(int dwell=1;dwell*d.V("dwellSeconds")<d.Duration;dwell++)
            {
                double value=(Code(d,dwell)&(1<<bit))!=0?d.V("supplyVolts"):0;
                if(value!=prior) edges.Add(new AssemblyDriveEdge(dwell*d.V("dwellSeconds"),value));
                prior=value;
            }
            return edges.Count==0?AssemblyDrive.Constant(initial):new AssemblyDrive(new AssemblyDriveTimeline(initial,edges,Evidence("Actual binary code EMF edges through finite per-bit source R; gate fields share common solve")));
        }
        public static AssemblyDrive Enable(WeightedDacDesign d)
        {
            if(d.Experiment!=WeightedDacExperiment.EnableCycle) return AssemblyDrive.Constant(d.V("supplyVolts"));
            return Program(d,d.V("supplyVolts"),0,d.V("supplyVolts"),"Actual enable source cycle; fifth gate discharges finitely");
        }
        public static AssemblyDrive Supply(WeightedDacDesign d) => d.Experiment==WeightedDacExperiment.SupplyDip?Program(d,d.V("supplyVolts"),d.V("dipVolts"),d.V("supplyVolts"),"Actual supply dip; weighted paths follow gate fields, not forced reset"):AssemblyDrive.Constant(d.V("supplyVolts"));
        public static AssemblyDrive Environment(WeightedDacDesign d) => d.Experiment==WeightedDacExperiment.AmbientPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Actual prescribed chamber pulse"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(WeightedDacDesign d,double before,double during,double after,string meaning)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(meaning)));
    }
}
