using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ThermoelectricExperiment { Cooling, HeatingReversal, Generation, MatchedLoad, ThermalPulse, WeakHotContact, InsulatedFaces, InitialGradient, VoltagePulse }
    public sealed class ThermoelectricDesign
    {
        public ThermoelectricModel Model { get; }
        public ThermoelectricExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("sourceVolts","V",-100,100,2,"Actual finite electrical source EMF, not commanded current"),
            Rule("afterVolts","V",-100,100,-2,"Actual reversal/pulse second source EMF"),
            Rule("sourceOhms","ohm",.001,1e9,.2,"Actual finite source internal resistance"),
            Rule("loadOhms","ohm",.001,1e12,1000000,"Actual parallel electrical load, including generator experiments"),
            Rule("reservoirFarads","F",1e-12,1,1e-5,"Actual external terminal reservoir"),
            Rule("initialVolts","V",-100,100,0,"Explicit terminal field initialization"),
            Rule("ambientKelvin","K",100,1000,298.15,"Prescribed chamber; model offsets define two reservoirs"),
            Rule("pulseKelvin","K",100,1000,320,"Chamber pulse plateau"),
            Rule("eventFraction","1",.05,.6,.3,"First source/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.7,"Source/chamber recovery fraction"),
            Rule("duration","s",.001,100,1,"Actual electrothermal observation window"),
            Rule("maximumStep","s",1e-8,.1,.0001,"Common circuit, magnetic and thermal step cap"),
            Rule("bodyLength","m",.005,.1,.025,"Fixed ceramic plate length"),
            Rule("bodyWidth","m",.005,.1,.025,"Fixed ceramic plate width"),
            Rule("bodyHeight","m",.001,.03,.004,"Fixed sandwich total thickness"),
            Rule("leadReach","m",.001,.03,.008,"Fixed electrical lead reach"),
            Rule("leadRadius","m",.00005,.002,.0005,"Fixed electrical lead radius")
        });
        public ThermoelectricDesign(ThermoelectricModel model,ThermoelectricExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known independent thermoelectric experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("thermoelectric-circuit."+experiment,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered actual event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Explicit common-step budget required.");
            foreach(double volts in new[] {V("sourceVolts"),V("afterVolts"),V("initialVolts")})
                if(Math.Abs(volts)>model.V("maximumVolts")) throw new ArgumentException("Electrical source/initial voltage outside model support.");
            model.RequireAmbient(V("ambientKelvin"));
            model.RequireAmbient(V("pulseKelvin"));
            if(V("leadRadius")*8>=V("bodyWidth")) throw new ArgumentException("Distinct fixed electrical lead geometry required.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact physical circuit units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public ThermoelectricDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing circuit coefficient required.");
            return new ThermoelectricDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ThermoelectricDesign Educational(ThermoelectricExperiment experiment=ThermoelectricExperiment.Cooling)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent two-face thermoelectric exercise; no manufacturer cooling/generation rating");
            var model=ThermoelectricModel.Educational();
            if(experiment==ThermoelectricExperiment.Generation||experiment==ThermoelectricExperiment.MatchedLoad)
            {
                model=model.With("hotAmbientOffset",40,evidence).With("coldAmbientOffset",-10,evidence);
                model=model.With("initialHotKelvin",338.15,evidence).With("initialColdKelvin",288.15,evidence);
            }
            if(experiment==ThermoelectricExperiment.WeakHotContact) model=model.With("hotAmbientConductance",.05,evidence);
            if(experiment==ThermoelectricExperiment.InsulatedFaces) model=model.With("hotAmbientConductance",0,evidence).With("coldAmbientConductance",0,evidence);
            if(experiment==ThermoelectricExperiment.InitialGradient) model=model.With("initialHotKelvin",330,evidence).With("initialColdKelvin",280,evidence);
            var design=new ThermoelectricDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==ThermoelectricExperiment.MatchedLoad) design=design.With("loadOhms",model.Resistance(model.V("initialHotKelvin"),model.V("initialColdKelvin")),evidence);
            return design;
        }
    }
}
