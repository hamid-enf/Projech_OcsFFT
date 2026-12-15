using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ElectrostaticExperiment { VoltageStartup, VoltagePulse, VoltageReversal, ForceSensor, ForcePulse, FreeRingdown, DielectricRecovery, HotStart, AmbientPulse, HeavyMechanicalDamping }
    public sealed class ElectrostaticDesign
    {
        public ElectrostaticModel Model { get; }
        public ElectrostaticExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("sourceVolts","V",-1000,1000,30,"Actual finite electrical drive EMF, not imposed electrostatic terminal voltage"),
            Rule("afterVolts","V",-1000,1000,-30,"Actual changed electrical drive EMF"),
            Rule("sourceOhms","ohm",.001,1e9,10,"Actual source internal resistance"),
            Rule("ballastOhms","ohm",.001,1e12,100,"Actual external drive ballast"),
            Rule("loadOhms","ohm",1,1e14,1000000,"Actual P-to-N electrical sensing load"),
            Rule("outputFarads","F",1e-13,.1,1e-9,"Actual external electrical reservoir"),
            Rule("initialVolts","V",-1000,1000,0,"Explicit initial external electrical field"),
            Rule("loadForce","N",-1000,1000,0,"Actual prescribed opposing mechanical force; negative pushes positive coordinate"),
            Rule("afterForce","N",-1000,1000,-.0001,"Actual changed signed mechanical boundary force"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed chamber Kelvin"),
            Rule("pulseKelvin","K",100,1000,330,"Actual changed chamber Kelvin"),
            Rule("eventFraction","1",.05,.6,.2,"First actual electrical/force/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.65,"Actual restoration event fraction"),
            Rule("duration","s",.00001,.5,.02,"Retained coupled field/motion window"),
            Rule("maximumStep","s",1e-9,.01,5e-6,"Shared field/mechanical/thermal integration cap"),
            Rule("bodyLength","m",.004,.2,.03,"Independent support-frame length"),
            Rule("bodyWidth","m",.002,.1,.01,"Independent support-frame width"),
            Rule("bodyHeight","m",.0002,.05,.004,"Independent physical frame height; must accommodate actual gap and supported travel"),
            Rule("leadReach","m",.001,.04,.006,"Independent fixed lead reach at the clamp"),
            Rule("leadRadius","m",.00002,.001,.00015,"Independent fixed electrical lead radius")
        });
        public ElectrostaticDesign(ElectrostaticModel model,ElectrostaticExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Exact named electrostatic experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("electrostatic-circuit."+experiment,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual field/force/chamber event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Bounded common electrostatic integration budget required.");
            model.RequireAmbient(V("ambientKelvin"));
            model.RequireAmbient(V("pulseKelvin"));
            model.RequireForce(V("loadForce"));
            model.RequireForce(V("afterForce"));
            model.RequireVolts(V("initialVolts"));
            if(V("leadRadius")*4>=Math.Min(V("bodyWidth"),V("bodyHeight"))) throw new ArgumentException("Fixed electrical leads must fit independent clamp envelope.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact retained electrostatic circuit scalar units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public ElectrostaticDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent electrostatic circuit coefficient required.");
            return new ElectrostaticDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ElectrostaticDesign Educational(ElectrostaticExperiment experiment=ElectrostaticExperiment.VoltageStartup)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit reciprocal electrostatic gap actuator/sensor circuit; not manufacturer actuator or electrode/suspension calibration");
            var model=ElectrostaticModel.Educational();
            if(experiment==ElectrostaticExperiment.HotStart) model=model.With("initialKelvin",350,evidence);
            if(experiment==ElectrostaticExperiment.FreeRingdown) model=model.With("initialPosition",.00005,evidence);
            if(experiment==ElectrostaticExperiment.DielectricRecovery) model=model.With("initialAbsorptionVolts",10,evidence);
            if(experiment==ElectrostaticExperiment.HeavyMechanicalDamping) model=model.With("externalDamping",.005,evidence);
            var design=new ElectrostaticDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==ElectrostaticExperiment.ForceSensor) design=design.With("loadForce",-.0001,evidence);
            if(experiment==ElectrostaticExperiment.ForceSensor||experiment==ElectrostaticExperiment.ForcePulse) design=design.With("initialVolts",30,evidence);
            return design;
        }
    }
}
