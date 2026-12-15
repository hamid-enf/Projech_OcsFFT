using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ShuntReferenceExperiment { Startup, LineStep, LoadStep, StarvedBias, HotStart, AmbientPulse, ReverseForward, StoredCharge, WeakThermalContact }
    public sealed class ShuntReferenceDesign
    {
        public ShuntReferenceModel Model { get; }
        public ShuntReferenceExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("sourceVolts","V",-1,100,9,"Actual finite source EMF upstream of bias resistor"),
            Rule("afterVolts","V",-1,100,12,"Actual line-step second EMF"),
            Rule("sourceOhms","ohm",.001,1e6,1,"Actual source internal resistance"),
            Rule("biasOhms","ohm",.1,1e9,330,"Explicit external shunt bias ballast; not hidden inside reference"),
            Rule("loadOhms","ohm",1,1e14,10000,"Actual output load parallel to reference"),
            Rule("switchedLoadOhms","ohm",1,1e12,1000,"Actual finite-driver load-step branch series resistance"),
            Rule("outputFarads","F",1e-13,.1,10e-9,"Actual external output reservoir"),
            Rule("initialVolts","V",-1,100,0,"Explicit output field initialization"),
            Rule("ambientKelvin","K",100,1000,298.15,"Prescribed chamber temperature"),
            Rule("pulseKelvin","K",100,1000,350,"Prescribed chamber pulse plateau"),
            Rule("eventFraction","1",.05,.6,.3,"First actual source/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.7,"Source/chamber restoration fraction"),
            Rule("duration","s",1e-6,.1,.0005,"Retained actual transient window"),
            Rule("maximumStep","s",1e-10,.001,1e-7,"Common external circuit/depletion/thermal cap"),
            Rule("bodyLength","m",.002,.05,.008,"Independent fixed axial body length"),
            Rule("bodyWidth","m",.001,.03,.003,"Independent fixed body width"),
            Rule("bodyHeight","m",.001,.03,.003,"Independent fixed body height"),
            Rule("leadReach","m",.001,.04,.006,"Independent fixed lead reach"),
            Rule("leadRadius","m",.00005,.001,.00025,"Independent lead radius")
        });
        public ShuntReferenceDesign(ShuntReferenceModel model,ShuntReferenceExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Exact named shunt-reference experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("shunt-reference-circuit."+experiment,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Bounded common integration budget required.");
            model.RequireAmbient(V("ambientKelvin"));
            model.RequireAmbient(V("pulseKelvin"));
            model.RequireJunction(V("initialVolts"));
            if(V("leadRadius")*4>=Math.Min(V("bodyWidth"),V("bodyHeight"))) throw new ArgumentException("Independent fixed lead must fit body envelope.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact retained physical circuit units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public ShuntReferenceDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing shunt circuit coefficient required.");
            return new ShuntReferenceDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ShuntReferenceDesign Educational(ShuntReferenceExperiment experiment=ShuntReferenceExperiment.Startup)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit finite-ballast avalanche-shunt reference exercise, not a calibrated precision reference");
            var model=ShuntReferenceModel.Educational();
            if(experiment==ShuntReferenceExperiment.HotStart) model=model.With("initialKelvin",350,evidence);
            if(experiment==ShuntReferenceExperiment.StoredCharge) model=model.With("initialJunctionVolts",5.1,evidence);
            if(experiment==ShuntReferenceExperiment.WeakThermalContact) model=model.With("ambientConductance",.0001,evidence).With("thermalCapacity",1e-6,evidence);
            var design=new ShuntReferenceDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==ShuntReferenceExperiment.StarvedBias) design=design.With("biasOhms",100000,evidence);
            if(experiment==ShuntReferenceExperiment.ReverseForward) design=design.With("sourceVolts",-.5,evidence).With("afterVolts",9,evidence);
            if(experiment==ShuntReferenceExperiment.StoredCharge) design=design.With("sourceVolts",0,evidence).With("initialVolts",5.1,evidence);
            return design;
        }
    }
}
