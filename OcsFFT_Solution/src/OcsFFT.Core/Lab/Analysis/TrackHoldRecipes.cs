using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class TrackHoldRecipes
    {
        private static Provenance Evidence(string meaning) => new Provenance(SourceKind.UserDefined,meaning+"; educational six-pin track/hold, no commercial pinout");
        public static AssemblyAnalogConstruction Construction() => Construction(TrackHoldDesign.Educational());
        public static AssemblyAnalogConstruction Construction(TrackHoldDesign d)
        {
            double l=d.V("bodyLength"),w=d.V("bodyWidth"),h=d.V("bodyHeight"),reach=d.V("leadReach"),radius=d.V("leadRadius");
            string[] left={"VDD","TRACK","VSS"},right={"IN","H","OUT"};
            var pins=new List<AssemblyAnalogPin>();
            for(int i=0;i<3;i++)
            {
                double x=(i-1)*l*.32;
                pins.Add(new AssemblyAnalogPin(left[i],new IsolatedPackagePoint(x,-w*.5,0),new IsolatedPackagePoint(x,-w*.5-reach,-h*.4),radius));
                pins.Add(new AssemblyAnalogPin(right[2-i],new IsolatedPackagePoint(x,w*.5,0),new IsolatedPackagePoint(x,w*.5+reach,-h*.4),radius));
            }
            var package=new AssemblyAnalogEnvelope("educational.six-pin.track-hold",l,w,h,"Assumed insulating molded body","Assumed fixed copper-alloy leads",Evidence("Independent fixed body/terminal assumptions, not manufacturer CAD"),pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.TrackAndHold,package,trackHold:d.Model);
        }
        public static PhysicalAssemblyDocument Create(TrackHoldDesign d)
        {
            if(d==null) throw new ArgumentNullException(nameof(d));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0),new AssemblyNode("supply",d.V("supplyVolts")),new AssemblyNode("track",d.V("supplyVolts")),new AssemblyNode("input",d.V("inputBefore")),new AssemblyNode("hold",d.V("initialHoldVolts")),new AssemblyNode("output",0)};
            var parts=new List<AssemblyComponent>();
            void Source(string id,string node,AssemblyDrive drive,string ohms,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,Evidence("Actual finite EMF support")),d.V(ohms),.013,.005,.005,null,null,drive,Environment(d),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",node,"N","0")));
            }
            void Passive(string id,AssemblyPrimitive kind,string p,string n,string key,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,kind,d.Scalar(key,"value",kind==AssemblyPrimitive.Resistor?"ohm":"F"),.1,.013,.005,.005,null,null,AssemblyDrive.Constant(0),Environment(d),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            Source("supply-source","supply",Supply(d),"sourceOhms",-.14,.07);
            Source("track-source","track",Track(d),"logicOhms",-.14,0);
            Source("signal-source","input",Signal(d),"signalOhms",-.14,-.07);
            Passive("load",AssemblyPrimitive.Resistor,"output","0","loadOhms",.12,.06);
            Passive("output-field",AssemblyPrimitive.Capacitor,"output","0","outputFarads",.12,0);
            Passive("external-hold-leak",AssemblyPrimitive.Resistor,"hold","0","holdLeakOhms",.12,-.06);
            Passive("supply-reservoir",AssemblyPrimitive.Capacitor,"supply","0","reservoirFarads",-.05,.10);
            parts.Add(new AssemblyComponent("track-hold",null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),Environment(d),new AssemblyPose(0,0,0,0),
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","TRACK","track","IN","input","H","hold","OUT","output"),analog:Construction(d)));
            return new PhysicalAssemblyDocument("actual.track-hold."+d.Experiment,d.Step,d.Duration,nodes,parts);
        }
        public static AssemblyDrive Track(TrackHoldDesign d)
        {
            var edges=new List<AssemblyDriveEdge> {new AssemblyDriveEdge(d.Duration*d.V("holdFraction"),0)};
            if(d.Experiment==TrackHoldExperiment.Reacquire) edges.Add(new AssemblyDriveEdge(d.Duration*d.V("restoreFraction"),d.V("supplyVolts")));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("supplyVolts"),edges,Evidence("Finite TRACK source request; actual gate field is not forced")));
        }
        public static AssemblyDrive Signal(TrackHoldDesign d)
        {
            if(d.Experiment!=TrackHoldExperiment.InputStepWhileHeld&&d.Experiment!=TrackHoldExperiment.Reacquire) return AssemblyDrive.Constant(d.V("inputBefore"));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("inputBefore"),new[] {new AssemblyDriveEdge(d.Duration*d.V("signalFraction"),d.V("inputAfter"))},Evidence("Actual IN EMF step through finite source impedance while holding")));
        }
        public static AssemblyDrive Supply(TrackHoldDesign d)
        {
            if(d.Experiment!=TrackHoldExperiment.SupplyDip) return AssemblyDrive.Constant(d.V("supplyVolts"));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("supplyVolts"),new[] {new AssemblyDriveEdge(d.Duration*d.V("signalFraction"),d.V("dipVolts")),new AssemblyDriveEdge(d.Duration*d.V("restoreFraction"),d.V("supplyVolts"))},Evidence("Actual source dip; gate, hold and absorption fields persist")));
        }
        public static AssemblyDrive Environment(TrackHoldDesign d)
        {
            if(d.Experiment!=TrackHoldExperiment.AmbientPulse) return AssemblyDrive.Constant(d.V("ambientKelvin"));
            return new AssemblyDrive(new AssemblyDriveTimeline(d.V("ambientKelvin"),new[] {new AssemblyDriveEdge(d.Duration*d.V("signalFraction"),d.V("pulseKelvin")),new AssemblyDriveEdge(d.Duration*d.V("restoreFraction"),d.V("ambientKelvin"))},Evidence("Actual prescribed chamber pulse, not a forced die state")));
        }
    }
}
