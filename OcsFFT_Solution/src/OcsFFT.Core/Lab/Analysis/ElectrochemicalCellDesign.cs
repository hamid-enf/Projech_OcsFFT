using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ElectrochemicalCellExperiment { ResistiveDischarge, FiniteCharger, LoadPulse, ChargePulse, PolarizationRecovery, HotStart, ColdStart, AmbientPulse, LowCharge, PrechargedPolarization }
    public sealed class ElectrochemicalCellDesign
    {
        public ElectrochemicalCellModel Model { get; }
        public ElectrochemicalCellExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("chargerVolts","V",0,100,4.2,"Actual finite charger EMF; no SOC controller or ideal current charging implied"),
            Rule("afterVolts","V",0,100,3.5,"Actual changed Thevenin charger/load-branch EMF"),
            Rule("chargerOhms","ohm",.001,1e6,1,"Actual source internal resistance"),
            Rule("ballastOhms","ohm",.001,1e9,2,"Actual external charger ballast"),
            Rule("loadOhms","ohm",.01,1e14,10,"Actual parallel electrical load"),
            Rule("pulseOhms","ohm",.01,1e12,5,"Actual finite Thevenin pulse branch resistance"),
            Rule("outputFarads","F",1e-12,.1,1e-6,"Actual external output capacitor"),
            Rule("initialVolts","V",0,100,3.8,"Explicit initial external field voltage; need not match OCV"),
            Rule("ambientKelvin","K",100,1000,298.15,"Prescribed actual chamber temperature"),
            Rule("pulseKelvin","K",100,1000,330,"Prescribed changed chamber temperature"),
            Rule("eventFraction","1",.05,.6,.25,"First actual charger/load/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.7,"Actual restoration event fraction"),
            Rule("duration","s",.0001,1,.1,"Retained window; short laboratory cell charge inventory remains explicit"),
            Rule("maximumStep","s",1e-9,.01,.00002,"Common electrical/polarization/chemical/thermal cap"),
            Rule("bodyLength","m",.004,.2,.04,"Independent fixed prismatic case length"),
            Rule("bodyWidth","m",.002,.1,.025,"Independent fixed prismatic case width"),
            Rule("bodyHeight","m",.002,.1,.01,"Independent fixed prismatic case height"),
            Rule("leadReach","m",.001,.04,.006,"Independent fixed tab reach"),
            Rule("leadRadius","m",.00005,.002,.0005,"Independent round-equivalent electrical tab radius")
        });
        public ElectrochemicalCellDesign(ElectrochemicalCellModel model,ElectrochemicalCellExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Exact named cell experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("electrochemical-cell-circuit."+experiment,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual source/chamber event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Bounded common cell integration budget required.");
            model.RequireAmbient(V("ambientKelvin"));
            model.RequireAmbient(V("pulseKelvin"));
            model.RequirePins(pin=>pin=="P"?V("initialVolts"):0);
            if(V("leadRadius")*4>=Math.Min(V("bodyWidth"),V("bodyHeight"))) throw new ArgumentException("Fixed electrical tabs must fit independent body envelope.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact retained cell circuit units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public ElectrochemicalCellDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent cell circuit coefficient required.");
            return new ElectrochemicalCellDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ElectrochemicalCellDesign Educational(ElectrochemicalCellExperiment experiment=ElectrochemicalCellExperiment.ResistiveDischarge)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit finite-charge two-polarization cell fixture, not a commercial battery or charger qualification");
            var model=ElectrochemicalCellModel.Educational();
            if(experiment==ElectrochemicalCellExperiment.HotStart) model=model.With("initialKelvin",350,evidence);
            if(experiment==ElectrochemicalCellExperiment.ColdStart) model=model.With("initialKelvin",270,evidence);
            if(experiment==ElectrochemicalCellExperiment.LowCharge) model=model.With("initialFraction",.08,evidence);
            if(experiment==ElectrochemicalCellExperiment.PolarizationRecovery||experiment==ElectrochemicalCellExperiment.PrechargedPolarization)
                model=model.With("initialFastVolts",.15,evidence).With("initialSlowVolts",.2,evidence);
            var design=new ElectrochemicalCellDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==ElectrochemicalCellExperiment.FiniteCharger||experiment==ElectrochemicalCellExperiment.ChargePulse) design=design.With("loadOhms",1e8,evidence);
            if(experiment==ElectrochemicalCellExperiment.PolarizationRecovery) design=design.With("loadOhms",1e10,evidence);
            return design;
        }
    }
}
