using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum DifferentialBusExperiment { PointToPoint, Turnaround, Contention, BiasedIdle, OpenTermination, GroundOffset, EnableCycle, ThermalTrip }
    public sealed class DifferentialBusDesign
    {
        public DifferentialLinkModel Local { get; }
        public DifferentialLinkModel Remote { get; }
        public DifferentialBusExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("supplyVolts","V",1,24,5,"Independent actual finite supply setpoint for each board"),
            Rule("supplyOhms","ohm",.001,100,.3,"Each actual local supply output resistance"),
            Rule("logicOhms","ohm",.01,1e6,50,"Each actual D/DE/REN source output resistance"),
            Rule("receiverLoad","ohm",1,1e10,10000,"Actual RO-to-local-return load per receiver"),
            Rule("receiverFarads","F",0,1e-5,30e-12,"Actual external RO load C, independent of internal pin storage"),
            Rule("conductorOhms","ohm",.001,1000,1,"Each A/B conductor total series resistance"),
            Rule("conductorHenries","H",0,.1,2e-6,"Each A/B lumped series inductance; zero explicitly selects an R-only branch"),
            Rule("conductorFarads","F",1e-12,1e-4,1e-9,"Each endpoint A/B shunt C to actual board return; finite lumped ladder, not a distributed line"),
            Rule("differentialFarads","F",1e-12,1e-4,1e-9,"Actual far-end A-to-B external field storage"),
            Rule("terminationOhms","ohm",1,1e9,120,"Independent far-end A-to-B termination resistor"),
            Rule("idleBiasOhms","ohm",1,1e10,680,"Optional actual A-to-VDD/B-to-VSS bias resistors, never a receiver decision override"),
            Rule("returnOhms","ohm",.001,100,1,"Finite board-return connection/source impedance"),
            Rule("groundOffsetVolts","V",-10,10,2,"Explicit remote return source EMF in ground-offset experiment"),
            Rule("inputDecoupling","F",1e-10,.1,1e-6,"Each independent actual input reservoir"),
            Rule("inputEsr","ohm",.001,1000,.2,"Each independent supply reservoir series resistance"),
            Rule("eventFraction","1",.05,.6,.3,"Explicit turnaround/enable source event start fraction"),
            Rule("recoveryFraction","1",.2,.95,.65,"Explicit turnaround/enable event recovery fraction"),
            Rule("bitSeconds","s",1e-8,.1,20e-6,"Explicit finite data plateau duration, not protocol baud compliance"),
            Rule("duration","s",1e-6,.1,200e-6,"Actual retained bus observation window"),
            Rule("maximumStep","s",1e-10,1e-4,2e-7,"Actual common maximum integration interval"),
            Rule("ambientKelvin","K",100,1000,298.15,"Independent prescribed local/remote ambient"),
            Rule("bodyLength","m",.003,.05,.010,"Independent educational eight-pin body length"),
            Rule("bodyWidth","m",.002,.03,.006,"Independent educational fixed body width"),
            Rule("bodyHeight","m",.0005,.02,.003,"Independent fixed body height"),
            Rule("leadReach","m",.0005,.02,.003,"Independent fixed lead extension"),
            Rule("leadRadius","m",.00005,.001,.0002,"Independent fixed lead radius; no inferred on resistance")
        });
        public DifferentialBusDesign(DifferentialLinkModel local,DifferentialLinkModel remote,DifferentialBusExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Local=local??throw new ArgumentNullException(nameof(local));
            Remote=remote??throw new ArgumentNullException(nameof(remote));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known independent differential bus experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("differential-bus."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(Duration/Step>12000) throw new ArgumentException("Actual shared bus exceeds conservative endpoint budget.");
            if(Step>Math.Min(local.V("maximumStep"),remote.V("maximumStep"))) throw new ArgumentException("Shared bus step exceeds an independently declared transceiver cap.");
            if(V("bitSeconds")<8*Step||Duration/V("bitSeconds")>512) throw new ArgumentException("Explicit data plateaus must fit retained time/edge budget.");
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered explicit bus source events required.");
            if(V("supplyVolts")>Math.Min(local.V("maximumSupply"),remote.V("maximumSupply"))) throw new ArgumentException("Actual finite source setpoints exceed independent link supply support.");
            local.RequireKelvin(V("ambientKelvin"));
            remote.RequireKelvin(V("ambientKelvin"));
            if(V("leadRadius")*10>=Math.Min(V("bodyLength"),V("bodyWidth"))) throw new ArgumentException("Independent eight-pin body must retain distinct fixed terminals.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var original=Inputs.Export().Single(p=>p.Name==key);
            if(original.Unit!=unit) throw new ArgumentException("No implicit bus construction unit conversion.");
            return ParameterSpec.Exact(name,unit,original.Typ,original.Provenance);
        }
        public DifferentialBusDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual differential bus coefficient required.");
            return new DifferentialBusDesign(Local,Remote,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public DifferentialBusDesign WithModels(DifferentialLinkModel local,DifferentialLinkModel remote) => new DifferentialBusDesign(local,remote,Experiment,Inputs.Export());
        public static DifferentialBusDesign Educational(DifferentialBusExperiment experiment=DifferentialBusExperiment.PointToPoint)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational shared differential bus, finite power/control sources, lumped conductor fields and independent geometry; no commercial standard compliance");
            var local=DifferentialLinkModel.Educational();
            var remote=DifferentialLinkModel.Educational();
            if(experiment==DifferentialBusExperiment.ThermalTrip)
                local=local.With("initialKelvin",430,evidence).With("thermalCapacity",1e-6,evidence);
            return new DifferentialBusDesign(local,remote,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
    }
}
