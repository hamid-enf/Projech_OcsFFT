using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ChargePumpRecipes
    {
        public static AssemblyAnalogConstruction Construction()
        {
            return Construction(ChargePumpDesign.Educational());
        }
        public static AssemblyAnalogConstruction Construction(ChargePumpDesign design)
        {
            double l=design.V("bodyLength"),w=design.V("bodyWidth"),h=design.V("bodyHeight"),reach=design.V("leadReach"),r=design.V("leadRadius");
            var pins=new List<AssemblyAnalogPin>();
            string[] left={"VDD","EN","VSS"},right={"CP","CN","OUT"};
            for(int index=0;index<3;index++)
            {
                double x=(index-1)*l*.3;
                pins.Add(new AssemblyAnalogPin(left[index],new IsolatedPackagePoint(x,-w*.5,0),new IsolatedPackagePoint(x,-w*.5-reach,-h*.4),r));
                pins.Add(new AssemblyAnalogPin(right[2-index],new IsolatedPackagePoint(x,w*.5,0),new IsolatedPackagePoint(x,w*.5+reach,-h*.4),r));
            }
            var evidence=new Provenance(SourceKind.UserDefined,"Independent six-terminal educational pump package geometry; lead order is educational identity, not numbered commercial pinout/CAD. No shared-body behavior inference.");
            var package=new AssemblyAnalogEnvelope("educational.autonomous-pump.six-lead",l,w,h,"Assumed molded insulating body / explanatory die","Assumed fixed copper-alloy leads",evidence,pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.AutonomousChargePump,package,chargePump:design.Model);
        }
        public static PhysicalAssemblyDocument Create(ChargePumpDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
            var parts=new List<AssemblyComponent>();
            void Node(string id,double initial=0) => nodes.Add(new AssemblyNode(id,initial));
            void Passive(string id,AssemblyPrimitive kind,string positive,string negative,string key,double x,double y)
            {
                string unit=kind==AssemblyPrimitive.Resistor?"ohm":"F";
                parts.Add(new AssemblyComponent(id,kind,design.Scalar(key,"value",unit),.1,.012,.005,.005,null,null,
                    AssemblyDrive.Constant(0),AssemblyDrive.Constant(design.V("ambientKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",positive,"N",negative)));
            }
            void Source(string id,string positive,AssemblyDrive drive,string ohms,double x,double y)
            {
                var evidence=new Provenance(SourceKind.UserDefined,"Finite actual pump experiment source support, not an ideal rail or hardware sink rating");
                parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,evidence),design.V(ohms),.012,.005,.005,
                    null,null,drive,AssemblyDrive.Constant(design.V("ambientKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",positive,"N","0")));
            }
            double input=design.V("initialInputVolts"),flying=design.V("initialFlyingVolts"),output=design.V("initialOutputVolts");
            Node("input",input);
            Node("input-field",input);
            Node("enable",0);
            Node("cp",flying);
            Node("flying-field",flying);
            Node("cn",0);
            Node("output",output);
            Node("output-field",output);
            Source("supply","input",Supply(design),"sourceOhms",-.12,.06);
            Source("enable-source","enable",Enable(design),"enableOhms",-.12,-.06);
            Passive("input-esr",AssemblyPrimitive.Resistor,"input","input-field","inputEsr",-.065,.07);
            Passive("input-reservoir",AssemblyPrimitive.Capacitor,"input-field","0","inputFarads",-.065,.025);
            Passive("flying-esr",AssemblyPrimitive.Resistor,"cp","flying-field","flyingEsr",.015,.085);
            Passive("flying-capacitor",AssemblyPrimitive.Capacitor,"flying-field","cn","flyingFarads",.065,.085);
            Passive("output-esr",AssemblyPrimitive.Resistor,"output","output-field","reservoirEsr",.085,.035);
            Passive("output-reservoir",AssemblyPrimitive.Capacitor,"output-field","0","reservoirFarads",.13,.035);
            Passive("load",AssemblyPrimitive.Resistor,"output","0","loadOhms",.13,-.025);
            parts.Add(new AssemblyComponent("pump",null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),Environment(design),
                new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("VDD","input","VSS","0","EN","enable","CP","cp","CN","cn","OUT","output"),analog:Construction(design)));
            if(design.Experiment==ChargePumpExperiment.LoadStep)
            {
                Node("step-return",0);
                Node("load-gate",0);
                Passive("step-load",AssemblyPrimitive.Resistor,"output","step-return","stepLoadOhms",.13,-.075);
                Source("load-gate-source","load-gate",new AssemblyDrive(0,design.V("supplyVolts"),design.Duration*design.V("eventFraction"),design.Duration,
                    Evidence("Explicit additional resistor-load connection time")),"enableOhms",-.065,-.09);
                var original=GeneralIcModel.Educational(GeneralIcFunction.FloatingPowerSwitch);
                var values=original.Inputs.Export().Select(p=>p.Name switch {
                    "powerOnOhms"=>ParameterSpec.Exact(p.Name,p.Unit,design.V("loadSwitchOhms"),Evidence("Independent finite load switch resistance")),
                    "maximumStep"=>ParameterSpec.Exact(p.Name,p.Unit,design.Step,Evidence("Shared pump/load-switch interval support")),
                    _=>p
                });
                var model=new GeneralIcModel(original.Id,original.Function,values);
                var package=GeneralIcRecipes.Construction(original.Function).Package;
                var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,package,generalIc:model);
                parts.Add(new AssemblyComponent("load-switch",null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(design.V("ambientKelvin")),new AssemblyPose(.07,-.08,0,0),
                    AssemblyRecipeBuilder.Links("VDD","input","VSS","0","EN","load-gate","P","step-return","N","0"),analog:analog));
            }
            return new PhysicalAssemblyDocument("autonomous-pump."+design.Model.Mode+"."+design.Experiment,design.Step,design.Duration,nodes,parts);
        }
        private static Provenance Evidence(string text) => new Provenance(SourceKind.UserDefined,text+"; explicit educational program, not a manufacturer qualification");
        public static AssemblyDrive Supply(ChargePumpDesign design)
        {
            double volts=design.V("supplyVolts");
            if(design.Experiment==ChargePumpExperiment.SupplyRamp)
                return new AssemblyDrive(0,volts,design.Duration*.05,design.Duration,Evidence("Actual finite Thevenin input EMF ramp; not a forced pump input capacitor voltage"),design.V("supplyRampSeconds"));
            if(design.Experiment!=ChargePumpExperiment.Brownout) return AssemblyDrive.Constant(volts);
            return new AssemblyDrive(new AssemblyDriveTimeline(volts,new[] {
                new AssemblyDriveEdge(design.Duration*design.V("eventFraction"),design.V("brownoutVolts")),
                new AssemblyDriveEdge(design.Duration*design.V("recoveryFraction"),volts)
            },Evidence("Actual finite-source supply brownout/recovery")));
        }
        public static AssemblyDrive Environment(ChargePumpDesign design)
        {
            double ambient=design.V("ambientKelvin");
            if(design.Experiment!=ChargePumpExperiment.AmbientPulse) return AssemblyDrive.Constant(ambient);
            return new AssemblyDrive(new AssemblyDriveTimeline(ambient,new[] {
                new AssemblyDriveEdge(design.Duration*design.V("eventFraction"),design.Model.V("maximumKelvin")-10),
                new AssemblyDriveEdge(design.Duration*design.V("recoveryFraction"),ambient)
            },Evidence("Independent prescribed environmental chamber pulse; thermal energy is ambient input, not invented switch self-heating")));
        }
        public static AssemblyDrive Enable(ChargePumpDesign design)
        {
            double volts=design.V("supplyVolts");
            if(design.Experiment==ChargePumpExperiment.EnableCycle)
                return new AssemblyDrive(new AssemblyDriveTimeline(0,new[] {
                    new AssemblyDriveEdge(design.Duration*.05,volts),
                    new AssemblyDriveEdge(design.Duration*design.V("eventFraction"),0),
                    new AssemblyDriveEdge(design.Duration*design.V("recoveryFraction"),volts)
                },Evidence("Actual EN enable/disable/re-enable program")));
            return AssemblyDrive.Constant(volts);
        }
    }
}
