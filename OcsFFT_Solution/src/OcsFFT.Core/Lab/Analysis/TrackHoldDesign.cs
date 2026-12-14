using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum TrackHoldExperiment { AcquireHold, InputStepWhileHeld, Reacquire, HighImpedanceLoad, HotStart, SupplyDip, AmbientPulse, DielectricRebound }
    public sealed class TrackHoldDesign
    {
        public TrackHoldModel Model { get; }
        public TrackHoldExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("supplyVolts","V",.1,50,5,"Actual finite supply EMF"),
            Rule("sourceOhms","ohm",.001,1e6,1,"Actual supply series resistance"),
            Rule("logicOhms","ohm",.1,1e6,50,"Actual TRACK source impedance"),
            Rule("signalOhms","ohm",.1,1e9,1000,"Actual IN source impedance, part of acquisition error"),
            Rule("inputBefore","V",-20,50,1,"Actual initial signal EMF"),
            Rule("inputAfter","V",-20,50,3,"Actual stepped signal EMF; IN is not forced to this value"),
            Rule("loadOhms","ohm",1,1e12,1e5,"Actual OUT passive load"),
            Rule("outputFarads","F",1e-13,.1,30e-12,"Actual external output load field"),
            Rule("reservoirFarads","F",1e-12,.1,100e-9,"Actual external VDD reservoir"),
            Rule("holdLeakOhms","ohm",1e3,1e16,1e12,"Actual external H loading, not hidden hold droop correction"),
            Rule("initialHoldVolts","V",-20,50,0,"Actual H initial voltage and stored hold field"),
            Rule("dipVolts","V",0,50,1,"Actual supply source dip plateau"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed chamber baseline"),
            Rule("pulseKelvin","K",100,1000,350,"Actual prescribed chamber pulse"),
            Rule("holdFraction","1",.05,.6,.25,"TRACK falling source edge fraction"),
            Rule("signalFraction","1",.1,.8,.45,"IN EMF step fraction"),
            Rule("restoreFraction","1",.2,.95,.75,"Optional actual TRACK or supply restoration fraction"),
            Rule("duration","s",1e-6,.1,40e-6,"Actual retained observation window"),
            Rule("maximumStep","s",1e-10,.001,50e-9,"Actual common maximum step"),
            Rule("bodyLength","m",.003,.05,.01,"Independent fixed six-pin body length"),
            Rule("bodyWidth","m",.002,.03,.006,"Independent body width"),
            Rule("bodyHeight","m",.0005,.02,.003,"Independent body height"),
            Rule("leadReach","m",.0005,.02,.003,"Actual external fixed lead reach"),
            Rule("leadRadius","m",.00005,.001,.0002,"Actual fixed lead radius")
        });
        public TrackHoldDesign(TrackHoldModel model,TrackHoldExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known independent track/hold experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("track-hold-circuit."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(V("holdFraction")>=V("signalFraction")||V("signalFraction")>=V("restoreFraction")) throw new ArgumentException("Ordered actual source-event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Actual common track/hold step/window exceeds declared source budget.");
            if(V("supplyVolts")>model.V("maximumSupply")) throw new ArgumentException("Actual supply EMF outside support.");
            model.RequireKelvin(V("ambientKelvin"));
            model.RequireKelvin(V("pulseKelvin"));
            if(V("leadRadius")*8>=V("bodyLength")) throw new ArgumentException("Distinct fixed six-pin endpoints required.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact explicit circuit scalar unit required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public TrackHoldDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual circuit coefficient required.");
            return new TrackHoldDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static TrackHoldDesign Educational(TrackHoldExperiment experiment=TrackHoldExperiment.AcquireHold)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational track/hold assumptions; not manufacturer acquisition/droop or ADC precision calibration");
            var m=TrackHoldModel.Educational();
            if(experiment==TrackHoldExperiment.HotStart) m=m.With("initialKelvin",350,evidence);
            if(experiment==TrackHoldExperiment.SupplyDip) m=m.With("signalOverVolts",5,evidence);
            if(experiment==TrackHoldExperiment.AmbientPulse) m=m.With("thermalCapacity",1e-6,evidence);
            if(experiment==TrackHoldExperiment.DielectricRebound) m=m.With("initialAbsorptionVolts",4,evidence);
            var design=new TrackHoldDesign(m,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==TrackHoldExperiment.HighImpedanceLoad) design=design.With("loadOhms",1e10,evidence);
            return design;
        }
    }
}
