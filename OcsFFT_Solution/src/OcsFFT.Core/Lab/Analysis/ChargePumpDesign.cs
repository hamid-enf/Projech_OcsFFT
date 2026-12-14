using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ChargePumpExperiment { ColdStart, EnableCycle, Brownout, LoadStep, PrechargedOutput, HotRestart, SupplyRamp, AmbientPulse }
    public sealed class ChargePumpDesign
    {
        public ChargePumpModel Model { get; }
        public ChargePumpExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("supplyVolts","V",.3,40,5,"Actual independent finite supply setpoint"),
            Rule("sourceOhms","ohm",.001,1000,.5,"Actual source resistance, permits mathematical energy absorption"),
            Rule("enableOhms","ohm",.01,1e6,100,"Independent finite EN source output resistance"),
            Rule("flyingFarads","F",1e-10,.1,1e-6,"Actual external flying capacitor; not a pin parasitic"),
            Rule("flyingEsr","ohm",.001,10000,.2,"Separate actual flying-capacitor series resistance"),
            Rule("reservoirFarads","F",1e-10,.1,10e-6,"Actual external output reservoir capacitor"),
            Rule("reservoirEsr","ohm",.001,10000,.3,"Separate actual output reservoir series resistance"),
            Rule("inputFarads","F",1e-10,.1,4.7e-6,"Actual external input decoupling capacitor"),
            Rule("inputEsr","ohm",.001,10000,.2,"Independent actual input decoupling ESR"),
            Rule("loadOhms","ohm",1,1e10,1000,"Actual external passive load; OUT is never forced"),
            Rule("stepLoadOhms","ohm",1,1e10,500,"Independent additional switched resistor load"),
            Rule("loadSwitchOhms","ohm",.01,1000,1,"Actual finite external load-switch path"),
            Rule("initialFlyingVolts","V",-100,100,0,"Explicit initial external flying capacitor field voltage CP-side minus CN"),
            Rule("initialOutputVolts","V",-100,100,0,"Explicit output reservoir field voltage to return"),
            Rule("initialInputVolts","V",0,40,5,"Explicit input reservoir field voltage to return; not a solved supply state"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed pump ambient, independent from junction initialization"),
            Rule("eventFraction","1",.1,.7,.35,"Explicit source/load event start fraction of retained duration"),
            Rule("recoveryFraction","1",.2,.95,.65,"Explicit recovery/enable event fraction"),
            Rule("brownoutVolts","V",0,40,1,"Actual lowered source plateau for brownout experiment"),
            Rule("supplyRampSeconds","s",1e-8,1,50e-6,"Actual independent input EMF linear ramp duration; actual input capacitor/supply currents remain solved"),
            Rule("cycles","1",2,100,12,"Finite nominal oscillator periods retained; no settling claim"),
            Rule("maximumStep","s",1e-10,.001,1e-6,"Actual shared graph integration step"),
            Rule("bodyLength","m",.002,.05,.009,"Independent educational package length, not commercial CAD"),
            Rule("bodyWidth","m",.002,.03,.006,"Independent educational package width"),
            Rule("bodyHeight","m",.0005,.02,.003,"Independent package body height"),
            Rule("leadReach","m",.0005,.02,.003,"Fixed exposed lead extension"),
            Rule("leadRadius","m",.00005,.001,.0002,"Fixed educational lead radius")
        });
        public ChargePumpDesign(ChargePumpModel model,ChargePumpExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known explicit pump experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("charge-pump-drive."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var value in Inputs.Export()) ChargePumpModel.RequireExact(value);
            if(V("cycles")!=Math.Truncate(V("cycles"))) throw new ArgumentException("Integral retained nominal oscillator cycle count required.");
            if(Step>model.V("maximumStep")) throw new ArgumentException("Actual graph step exceeds independently declared pump step support.");
            if(Duration/Step>14000||Duration>1) throw new ArgumentException("Explicit pump drive exceeds conservative actual grid budget.");
            if(experiment==ChargePumpExperiment.SupplyRamp&&V("supplyRampSeconds")>=Duration*.9) throw new ArgumentException("Actual input source ramp must finish inside retained coverage.");
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Explicit source event must precede its recovery.");
            if(V("supplyVolts")>model.V("maximumSupply")||V("initialInputVolts")>model.V("maximumSupply")||V("brownoutVolts")>model.V("maximumSupply"))
                throw new ArgumentException("Pump supply source and initial voltage must lie within independent support.");
            if(Math.Abs(V("initialOutputVolts"))>model.V("terminalMagnitude")||Math.Abs(V("initialFlyingVolts"))>model.V("terminalMagnitude"))
                throw new ArgumentException("Explicit initial external field voltages exceed retained pump terminal support.");
            model.RequireKelvin(V("ambientKelvin"));
            if(V("leadRadius")*8>=Math.Min(V("bodyLength"),V("bodyWidth"))) throw new ArgumentException("Independent lead geometry must leave distinct fixed terminals.");
        }
        public double V(string key) => Inputs[key];
        public double Duration => V("cycles")*Model.Period;
        public double Step => V("maximumStep");
        public ChargePumpDesign With(string key,double selected,Provenance evidence)
        {
            ChargePumpModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual pump drive assumption required.");
            return new ChargePumpDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public ChargePumpDesign WithModel(ChargePumpModel model) => new ChargePumpDesign(model,Experiment,Inputs.Export());
        public ParameterSpec Scalar(string key,string target,string unit)
        {
            var value=Inputs.Export().Single(p=>p.Name==key);
            if(value.Unit!=unit) throw new ArgumentException("No implicit pump circuit unit conversion.");
            return ParameterSpec.Exact(target,unit,value.Typ,value.Provenance);
        }
        public static ChargePumpDesign Educational(ChargePumpMode mode=ChargePumpMode.Inverting,ChargePumpExperiment experiment=ChargePumpExperiment.ColdStart)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit independent autonomous pump experiment and external field/body/source assumptions; no manufacturer validation");
            var model=ChargePumpModel.Educational(mode);
            if(experiment==ChargePumpExperiment.HotRestart) model=model.With("initialKelvin",430,evidence).With("thermalCapacity",1e-5,evidence);
            if(experiment==ChargePumpExperiment.AmbientPulse) model=model.With("thermalCapacity",1e-6,evidence);
            var values=Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,
                experiment==ChargePumpExperiment.SupplyRamp&&r.Key=="initialInputVolts"?0:experiment==ChargePumpExperiment.PrechargedOutput&&r.Key=="initialOutputVolts"?(mode==ChargePumpMode.Inverting?-4:8):r.EducationalValue,evidence));
            return new ChargePumpDesign(model,experiment,values);
        }
    }
}
