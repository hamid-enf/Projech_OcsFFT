using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PhotovoltaicRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent finite-carrier illuminated junction");
        public static AssemblyAnalogConstruction Construction() => Construction(PhotovoltaicDesign.Educational());
        public static AssemblyAnalogConstruction Construction(PhotovoltaicDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),r=d.V("leadRadius");
            var pins=new[] {
                new AssemblyAnalogPin("P",new IsolatedPackagePoint(-l*.5,0,-h*.2),new IsolatedPackagePoint(-l*.5-reach,0,-h*.2),r),
                new AssemblyAnalogPin("N",new IsolatedPackagePoint(l*.5,0,-h*.2),new IsolatedPackagePoint(l*.5+reach,0,-h*.2),r)
            };
            var package=new AssemblyAnalogEnvelope("educational.planar.photovoltaic",l,w,h,"Assumed windowed encapsulation and explanatory silicon active layer","Assumed fixed metal leads",Evidence("Independent planar optical-window package, P cathode/N anode, not commercial pin numbering"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.PhotovoltaicJunction,package,photovoltaic:d.Model);
        }
        public static PhysicalAssemblyDocument Create(PhotovoltaicDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0),new AssemblyNode("junction-output",d.V("initialVolts"))};
            var parts=new List<AssemblyComponent>();
            var ambient=Environment(d);
            bool biased=d.Experiment==PhotovoltaicExperiment.ReverseBiasedDetector||d.Experiment==PhotovoltaicExperiment.BiasStep;
            if(biased)
            {
                nodes.Add(new AssemblyNode("bias",0));
                parts.Add(new AssemblyComponent("bias-source",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Finite reverse bias source support")),d.V("sourceOhms"),.015,.006,.006,null,null,Bias(d),ambient,new AssemblyPose(-.1,.04,0,0),AssemblyRecipeBuilder.Links("P","bias","N","0")));
                parts.Add(new AssemblyComponent("bias-ballast",AssemblyPrimitive.Resistor,d.Scalar("biasOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(-.04,.04,0,0),AssemblyRecipeBuilder.Links("P","bias","N","junction-output")));
            }
            parts.Add(new AssemblyComponent("load",AssemblyPrimitive.Resistor,d.Scalar("loadOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,.04,0,0),AssemblyRecipeBuilder.Links("P","junction-output","N","0")));
            parts.Add(new AssemblyComponent("output-field",AssemblyPrimitive.Capacitor,d.Scalar("outputFarads","value","F"),.1,.012,.006,.006,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,-.04,0,0),AssemblyRecipeBuilder.Links("P","junction-output","N","0")));
            parts.Add(new AssemblyComponent("photovoltaic",null,null,.1,.015,.012,.003,null,null,Light(d),ambient,new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","junction-output","N","0"),analog:Construction(d)));
            if(d.Experiment==PhotovoltaicExperiment.LoadStep)
                parts.Add(new AssemblyComponent("load-step",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Finite Thevenin load branch; zero-EMF plateau draws resistive load, nonzero plateau can exchange signed energy")),d.V("switchedLoadOhms"),.015,.006,.006,null,null,Program(d,-.3,0,-.3,"Finite load-branch EMF program"),ambient,new AssemblyPose(.12,0,0,0),AssemblyRecipeBuilder.Links("P","junction-output","N","0")));
            return new PhysicalAssemblyDocument("actual.finite-carrier.photovoltaic."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Light(PhotovoltaicDesign d)
        {
            if(d.Experiment==PhotovoltaicExperiment.LightStartup) return Program(d,0,d.V("irradiance"),d.V("irradiance"),"Actual incident irradiance startup W/m2");
            if(d.Experiment==PhotovoltaicExperiment.LightPulse) return Program(d,d.V("irradiance"),d.V("afterIrradiance"),d.V("irradiance"),"Actual incident irradiance pulse W/m2");
            if(d.Experiment==PhotovoltaicExperiment.DarkRecovery) return Program(d,d.V("irradiance"),0,0,"Actual incident light removal W/m2");
            return AssemblyDrive.Constant(d.V("irradiance"));
        }
        public static AssemblyDrive Bias(PhotovoltaicDesign d)
            => d.Experiment==PhotovoltaicExperiment.BiasStep?Program(d,d.V("sourceVolts"),d.V("afterVolts"),d.V("sourceVolts"),"Actual finite reverse bias program V"):AssemblyDrive.Constant(d.V("sourceVolts"));
        public static AssemblyDrive Environment(PhotovoltaicDesign d)
            => d.Experiment==PhotovoltaicExperiment.AmbientPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Actual prescribed chamber pulse K"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(PhotovoltaicDesign d,double before,double during,double after,string text)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(text)));
    }
}
