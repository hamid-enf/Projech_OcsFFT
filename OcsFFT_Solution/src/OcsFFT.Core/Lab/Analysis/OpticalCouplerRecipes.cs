using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class OpticalCouplerRecipes
    {
        private static Provenance Evidence(string meaning) => new Provenance(SourceKind.UserDefined,meaning+"; educational actual circuit, no commercial isolator profile");
        public static AssemblyAnalogConstruction Construction() => Construction(OpticalCouplerDesign.Educational());
        public static AssemblyAnalogConstruction Construction(OpticalCouplerDesign design)
        {
            double l=design.V("bodyLength"),w=design.V("bodyWidth"),h=design.V("bodyHeight"),reach=design.V("leadReach"),radius=design.V("leadRadius");
            var pins=new List<AssemblyAnalogPin>();
            string[] names={"A","K","E","C"};
            for(int index=0;index<4;index++)
            {
                double x=(index%2==0?-.25:.25)*l,y=(index<2?-.5:.5)*w;
                pins.Add(new AssemblyAnalogPin(names[index],new IsolatedPackagePoint(x,y,0),new IsolatedPackagePoint(x,y+(index<2?-reach:reach),-h*.4),radius));
            }
            var package=new AssemblyAnalogEnvelope("educational.two-die.optical-four-pin",l,w,h,"Assumed opaque insulating optical enclosure; explanatory separate dies","Assumed fixed copper-alloy leads",
                Evidence("Independent fixed four-terminal package; die separation is explanatory, not a commercial numbered pinout or isolation clearance rating"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.OpticalCoupler,package,opticalCoupler:design.Model);
        }
        public static PhysicalAssemblyDocument Create(OpticalCouplerDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var nodes=new List<AssemblyNode> {
                new AssemblyNode("0",0),
                new AssemblyNode("input-supply",design.V("initialInputVolts")),
                new AssemblyNode("anode",0),
                new AssemblyNode("detector-return",0),
                new AssemblyNode("detector-supply",design.V("initialOutputSupplyVolts")),
                new AssemblyNode("collector",design.V("initialCollectorVolts"))
            };
            var parts=new List<AssemblyComponent>();
            void Passive(string id,AssemblyPrimitive kind,string p,string n,string key,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,kind,design.Scalar(key,"value",kind==AssemblyPrimitive.Resistor?"ohm":"F"),.1,.014,.005,.005,null,null,
                    AssemblyDrive.Constant(0),Environment(design),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            void Source(string id,string p,string n,AssemblyDrive drive,string ohms,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite optical circuit source voltage support")),design.V(ohms),.014,.005,.005,null,null,
                    drive,Environment(design),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            Source("led-source","input-supply","0",Input(design),"ledSourceOhms",-.13,.06);
            Source("detector-source","detector-supply","detector-return",Output(design),"outputSourceOhms",.13,.06);
            Source("barrier-offset-source","detector-return","0",Barrier(design),"returnSourceOhms",.10,-.10);
            Passive("led-limit",AssemblyPrimitive.Resistor,"input-supply","anode","ledLimitOhms",-.065,.04);
            Passive("input-reservoir",AssemblyPrimitive.Capacitor,"input-supply","0","inputReservoirFarads",-.13,-.025);
            Passive("detector-pullup",AssemblyPrimitive.Resistor,"detector-supply","collector","outputPullupOhms",.065,.04);
            Passive("detector-load",AssemblyPrimitive.Resistor,"collector","detector-return","outputShuntOhms",.085,-.025);
            Passive("detector-load-cap",AssemblyPrimitive.Capacitor,"collector","detector-return","outputLoadFarads",.13,-.025);
            Passive("detector-reservoir",AssemblyPrimitive.Capacitor,"detector-supply","detector-return","outputReservoirFarads",.17,.04);
            parts.Add(new AssemblyComponent("optical-link",null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),Environment(design),new AssemblyPose(0,0,0,0),
                AssemblyRecipeBuilder.Links("A","anode","K","0","C","collector","E","detector-return"),analog:Construction(design)));
            return new PhysicalAssemblyDocument("actual.optical-coupler."+design.Experiment,design.Step,design.Duration,nodes,parts);
        }
        public static AssemblyDrive Input(OpticalCouplerDesign design)
        {
            double volts=design.V("ledSupplyVolts"),start=design.Duration*design.V("eventFraction"),end=design.Duration*design.V("recoveryFraction");
            if(design.Experiment==OpticalCouplerExperiment.DarkDetector||design.Experiment==OpticalCouplerExperiment.PrechargedLight) return AssemblyDrive.Constant(0);
            if(design.Experiment==OpticalCouplerExperiment.ReverseLed) return AssemblyDrive.Constant(-Math.Min(volts,2));
            if(design.Experiment==OpticalCouplerExperiment.LedPulse)
                return new AssemblyDrive(new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(start,volts),new AssemblyDriveEdge(end,0)},Evidence("Actual LED finite-source pulse, not a forced optical waveform")));
            return new AssemblyDrive(new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(start,volts)},Evidence("Actual LED finite-source turn-on edge; real input reservoir and LED current remain solved")));
        }
        public static AssemblyDrive Output(OpticalCouplerDesign design)
            => AssemblyDrive.Constant(design.Experiment==OpticalCouplerExperiment.ReverseOutput?-design.V("outputSupplyVolts"):design.V("outputSupplyVolts"));
        public static AssemblyDrive Barrier(OpticalCouplerDesign design)
        {
            if(design.Experiment!=OpticalCouplerExperiment.BarrierStep) return AssemblyDrive.Constant(0);
            return new AssemblyDrive(new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(design.Duration*design.V("eventFraction"),design.V("barrierOffsetVolts")),new AssemblyDriveEdge(design.Duration*design.V("recoveryFraction"),0)},Evidence("Actual finite common-mode source across barrier; its source/series-R work remains explicit")));
        }
        public static AssemblyDrive Environment(OpticalCouplerDesign design)
        {
            double kelvin=design.V("ambientKelvin");
            if(design.Experiment!=OpticalCouplerExperiment.AmbientPulse) return AssemblyDrive.Constant(kelvin);
            return new AssemblyDrive(new AssemblyDriveTimeline(kelvin,new[] {new AssemblyDriveEdge(design.Duration*design.V("eventFraction"),design.V("pulseAmbientKelvin")),new AssemblyDriveEdge(design.Duration*design.V("recoveryFraction"),kelvin)},Evidence("Actual prescribed thermal chamber pulse; energy comes from ambient, not fabricated optical generation")));
        }
    }
}
