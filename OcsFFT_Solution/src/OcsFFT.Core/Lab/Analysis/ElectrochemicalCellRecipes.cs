using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ElectrochemicalCellRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent electrochemical-cell fixture");
        public static AssemblyAnalogConstruction Construction() => Construction(ElectrochemicalCellDesign.Educational());
        public static AssemblyAnalogConstruction Construction(ElectrochemicalCellDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),r=d.V("leadRadius");
            var pins=new[] {
                new AssemblyAnalogPin("P",new IsolatedPackagePoint(-l*.25,0,h*.5),new IsolatedPackagePoint(-l*.25,0,h*.5+reach),r),
                new AssemblyAnalogPin("N",new IsolatedPackagePoint(l*.25,0,h*.5),new IsolatedPackagePoint(l*.25,0,h*.5+reach),r)
            };
            var package=new AssemblyAnalogEnvelope("educational.prismatic.cell",l,w,h,"Assumed fixed prismatic case with explanatory electrode/separator stack","Assumed positive/negative fixed tabs",Evidence("Independent two-tab electrochemical package; no commercial chemistry, capacity-to-volume mapping or pinout certification"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.ElectrochemicalCell,package,electrochemicalCell:d.Model);
        }
        public static PhysicalAssemblyDocument Create(ElectrochemicalCellDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0),new AssemblyNode("cell-output",d.V("initialVolts"))};
            var parts=new List<AssemblyComponent>();
            var ambient=Environment(d);
            parts.Add(new AssemblyComponent("cell",null,null,.1,.04,.025,.01,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","cell-output","N","0"),analog:Construction(d)));
            parts.Add(new AssemblyComponent("load",AssemblyPrimitive.Resistor,d.Scalar("loadOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,.04,0,0),AssemblyRecipeBuilder.Links("P","cell-output","N","0")));
            parts.Add(new AssemblyComponent("output-field",AssemblyPrimitive.Capacitor,d.Scalar("outputFarads","value","F"),.1,.012,.006,.006,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.07,-.04,0,0),AssemblyRecipeBuilder.Links("P","cell-output","N","0")));
            if(d.Experiment==ElectrochemicalCellExperiment.FiniteCharger||d.Experiment==ElectrochemicalCellExperiment.ChargePulse)
            {
                nodes.Add(new AssemblyNode("charger",d.V("initialVolts")));
                var drive=d.Experiment==ElectrochemicalCellExperiment.ChargePulse?Program(d,d.V("afterVolts"),d.V("chargerVolts"),d.V("afterVolts"),"Actual finite charger EMF pulse"):AssemblyDrive.Constant(d.V("chargerVolts"));
                parts.Add(new AssemblyComponent("charger",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite charger EMF support")),d.V("chargerOhms"),.015,.006,.006,null,null,drive,ambient,new AssemblyPose(-.1,.04,0,0),AssemblyRecipeBuilder.Links("P","charger","N","0")));
                parts.Add(new AssemblyComponent("charger-ballast",AssemblyPrimitive.Resistor,d.Scalar("ballastOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(-.04,.04,0,0),AssemblyRecipeBuilder.Links("P","charger","N","cell-output")));
            }
            if(d.Experiment==ElectrochemicalCellExperiment.LoadPulse)
                parts.Add(new AssemblyComponent("load-pulse",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Finite Thevenin load pulse; nonzero EMF plateaus can supply/absorb signed work")),d.V("pulseOhms"),.015,.006,.006,null,null,Program(d,d.V("initialVolts"),0,d.V("initialVolts"),"Actual load-branch Thevenin EMF pulse"),ambient,new AssemblyPose(.12,0,0,0),AssemblyRecipeBuilder.Links("P","cell-output","N","0")));
            return new PhysicalAssemblyDocument("actual.two-polarization.cell."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Environment(ElectrochemicalCellDesign d)
            => d.Experiment==ElectrochemicalCellExperiment.AmbientPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Actual prescribed cell chamber pulse"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(ElectrochemicalCellDesign d,double before,double during,double after,string text)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(text)));
    }
}
