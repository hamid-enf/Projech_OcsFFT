using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum WeightedDacExperiment { CodeRamp, MajorCarry, EnableCycle, FastCodes, HeavyLoad, WeakReference, HotStart, SupplyDip, AmbientPulse }
    public sealed class WeightedDacDesign
    {
        public WeightedDacModel Model { get; }
        public WeightedDacExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("supplyVolts","V",.1,50,5,"Actual finite digital supply EMF"),
            Rule("sourceOhms","ohm",.001,1e6,1,"Actual supply source resistance"),
            Rule("logicOhms","ohm",.1,1e6,50,"Each actual EN/D source impedance"),
            Rule("referenceVolts","V",.1,50,4.096,"Actual finite reference EMF; never substituted for VREF node"),
            Rule("referenceOhms","ohm",.001,1e9,100,"Actual reference source resistance and loading error"),
            Rule("loadOhms","ohm",1,1e14,1e9,"Actual OUT-to-VSS load"),
            Rule("outputFarads","F",1e-13,.1,30e-12,"Actual external output storage"),
            Rule("reservoirFarads","F",1e-12,.1,100e-9,"Actual VDD supply field"),
            Rule("referenceFarads","F",1e-13,.1,100e-12,"Actual reference reservoir field"),
            Rule("initialOutputVolts","V",-20,50,0,"Explicit OUT initial field, not a forced code value"),
            Rule("dipVolts","V",0,50,1,"Actual lowered supply EMF"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed chamber baseline"),
            Rule("pulseKelvin","K",100,1000,350,"Actual prescribed chamber pulse"),
            Rule("eventFraction","1",.05,.6,.35,"Supply/enable/chamber first edge fraction"),
            Rule("recoveryFraction","1",.2,.95,.7,"Source/chamber restoration fraction"),
            Rule("dwellSeconds","s",1e-8,.1,5e-6,"Actual finite-source code dwell"),
            Rule("duration","s",1e-6,.1,80e-6,"Retained actual observation window"),
            Rule("maximumStep","s",1e-10,.001,50e-9,"Actual common graph step cap"),
            Rule("bodyLength","m",.004,.05,.014,"Independent fixed nine-pin body length"),
            Rule("bodyWidth","m",.002,.03,.007,"Independent fixed body width"),
            Rule("bodyHeight","m",.0005,.02,.003,"Independent body height"),
            Rule("leadReach","m",.0005,.02,.003,"Independent lead reach"),
            Rule("leadRadius","m",.00005,.001,.0002,"Independent fixed lead radius")
        });
        public WeightedDacDesign(WeightedDacModel model,WeightedDacExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known exact weighted resistor DAC experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("weighted-dac-circuit."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual source event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Actual common step/window outside explicit budget.");
            if(V("dwellSeconds")<4*Step||Duration/V("dwellSeconds")>256) throw new ArgumentException("Actual code program must fit common step and bounded edge inventory.");
            if(V("supplyVolts")>model.V("maximumSupply")) throw new ArgumentException("Actual supply source EMF exceeds model support.");
            model.RequireKelvin(V("ambientKelvin"));
            model.RequireKelvin(V("pulseKelvin"));
            if(V("leadRadius")*12>=V("bodyLength")) throw new ArgumentException("Distinct actual fixed lead endpoints required.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact actual external circuit units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public WeightedDacDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual DAC circuit coefficient required.");
            return new WeightedDacDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static WeightedDacDesign Educational(WeightedDacExperiment experiment=WeightedDacExperiment.CodeRamp)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational endpoint-inclusive code/15 weighted resistor DAC; not manufacturer matching, INL/DNL, glitch or settling calibration");
            var model=WeightedDacModel.Educational();
            if(experiment==WeightedDacExperiment.HotStart) model=model.With("initialKelvin",350,evidence);
            if(experiment==WeightedDacExperiment.SupplyDip) model=model.With("signalOverVolts",5,evidence);
            if(experiment==WeightedDacExperiment.AmbientPulse) model=model.With("thermalCapacity",1e-6,evidence);
            var design=new WeightedDacDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==WeightedDacExperiment.FastCodes) design=design.With("dwellSeconds",.5e-6,evidence);
            if(experiment==WeightedDacExperiment.HeavyLoad) design=design.With("loadOhms",10000,evidence);
            if(experiment==WeightedDacExperiment.WeakReference) design=design.With("referenceOhms",50000,evidence);
            return design;
        }
    }
}
