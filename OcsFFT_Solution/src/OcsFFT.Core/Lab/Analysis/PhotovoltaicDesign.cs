using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PhotovoltaicExperiment { LightStartup, LightPulse, DarkRecovery, PhotovoltaicLoad, ReverseBiasedDetector, BiasStep, LoadStep, HotStart, AmbientPulse, StoredCarrierRelease }
    public sealed class PhotovoltaicDesign
    {
        public PhotovoltaicModel Model { get; }
        public PhotovoltaicExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("irradiance","W/m2",0,100000,800,"Actual incident monochromatic optical boundary before illumination event"),
            Rule("afterIrradiance","W/m2",0,100000,1200,"Actual changed optical boundary"),
            Rule("sourceVolts","V",-.65,100,0,"Actual optional electrical bias EMF; positive is reverse bias"),
            Rule("afterVolts","V",-.65,100,2,"Actual bias-step EMF"),
            Rule("sourceOhms","ohm",.001,1e6,10,"Actual finite electrical bias driver series resistance"),
            Rule("biasOhms","ohm",.1,1e12,1000000,"Explicit ballast to bias source; absent entirely in photovoltaic-load experiment"),
            Rule("loadOhms","ohm",1,1e14,10,"Actual electrical load across cathode/anode"),
            Rule("switchedLoadOhms","ohm",1,1e12,10,"Finite Thevenin load-step branch resistance"),
            Rule("outputFarads","F",1e-13,.1,1e-8,"Actual external electrical reservoir"),
            Rule("initialVolts","V",-.65,100,0,"Explicit initial external reservoir voltage"),
            Rule("ambientKelvin","K",100,1000,298.15,"Actual prescribed chamber Kelvin"),
            Rule("pulseKelvin","K",100,1000,330,"Changed chamber Kelvin"),
            Rule("eventFraction","1",.05,.6,.25,"First actual illumination/bias/chamber event fraction"),
            Rule("recoveryFraction","1",.2,.95,.65,"Restoration event fraction"),
            Rule("duration","s",1e-6,.1,.0005,"Actual retained window, not equilibrium assumption"),
            Rule("maximumStep","s",1e-10,.001,1e-7,"Shared circuit/carrier/depletion/thermal cap"),
            Rule("bodyLength","m",.002,.2,.015,"Independent encapsulated package length"),
            Rule("bodyWidth","m",.002,.2,.012,"Independent encapsulated package width"),
            Rule("bodyHeight","m",.001,.03,.003,"Independent fixed package thickness"),
            Rule("leadReach","m",.001,.04,.006,"Independent fixed lead reach"),
            Rule("leadRadius","m",.00005,.001,.00025,"Independent fixed lead radius")
        });
        public PhotovoltaicDesign(PhotovoltaicModel model,PhotovoltaicExperiment experiment,IEnumerable<ParameterSpec> values)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Exact named photovoltaic experiment required.");
            Experiment=experiment;
            Inputs=new InstrumentedInputs("photovoltaic-circuit."+experiment,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("eventFraction")>=V("recoveryFraction")) throw new ArgumentException("Ordered optical/electrical event fractions required.");
            if(Step>model.V("maximumStep")||Duration/Step>12000||Duration<10*Step) throw new ArgumentException("Bounded common integration inventory required.");
            model.RequireAmbient(V("ambientKelvin"));
            model.RequireAmbient(V("pulseKelvin"));
            model.RequireLight(V("irradiance"));
            model.RequireLight(V("afterIrradiance"));
            model.RequireJunction(V("initialVolts"));
            if(V("leadRadius")*4>=Math.Min(V("bodyWidth"),V("bodyHeight"))) throw new ArgumentException("Fixed leads must fit independent package envelope.");
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public ParameterSpec Scalar(string key,string name,string unit)
        {
            var scalar=Inputs.Export().Single(p=>p.Name==key);
            if(scalar.Unit!=unit) throw new ArgumentException("Exact circuit scalar units required.");
            return ParameterSpec.Exact(name,unit,scalar.Typ,scalar.Provenance);
        }
        public PhotovoltaicDesign With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent photovoltaic circuit coefficient required.");
            return new PhotovoltaicDesign(Model,Experiment,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static PhotovoltaicDesign Educational(PhotovoltaicExperiment experiment=PhotovoltaicExperiment.PhotovoltaicLoad)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit monochromatic finite-carrier photovoltaic/detector circuit; no manufacturer calibration");
            var model=PhotovoltaicModel.Educational();
            if(experiment==PhotovoltaicExperiment.HotStart) model=model.With("initialKelvin",350,evidence);
            if(experiment==PhotovoltaicExperiment.StoredCarrierRelease) model=model.With("initialCarrierCoulombs",1e-7,evidence);
            var design=new PhotovoltaicDesign(model,experiment,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
            if(experiment==PhotovoltaicExperiment.ReverseBiasedDetector||experiment==PhotovoltaicExperiment.BiasStep) design=design.With("sourceVolts",3,evidence).With("biasOhms",100,evidence).With("loadOhms",100000,evidence);
            if(experiment==PhotovoltaicExperiment.StoredCarrierRelease) design=design.With("irradiance",0,evidence).With("afterIrradiance",0,evidence);
            return design;
        }
    }
}
