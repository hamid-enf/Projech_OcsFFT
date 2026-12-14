using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum OpticalCouplerExperiment { ForwardStep, LedPulse, DarkDetector, PrechargedLight, ReverseLed, ReverseOutput, BarrierStep, HotLed, AmbientPulse, HeavyOutputLoad }
    public sealed class OpticalCouplerDesign
    {
        public OpticalCouplerModel Model { get; }
        public OpticalCouplerExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("ledSupplyVolts","V",0,100,3.3,"Actual finite input supply EMF when LED drive is active"),
            Rule("ledSourceOhms","ohm",.001,1e6,2,"Actual input-source series resistance, not implicit LED current regulation"),
            Rule("ledLimitOhms","ohm",1,1e9,1000,"Independent real external input current-setting resistor"),
            Rule("outputSupplyVolts","V",0,100,5,"Magnitude of independent finite detector-side supply EMF"),
            Rule("outputSourceOhms","ohm",.001,1e6,1,"Actual detector-side source output impedance"),
            Rule("outputPullupOhms","ohm",1,1e10,1000,"Actual external detector load from local supply to collector C"),
            Rule("outputShuntOhms","ohm",1,1e12,1e8,"Actual output C-to-E external shunt load, distinct from internal dark path"),
            Rule("outputLoadFarads","F",1e-12,.1,100e-12,"Actual external detector load field, independent of internal output capacitance"),
            Rule("inputReservoirFarads","F",1e-12,.1,100e-9,"Actual input source-to-return reservoir field"),
            Rule("outputReservoirFarads","F",1e-12,.1,100e-9,"Actual detector supply reservoir to its own E return"),
            Rule("returnSourceOhms","ohm",.001,1e12,1e6,"Explicit finite chamber/common-mode source return path; never silently grounds isolated E"),
            Rule("barrierOffsetVolts","V",-100,100,20,"Actual detector-return source EMF after barrier-step event"),
            Rule("initialInputVolts","V",-100,100,0,"Explicit input reservoir initial field assumption, not a solved source operating point"),
            Rule("initialOutputSupplyVolts","V",-100,100,5,"Explicit detector reservoir initial field relative to actual E"),
            Rule("initialCollectorVolts","V",-100,100,5,"Explicit external C-to-E load field initial condition"),
            Rule("eventFraction","1",.05,.7,.25,"Actual independent source/ambient event fraction"),
            Rule("recoveryFraction","1",.2,.95,.65,"Actual independent recovery source event fraction"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed shared chamber temperature; both die states remain independently solved"),
            Rule("pulseAmbientKelvin","K",100,1000,350,"Prescribed chamber plateau during ambient-pulse experiment"),
            Rule("duration","s",1e-6,1,80e-6,"Actual retained observation duration; no settled-state claim"),
            Rule("maximumStep","s",1e-10,.01,2e-7,"Actual graph time-grid cap shared by electrical/optical/thermal states"),
            Rule("bodyLength","m",.002,.05,.007,"Independent fixed educational body length"),
            Rule("bodyWidth","m",.002,.03,.006,"Independent fixed educational body width"),
            Rule("bodyHeight","m",.0005,.02,.003,"Independent fixed educational body height"),
            Rule("leadReach","m",.0005,.02,.003,"Independent fixed external lead extension"),
            Rule("leadRadius","m",.00005,.001,.0002,"Independent fixed lead radius, not electrical resistance inference")
        });
        public OpticalCouplerDesign(OpticalCouplerModel model,OpticalCouplerExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Named independent optical-coupler experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("optical-circuit."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual optical experiment events required.");
            if(Step>model.V("maximumStep")) throw new ArgumentException("Shared optical graph cap exceeds independent constitutive support.");
            if(Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Actual optical retained interval count outside conservative supported budget.");
            if(V("leadRadius")*8>=Math.Min(V("bodyLength"),V("bodyWidth"))) throw new ArgumentException("Fixed four-pin educational package must retain distinct terminals.");
            model.RequireKelvin(V("ambientKelvin"));
            model.RequireKelvin(V("pulseAmbientKelvin"));
            if(Math.Abs(V("initialCollectorVolts"))>model.V("maximumOutputVolts")) throw new ArgumentException("Explicit initial detector field exceeds actual output support.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var value=Inputs.Export().Single(p=>p.Name==key);
            if(value.Unit!=unit) throw new ArgumentException("Explicit exact optical circuit units required; no implicit conversion.");
            return ParameterSpec.Exact(name,unit,value.Typ,value.Provenance);
        }
        public OpticalCouplerDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual optical external coefficient required.");
            return new OpticalCouplerDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public OpticalCouplerDesign WithModel(OpticalCouplerModel model) => new OpticalCouplerDesign(model,Experiment,Inputs.Export());
        public static OpticalCouplerDesign Educational(OpticalCouplerExperiment experiment=OpticalCouplerExperiment.ForwardStep)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational two-supply optical-coupler circuit with independent source/field/body assumptions; no commercial optical isolation qualification");
            var model=OpticalCouplerModel.Educational();
            if(experiment==OpticalCouplerExperiment.PrechargedLight) model=model.With("initialOpticalJoules",1e-9,evidence);
            if(experiment==OpticalCouplerExperiment.HotLed) model=model.With("initialLedKelvin",350,evidence);
            if(experiment==OpticalCouplerExperiment.AmbientPulse) model=model.With("ledThermalCapacity",1e-6,evidence).With("detectorThermalCapacity",1e-6,evidence);
            var design=new OpticalCouplerDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==OpticalCouplerExperiment.ReverseOutput) design=design.With("initialOutputSupplyVolts",-5,evidence).With("initialCollectorVolts",-5,evidence);
            if(experiment==OpticalCouplerExperiment.HeavyOutputLoad) design=design.With("outputShuntOhms",100,evidence);
            return design;
        }
    }
}
