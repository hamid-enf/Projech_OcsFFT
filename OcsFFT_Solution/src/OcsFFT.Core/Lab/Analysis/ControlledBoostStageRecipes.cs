using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ControlledBoostStageRecipes
    {
        public static PhysicalAssemblyDocument Create(PowerStageControlDesign control)
        {
            if(control==null) throw new ArgumentNullException(nameof(control));
            var d=control.PowerStage;
            double end=d.Duration,logic=d.V("logicVolts"),step=d.V("maximumStep");
            var b=new AssemblyRecipeBuilder("power-stage.actual-feedback-boost");
            b.Node("input",d.V("inputVolts")).Node("logic-supply",logic);
            b.Node("output",0).Node("reservoir",0).Node("switch-node",0).Node("winding-node",0);
            b.Node("sense",0).Node("phase-a",0).Node("ramp-source",0).Node("ramp-sum",0);
            b.Node("reference",control.V("referenceVolts")).Node("load-control",0).Node("reset",logic*.9).Node("stepped-load",0);
            b.Source("input-source","input",d.V("inputVolts"),-.16,.07,d.V("inputSourceOhms"));
            b.Source("logic-source","logic-supply",logic,-.16,.035,d.V("logicSourceOhms"));
            b.Source("reference-source","reference",control.V("referenceVolts"),-.16,0,control.V("referenceSourceOhms"));
            b.Source("ramp-driver","ramp-source",0,-.16,-.035,control.V("rampSourceOhms"),Ramp(control));
            b.Source("load-step-driver","load-control",0,-.16,-.07,20,
                AssemblyRecipeBuilder.Pulse(0,logic*.9,end*control.V("loadOnFraction"),end*control.V("loadOffFraction"),Math.Min(step,end*.001)));
            b.Source("reset-driver","reset",logic*.9,-.16,-.105,20,
                AssemblyRecipeBuilder.Pulse(logic*.9,0,end*control.V("resetOnFraction"),end*control.V("resetOffFraction"),Math.Min(step,end*.001)));
            b.Primitive("feedback-summing",AssemblyPrimitive.Resistor,"output","ramp-sum",control.V("feedbackOhms"),.03,-.035);
            b.Primitive("ramp-summing",AssemblyPrimitive.Resistor,"ramp-source","ramp-sum",control.V("rampInjectionOhms"),-.06,-.035);
            b.Primitive("sense-shunt",AssemblyPrimitive.Resistor,"sense","0",control.V("senseOhms"),-.01,.005);
            b.Primitive("winding-dcr",AssemblyPrimitive.Resistor,"input","winding-node",d.V("inductorDcr")*.5,-.09,.07);
            b.Primitive("energy-inductor",AssemblyPrimitive.Inductor,"winding-node","switch-node",d.V("inductance"),-.045,.07,seriesOhms:d.V("inductorDcr")*.5);
            b.Primitive("output-esr",AssemblyPrimitive.Resistor,"output","reservoir",d.V("reservoirEsr"),.09,.065);
            b.Primitive("output-capacitor",AssemblyPrimitive.Capacitor,"reservoir","0",d.V("reservoirFarads"),.09,.025);
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",d.V("loadOhms"),.14,.065);
            b.Primitive("output-bleeder",AssemblyPrimitive.Resistor,"output","0",d.V("bleederOhms"),.14,.025);
            b.Primitive("extra-load",AssemblyPrimitive.Resistor,"stepped-load","0",control.V("extraLoadOhms"),.14,-.025);
            b.Analog("main-switch",SwitchedPowerStageRecipes.Transfer(d,false),-.015,.035,
                AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","EN","phase-a","P","switch-node","N","sense"));
            b.Analog("output-rectifier",SwitchedPowerStageRecipes.Transfer(d,true),.045,.07,
                AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","A","switch-node","K","output"));
            b.Analog("load-switch",SwitchedPowerStageRecipes.Transfer(d,false),.09,-.025,
                AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","EN","load-control","P","output","N","stepped-load"));
            b.Node("fault",0);
            b.Primitive("fault-load",AssemblyPrimitive.Resistor,"fault","0",10000,.05,-.09);
            b.Analog("controller",Controller(control),-.04,-.065,
                AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","EN","logic-supply","RESETN","reset","RAMP","ramp-sum","DEMAND","reference","CS","sense","GATE","phase-a","FAULT","fault"));
            return b.Build(step,end);
        }
        private static AssemblyAnalogConstruction Controller(PowerStageControlDesign control)
        {
            var original=GeneralIcModel.Educational(GeneralIcFunction.ExternalRampPwm);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit independently wired feedback/sense controller assumptions; no commercial compensation or cycle-by-cycle current-limit guarantee");
            double Select(string key,double old)
            {
                return key switch {
                    "currentSenseLimit"=>control.V("senseThresholdVolts"),
                    "delayRise"=>1e-8,
                    "delayFall"=>1e-8,
                    "maximumStep"=>control.PowerStage.V("maximumStep"),
                    _=>old
                };
            }
            var values=original.Inputs.Export().Select(p=>
            {
                double value=Select(p.Name,p.Typ);
                if(p.Name=="currentSenseLimit")
                    return ParameterSpec.Exact(p.Name,p.Unit,value,control.Inputs.Export().Single(spec=>spec.Name=="senseThresholdVolts").Provenance);
                if(p.Name=="maximumStep")
                    return ParameterSpec.Exact(p.Name,p.Unit,value,control.PowerStage.Inputs.Export().Single(spec=>spec.Name=="maximumStep").Provenance);
                return value==p.Typ?p:ParameterSpec.Exact(p.Name,p.Unit,value,evidence);
            });
            var model=new GeneralIcModel(original.Id,original.Function,values);
            var body=GeneralIcRecipes.Construction(original.Function).Package;
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,body,generalIc:model);
        }
        private static AssemblyDrive Ramp(PowerStageControlDesign control)
        {
            var edges=new List<AssemblyDriveEdge>();
            int count=(int)control.V("rampSteps"),cycles=(int)control.PowerStage.V("cycles");
            double period=control.PowerStage.Period,peak=control.V("rampPeakVolts");
            for(int cycle=0;cycle<cycles;cycle++)
                for(int level=0;level<count;level++)
                {
                    double seconds=(cycle+level/(double)count)*period;
                    if(seconds==0) continue;
                    edges.Add(new AssemblyDriveEdge(seconds,peak*level/count));
                }
            edges.Add(new AssemblyDriveEdge(control.PowerStage.Duration,0));
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit actual finite-source staircase ramp with retained levels and period endpoints, not an ideal continuous internal oscillator");
            return new AssemblyDrive(new AssemblyDriveTimeline(0,edges,evidence));
        }
    }
}
