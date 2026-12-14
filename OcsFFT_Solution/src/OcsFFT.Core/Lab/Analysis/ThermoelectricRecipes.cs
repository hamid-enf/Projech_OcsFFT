using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ThermoelectricRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent reciprocal thermoelectric module");
        public static AssemblyAnalogConstruction Construction() => Construction(ThermoelectricDesign.Educational());
        public static AssemblyAnalogConstruction Construction(ThermoelectricDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),r=d.V("leadRadius");
            var pins=new[] {
                new AssemblyAnalogPin("P",new IsolatedPackagePoint(-l*.25,-w*.5,0),new IsolatedPackagePoint(-l*.25,-w*.5-reach,-h*.2),r),
                new AssemblyAnalogPin("N",new IsolatedPackagePoint(l*.25,-w*.5,0),new IsolatedPackagePoint(l*.25,-w*.5-reach,-h*.2),r)
            };
            var package=new AssemblyAnalogEnvelope("educational.ceramic.thermoelectric",l,w,h,"Assumed ceramic sandwich plates","Assumed copper electrical leads",Evidence("Fixed two-pin ceramic/leg package; leg count is explanatory"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.ThermoelectricModule,package,thermoelectric:d.Model);
        }
        public static PhysicalAssemblyDocument Create(ThermoelectricDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new[] {new AssemblyNode("0",0),new AssemblyNode("terminal",d.V("initialVolts"))};
            var parts=new List<AssemblyComponent>();
            var environment=Environment(d);
            bool generator=d.Experiment==ThermoelectricExperiment.Generation||d.Experiment==ThermoelectricExperiment.MatchedLoad||d.Experiment==ThermoelectricExperiment.InitialGradient;
            if(!generator)
                parts.Add(new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Finite actual source support")),d.V("sourceOhms"),.015,.006,.006,null,null,Source(d),environment,new AssemblyPose(-.065,0,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0")));
            parts.Add(new AssemblyComponent("load",AssemblyPrimitive.Resistor,d.Scalar("loadOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),environment,new AssemblyPose(.065,0,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0")));
            parts.Add(new AssemblyComponent("reservoir",AssemblyPrimitive.Capacitor,d.Scalar("reservoirFarads","value","F"),.1,.012,.006,.006,null,null,AssemblyDrive.Constant(0),environment,new AssemblyPose(.065,-.05,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0")));
            parts.Add(new AssemblyComponent("tec",null,null,.1,.025,.025,.004,null,null,AssemblyDrive.Constant(0),environment,new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0"),analog:Construction(d)));
            return new PhysicalAssemblyDocument("actual.two-face.thermoelectric."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Source(ThermoelectricDesign d)
        {
            if(d.Experiment==ThermoelectricExperiment.HeatingReversal||d.Experiment==ThermoelectricExperiment.VoltagePulse)
                return Program(d,d.V("sourceVolts"),d.Experiment==ThermoelectricExperiment.VoltagePulse?0:d.V("afterVolts"),d.V("sourceVolts"),"Actual finite electrical EMF edges");
            return AssemblyDrive.Constant(d.V("sourceVolts"));
        }
        public static AssemblyDrive Environment(ThermoelectricDesign d)
            => d.Experiment==ThermoelectricExperiment.ThermalPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Prescribed chamber pulse; both finite contacts retained"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(ThermoelectricDesign d,double before,double during,double after,string text)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(text)));
    }
}
