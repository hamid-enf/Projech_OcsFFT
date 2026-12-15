using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PiezoelectricRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent reciprocal piezoelectric fixture");
        public static AssemblyAnalogConstruction Construction() => Construction(PiezoelectricDesign.Educational());
        public static AssemblyAnalogConstruction Construction(PiezoelectricDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),r=d.V("leadRadius");
            var pins=new[] {
                new AssemblyAnalogPin("P",new IsolatedPackagePoint(-l*.45,-w*.25,0),new IsolatedPackagePoint(-l*.45-reach,-w*.25,0),r),
                new AssemblyAnalogPin("N",new IsolatedPackagePoint(-l*.45,w*.25,0),new IsolatedPackagePoint(-l*.45-reach,w*.25,0),r)
            };
            var package=new AssemblyAnalogEnvelope("educational.clamped.piezoelectric",l,w,h,"Assumed fixed clamp and explanatory laminated ceramic/metal blade","Assumed fixed electrical leads at the clamp",Evidence("Independent two-terminal bender; no CAD-derived coupling, poling field, layer count or manufacturer pinout"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.PiezoelectricTransducer,package,piezoelectric:d.Model);
        }
        public static PhysicalAssemblyDocument Create(PiezoelectricDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0),new AssemblyNode("piezo-output",d.V("initialVolts"))};
            var parts=new List<AssemblyComponent>();
            var ambient=Environment(d);
            bool passive=d.Experiment==PiezoelectricExperiment.ForceSensor||d.Experiment==PiezoelectricExperiment.ForcePulse||d.Experiment==PiezoelectricExperiment.FreeRingdown||d.Experiment==PiezoelectricExperiment.DielectricRecovery;
            if(!passive)
            {
                nodes.Add(new AssemblyNode("drive",0));
                parts.Add(new AssemblyComponent("drive",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",1000,Evidence("Actual finite electrical source support")),d.V("sourceOhms"),.015,.006,.006,null,null,Voltage(d),ambient,new AssemblyPose(-.1,.04,0,0),AssemblyRecipeBuilder.Links("P","drive","N","0")));
                parts.Add(new AssemblyComponent("ballast",AssemblyPrimitive.Resistor,d.Scalar("ballastOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(-.04,.04,0,0),AssemblyRecipeBuilder.Links("P","drive","N","piezo-output")));
            }
            parts.Add(new AssemblyComponent("piezo",null,null,.1,.03,.01,.002,null,null,Force(d),ambient,new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","piezo-output","N","0"),analog:Construction(d)));
            parts.Add(new AssemblyComponent("load",AssemblyPrimitive.Resistor,d.Scalar("loadOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,.04,0,0),AssemblyRecipeBuilder.Links("P","piezo-output","N","0")));
            parts.Add(new AssemblyComponent("output-field",AssemblyPrimitive.Capacitor,d.Scalar("outputFarads","value","F"),.1,.012,.006,.006,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,-.04,0,0),AssemblyRecipeBuilder.Links("P","piezo-output","N","0")));
            return new PhysicalAssemblyDocument("actual.reciprocal.piezoelectric."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Voltage(PiezoelectricDesign d)
        {
            if(d.Experiment==PiezoelectricExperiment.VoltageStartup) return Program(d,0,d.V("sourceVolts"),d.V("sourceVolts"),"Actual finite voltage-source startup");
            if(d.Experiment==PiezoelectricExperiment.VoltagePulse) return Program(d,0,d.V("sourceVolts"),0,"Actual finite voltage-source pulse");
            if(d.Experiment==PiezoelectricExperiment.VoltageReversal) return Program(d,d.V("sourceVolts"),d.V("afterVolts"),d.V("sourceVolts"),"Actual finite voltage-source reversal");
            return AssemblyDrive.Constant(d.V("sourceVolts"));
        }
        public static AssemblyDrive Force(PiezoelectricDesign d)
            => d.Experiment==PiezoelectricExperiment.ForcePulse?Program(d,d.V("loadForce"),d.V("afterForce"),d.V("loadForce"),"Actual prescribed opposing mechanical-force pulse N"):AssemblyDrive.Constant(d.V("loadForce"));
        public static AssemblyDrive Environment(PiezoelectricDesign d)
            => d.Experiment==PiezoelectricExperiment.AmbientPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Actual prescribed chamber pulse K"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(PiezoelectricDesign d,double before,double during,double after,string text)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(text)));
    }
}
