using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ShuntReferenceRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent avalanche-shunt reference");
        public static AssemblyAnalogConstruction Construction() => Construction(ShuntReferenceDesign.Educational());
        public static AssemblyAnalogConstruction Construction(ShuntReferenceDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),r=d.V("leadRadius");
            var pins=new[] {
                new AssemblyAnalogPin("P",new IsolatedPackagePoint(-l*.5,0,0),new IsolatedPackagePoint(-l*.5-reach,0,-h*.2),r),
                new AssemblyAnalogPin("N",new IsolatedPackagePoint(l*.5,0,0),new IsolatedPackagePoint(l*.5+reach,0,-h*.2),r)
            };
            var package=new AssemblyAnalogEnvelope("educational.axial.avalanche-reference",l,w,h,"Assumed encapsulated silicon junction body","Assumed fixed metal leads",Evidence("Independent axial two-pin cathode stripe and explanatory junction section, not commercial numbered pinout"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.AvalancheShuntReference,package,shuntReference:d.Model);
        }
        public static PhysicalAssemblyDocument Create(ShuntReferenceDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new[] {new AssemblyNode("0",0),new AssemblyNode("input",0),new AssemblyNode("reference",d.V("initialVolts"))};
            var parts=new List<AssemblyComponent>();
            var ambient=Environment(d);
            parts.Add(new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite source electrical support")),d.V("sourceOhms"),.015,.006,.006,null,null,Source(d),ambient,new AssemblyPose(-.1,.04,0,0),AssemblyRecipeBuilder.Links("P","input","N","0")));
            parts.Add(new AssemblyComponent("ballast",AssemblyPrimitive.Resistor,d.Scalar("biasOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(-.04,.04,0,0),AssemblyRecipeBuilder.Links("P","input","N","reference")));
            parts.Add(new AssemblyComponent("load",AssemblyPrimitive.Resistor,d.Scalar("loadOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,.04,0,0),AssemblyRecipeBuilder.Links("P","reference","N","0")));
            parts.Add(new AssemblyComponent("output-field",AssemblyPrimitive.Capacitor,d.Scalar("outputFarads","value","F"),.1,.012,.006,.006,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,-.04,0,0),AssemblyRecipeBuilder.Links("P","reference","N","0")));
            parts.Add(new AssemblyComponent("reference",null,null,.1,.008,.003,.003,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","reference","N","0"),analog:Construction(d)));
            if(d.Experiment==ShuntReferenceExperiment.LoadStep)
                parts.Add(new AssemblyComponent("load-step",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Finite Thevenin load branch; prescribed EMF can exchange signed energy")),d.V("switchedLoadOhms"),.015,.006,.006,null,null,Program(d,d.Model.V("kneeVolts"),0,d.Model.V("kneeVolts"),"Actual finite Thevenin load EMF step, not an ideal disconnected resistor"),ambient,new AssemblyPose(.12,0,0,0),AssemblyRecipeBuilder.Links("P","reference","N","0")));
            return new PhysicalAssemblyDocument("actual.depletion.shunt-reference."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Source(ShuntReferenceDesign d)
        {
            if(d.Experiment==ShuntReferenceExperiment.LineStep||d.Experiment==ShuntReferenceExperiment.ReverseForward)
                return Program(d,d.V("sourceVolts"),d.V("afterVolts"),d.V("sourceVolts"),"Actual finite source line/reversal program");
            if(d.Experiment==ShuntReferenceExperiment.Startup) return Program(d,0,d.V("sourceVolts"),d.V("sourceVolts"),"Actual source startup, not forced reference output");
            return AssemblyDrive.Constant(d.V("sourceVolts"));
        }
        public static AssemblyDrive Environment(ShuntReferenceDesign d)
            => d.Experiment==ShuntReferenceExperiment.AmbientPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Actual prescribed chamber pulse"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(ShuntReferenceDesign d,double before,double during,double after,string text)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(text)));
    }
}
