using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class MovingCoilRecipes
    {
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; independent moving-coil transducer");
        public static AssemblyAnalogConstruction Construction() => Construction(MovingCoilDesign.Educational());
        public static AssemblyAnalogConstruction Construction(MovingCoilDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),radius=d.V("leadRadius");
            var pins=new[] {
                new AssemblyAnalogPin("P",new IsolatedPackagePoint(-l*.2,-w*.5,-h*.2),new IsolatedPackagePoint(-l*.2,-w*.5-reach,-h*.2),radius),
                new AssemblyAnalogPin("N",new IsolatedPackagePoint(l*.2,-w*.5,-h*.2),new IsolatedPackagePoint(l*.2,-w*.5-reach,-h*.2),radius)
            };
            var package=new AssemblyAnalogEnvelope("educational.fixed-basket.moving-coil",l,w,h,"Assumed rigid basket and separate compliant cone","Assumed copper terminals",Evidence("Fixed two-pin basket envelope; displayed coil turns do not determine electrical inductance"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.MovingCoilTransducer,package,movingCoil:d.Model);
        }
        public static PhysicalAssemblyDocument Create(MovingCoilDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new[] {new AssemblyNode("0",0),new AssemblyNode("terminal",d.V("initialVolts"))};
            var parts=new List<AssemblyComponent>();
            var ambient=Environment(d);
            if(d.Experiment!=MovingCoilExperiment.RingDown)
                parts.Add(new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Finite source support")),d.V("sourceOhms"),.015,.006,.006,null,null,Source(d),ambient,new AssemblyPose(-.09,0,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0")));
            parts.Add(new AssemblyComponent("load",AssemblyPrimitive.Resistor,d.Scalar("loadOhms","value","ohm"),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.09,0,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0")));
            parts.Add(new AssemblyComponent("reservoir",AssemblyPrimitive.Capacitor,d.Scalar("reservoirFarads","value","F"),.1,.012,.006,.006,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(.09,-.05,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0")));
            parts.Add(new AssemblyComponent("speaker",null,null,.1,.065,.065,.025,null,null,AssemblyDrive.Constant(0),ambient,new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","terminal","N","0"),analog:Construction(d)));
            return new PhysicalAssemblyDocument("actual.moving-coil."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Source(MovingCoilDesign d)
        {
            if(d.Experiment==MovingCoilExperiment.AlternatingDrive)
            {
                var edges=new List<AssemblyDriveEdge>();
                for(int dwell=1;dwell*d.V("halfPeriod")<d.Duration;dwell++) edges.Add(new AssemblyDriveEdge(dwell*d.V("halfPeriod"),(dwell%2==0?1:-1)*d.V("sourceVolts")));
                return new AssemblyDrive(new AssemblyDriveTimeline(d.V("sourceVolts"),edges,Evidence("Actual alternating finite source EMF; no imposed cone motion")));
            }
            return Program(d,0,d.V("sourceVolts"),0,"Actual finite electrical pulse");
        }
        public static AssemblyDrive Environment(MovingCoilDesign d)
            => d.Experiment==MovingCoilExperiment.AmbientPulse?Program(d,d.V("ambientKelvin"),d.V("pulseKelvin"),d.V("ambientKelvin"),"Actual prescribed chamber pulse"):AssemblyDrive.Constant(d.V("ambientKelvin"));
        private static AssemblyDrive Program(MovingCoilDesign d,double before,double during,double after,string text)
            => new AssemblyDrive(new AssemblyDriveTimeline(before,new[] {new AssemblyDriveEdge(d.Duration*d.V("eventFraction"),during),new AssemblyDriveEdge(d.Duration*d.V("recoveryFraction"),after)},Evidence(text)));
    }
}
