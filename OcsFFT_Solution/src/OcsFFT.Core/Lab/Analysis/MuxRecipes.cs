using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class MuxRecipes
    {
        private static Provenance Evidence(string meaning) => new Provenance(SourceKind.UserDefined,meaning+"; actual educational mux circuit, no commercial PN profile");
        public static AssemblyAnalogConstruction Construction() => Construction(MuxDesign.Educational());
        public static AssemblyAnalogConstruction Construction(MuxDesign d)
        {
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),radius=d.V("leadRadius");
            string[] left={"VDD","EN","S0","S1","VSS"},right={"X0","X1","X2","X3","COM"};
            var pins=new List<AssemblyAnalogPin>();
            for(int i=0;i<5;i++)
            {
                double x=(i-2)*l*.18;
                pins.Add(new AssemblyAnalogPin(left[i],new IsolatedPackagePoint(x,-w*.5,0),new IsolatedPackagePoint(x,-w*.5-reach,-h*.4),radius));
                pins.Add(new AssemblyAnalogPin(right[4-i],new IsolatedPackagePoint(x,w*.5,0),new IsolatedPackagePoint(x,w*.5+reach,-h*.4),radius));
            }
            var package=new AssemblyAnalogEnvelope("educational.ten-pin.analog-mux",l,w,h,"Assumed molded insulating body and explanatory gate/channel die","Assumed fixed copper-alloy terminals",
                Evidence("Independent fixed ten-pin geometry; educational labels, not a numbered manufacturer pinout or die layout"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.AnalogMultiplexer,package,multiplexer:d.Model);
        }
        public static PhysicalAssemblyDocument Create(MuxDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0),new AssemblyNode("supply",d.V("supplyVolts")),new AssemblyNode("enable",0),new AssemblyNode("s0",0),new AssemblyNode("s1",0),new AssemblyNode("common",d.V("initialCommonVolts"))};
            var parts=new List<AssemblyComponent>();
            void Source(string id,string node,AssemblyDrive drive,string ohms,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite mux circuit EMF support")),d.V(ohms),.013,.005,.005,null,null,
                    drive,Environment(d),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",node,"N","0")));
            }
            void Passive(string id,AssemblyPrimitive kind,string p,string n,string key,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,kind,d.Scalar(key,"value",kind==AssemblyPrimitive.Resistor?"ohm":"F"),.1,.013,.005,.005,null,null,
                    AssemblyDrive.Constant(0),Environment(d),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            Source("supply-source","supply",Supply(d),"sourceOhms",-.16,.1);
            Source("enable-source","enable",Enable(d),"logicOhms",-.16,.04);
            Source("s0-source","s0",Select(d,0),"logicOhms",-.16,-.02);
            Source("s1-source","s1",Select(d,1),"logicOhms",-.16,-.08);
            for(int i=0;i<4;i++)
            {
                string key="x"+i+"Volts",node="x"+i;
                nodes.Add(new AssemblyNode(node,d.V(key)));
                Source("signal-source-"+i,node,AssemblyDrive.Constant(d.V(key)),"signalOhms",.14,(i-1.5)*.05);
            }
            Passive("load",AssemblyPrimitive.Resistor,"common","0","loadOhms",.08,-.12);
            Passive("hold-field",AssemblyPrimitive.Capacitor,"common","0","holdFarads",.02,-.12);
            Passive("supply-reservoir",AssemblyPrimitive.Capacitor,"supply","0","reservoirFarads",-.08,.12);
            if(d.Experiment==MuxExperiment.ReverseFlow) Source("common-source","common",AssemblyDrive.Constant(d.V("commonSourceVolts")),"commonSourceOhms",.14,-.12);
            parts.Add(new AssemblyComponent("mux",null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),Environment(d),new AssemblyPose(0,0,0,0),
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","EN","enable","S0","s0","S1","s1","X0","x0","X1","x1","X2","x2","X3","x3","COM","common"),analog:Construction(d)));
            return new PhysicalAssemblyDocument("actual.finite-gate-mux."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Supply(MuxDesign d)
        {
            if(d.Experiment!=MuxExperiment.SupplyDip) return AssemblyDrive.Constant(d.V("supplyVolts"));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("supplyVolts"),new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),d.V("dipVolts")),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),d.V("supplyVolts"))},Evidence("Actual finite source brownout and recovery; gate fields are not forcibly reset")));
        }
        public static AssemblyDrive Enable(MuxDesign d)
        {
            if(d.Experiment!=MuxExperiment.EnableCycle&&d.Experiment!=MuxExperiment.HighImpedanceHold) return AssemblyDrive.Constant(d.V("supplyVolts"));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("supplyVolts"),new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),0),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),d.V("supplyVolts"))},Evidence("Actual finite EN source disable/restore; residual gate charge remains solved")));
        }
        public static AssemblyDrive Select(MuxDesign d,int bit)
        {
            if(bit<0||bit>1) throw new ArgumentException("Exact select bit zero or one required.");
            var edges=new List<AssemblyDriveEdge>();
            for(int index=1;index*d.V("dwellSeconds")<d.Duration;index++)
                edges.Add(new AssemblyDriveEdge(index*d.V("dwellSeconds"),((index>>bit)&1)!=0?d.V("supplyVolts"):0));
            return new AssemblyDrive(new AssemblyDriveTimeline(0,edges,Evidence("Actual S"+bit+" finite-source select program; no bus voltage or ideal channel output imposed")));
        }
        public static AssemblyDrive Environment(MuxDesign d)
        {
            if(d.Experiment!=MuxExperiment.AmbientPulse) return AssemblyDrive.Constant(d.V("ambientKelvin"));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("ambientKelvin"),new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),d.V("pulseKelvin")),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),d.V("ambientKelvin"))},Evidence("Actual prescribed ambient energy program, not invented switch heating")));
        }
    }
}
