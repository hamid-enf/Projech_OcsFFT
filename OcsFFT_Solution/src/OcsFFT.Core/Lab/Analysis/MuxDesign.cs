using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum MuxExperiment { Scan, EnableCycle, HighImpedanceHold, FastSelect, ReverseFlow, HotStart, SupplyDip, AmbientPulse }
    public sealed class MuxDesign
    {
        public AnalogMultiplexerModel Model { get; }
        public MuxExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("supplyVolts","V",.1,50,5,"Actual finite supply EMF setpoint"),
            Rule("sourceOhms","ohm",.001,1e6,1,"Actual finite supply output resistance"),
            Rule("logicOhms","ohm",.1,1e6,50,"Independent actual control-source output resistance"),
            Rule("signalOhms","ohm",.1,1e9,1000,"Each actual X input source output resistance"),
            Rule("x0Volts","V",-20,50,.5,"Independent X0 source EMF, not forced channel terminal voltage"),
            Rule("x1Volts","V",-20,50,1.5,"Independent X1 actual finite source EMF"),
            Rule("x2Volts","V",-20,50,2.5,"Independent X2 actual finite source EMF"),
            Rule("x3Volts","V",-20,50,3.5,"Independent X3 actual finite source EMF"),
            Rule("loadOhms","ohm",1,1e12,10000,"Actual COM-to-return passive load"),
            Rule("holdFarads","F",1e-13,.1,100e-12,"Actual external COM storage, independent of internal pin/feedthrough fields"),
            Rule("reservoirFarads","F",1e-12,.1,100e-9,"Actual supply reservoir field"),
            Rule("initialCommonVolts","V",-20,50,0,"Explicit COM initial field, not a solved selected-channel output"),
            Rule("commonSourceVolts","V",-20,50,2,"Explicit finite COM-source EMF in reverse-flow experiment"),
            Rule("commonSourceOhms","ohm",1,1e9,1000,"Actual reverse-flow source impedance"),
            Rule("dipVolts","V",0,50,1,"Actual lowered supply plateau, not forced internal shutdown bit"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed ambient independent of die initialization"),
            Rule("pulseKelvin","K",100,1000,350,"Actual prescribed chamber pulse temperature"),
            Rule("eventFraction","1",.05,.6,.3,"Actual enable/brownout/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.65,"Actual source event recovery fraction"),
            Rule("dwellSeconds","s",1e-8,.1,5e-6,"Independent selected-channel program dwell"),
            Rule("duration","s",1e-6,.1,20e-6,"Actual finite retained observation window"),
            Rule("maximumStep","s",1e-10,.001,50e-9,"Actual shared graph time cap"),
            Rule("bodyLength","m",.003,.05,.012,"Independent educational fixed ten-lead body length"),
            Rule("bodyWidth","m",.002,.03,.006,"Independent fixed body width"),
            Rule("bodyHeight","m",.0005,.02,.003,"Independent fixed body height"),
            Rule("leadReach","m",.0005,.02,.003,"Actual fixed external lead extension"),
            Rule("leadRadius","m",.00005,.001,.0002,"Independent fixed terminal radius")
        });
        public MuxDesign(AnalogMultiplexerModel model,MuxExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known actual multiplexer experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("mux-circuit."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered explicit source event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Actual shared mux window/step outside declared budget.");
            if(V("dwellSeconds")<4*Step||Duration/V("dwellSeconds")>256) throw new ArgumentException("Explicit channel program must fit actual retained edge budget.");
            if(V("supplyVolts")>model.V("maximumSupply")) throw new ArgumentException("Actual supply source setpoint exceeds support.");
            model.RequireKelvin(V("ambientKelvin"));
            model.RequireKelvin(V("pulseKelvin"));
            if(V("leadRadius")*12>=V("bodyLength")) throw new ArgumentException("Fixed ten-pin package must keep distinct endpoints.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var value=Inputs.Export().Single(p=>p.Name==key);
            if(value.Unit!=unit) throw new ArgumentException("Exact explicit mux circuit units required.");
            return ParameterSpec.Exact(name,unit,value.Typ,value.Provenance);
        }
        public MuxDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual mux external coefficient required.");
            return new MuxDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static MuxDesign Educational(MuxExperiment experiment=MuxExperiment.Scan)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational finite-source four-channel multiplexer experiment; not manufacturer settling, charge injection or crosstalk qualification");
            var model=AnalogMultiplexerModel.Educational();
            if(experiment==MuxExperiment.SupplyDip) model=model.With("signalOverVolts",5,evidence);
            if(experiment==MuxExperiment.HotStart) model=model.With("initialKelvin",350,evidence);
            if(experiment==MuxExperiment.AmbientPulse) model=model.With("thermalCapacity",1e-6,evidence);
            var design=new MuxDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==MuxExperiment.HighImpedanceHold) design=design.With("loadOhms",1e10,evidence);
            if(experiment==MuxExperiment.FastSelect) design=design.With("dwellSeconds",.5e-6,evidence);
            return design;
        }
    }
}
