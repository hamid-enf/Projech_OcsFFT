using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class ThermoelectricModel
    {
        public const string Law="reciprocal-two-face-thermoelectric-v1";
        public const string Current="thermoelectric-branch-current";
        public const string Hot="thermoelectric-hot-face";
        public const string Cold="thermoelectric-cold-face";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("seebeck","V/K",-.2,.2,.045,"Signed constant module Seebeck coefficient; reciprocal Peltier coefficient alpha*T"),
            Rule("resistance","ohm",.001,1e6,2,"Series electrical resistance at reference mean temperature"),
            Rule("resistanceAlpha","1/K",-.001,.01,.003,"Linear mean-face electrical resistance slope"),
            Rule("referenceKelvin","K",100,1000,298.15,"Electrical resistance temperature origin"),
            Rule("conductance","W/K",1e-6,1000,.6,"Internal hot-to-cold conductive thermal path"),
            Rule("hotCapacity","J/K",1e-6,1e5,2,"Hot-face lumped sensible heat capacity"),
            Rule("coldCapacity","J/K",1e-6,1e5,2,"Cold-face lumped sensible heat capacity"),
            Rule("hotAmbientConductance","W/K",0,1e4,1,"Hot-face prescribed reservoir contact"),
            Rule("coldAmbientConductance","W/K",0,1e4,1,"Cold-face prescribed reservoir contact"),
            Rule("hotAmbientOffset","K",-500,500,0,"Hot reservoir offset from actual prescribed chamber"),
            Rule("coldAmbientOffset","K",-500,500,0,"Cold reservoir offset from actual prescribed chamber"),
            Rule("inductance","H",1e-9,10,.001,"Real series branch magnetic storage; current never assigned algebraically"),
            Rule("pinFarads","F",0,.1,1e-6,"Parallel terminal field independent of thermoelectric branch"),
            Rule("leakOhms","ohm",1,1e16,1e9,"Parallel terminal insulation leakage; heat split equally between faces"),
            Rule("initialCurrent","A",-100,100,0,"Explicit series current initialization"),
            Rule("initialHotKelvin","K",100,1000,298.15,"Explicit hot-face initial energy"),
            Rule("initialColdKelvin","K",100,1000,298.15,"Explicit cold-face initial energy"),
            Rule("minimumKelvin","K",100,999,200,"Face and reservoir lower constitutive support"),
            Rule("maximumKelvin","K",101,1000,500,"Face and reservoir upper constitutive support"),
            Rule("maximumVolts","V",.01,1000,30,"Signed terminal-voltage support, not clamp"),
            Rule("maximumAmps","A",.001,1000,30,"Signed total terminal-current support, not limiting"),
            Rule("maximumStep","s",1e-8,1,.0001,"Common circuit/thermal integration cap")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public ThermoelectricModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered thermal support required.");
            RequireKelvin(V("initialHotKelvin"));
            RequireKelvin(V("initialColdKelvin"));
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(Resistance(kelvin,kelvin)<=0) throw new ArgumentException("Positive resistance throughout declared temperature support required.");
            if(Math.Abs(V("initialCurrent"))>V("maximumAmps")) throw new ArgumentException("Initial branch current exceeds declared support.");
        }
        public double V(string key) => Inputs[key];
        public double Resistance(double hot,double cold) => V("resistance")*(1+V("resistanceAlpha")*((hot+cold)*.5-V("referenceKelvin")));
        public double Emf(double hot,double cold) => V("seebeck")*(hot-cold);
        public void RequireKelvin(double kelvin) => Range(kelvin,V("minimumKelvin"),V("maximumKelvin"),"Actual thermoelectric face/reservoir support");
        public void RequirePins(Func<string,double> relative) => Range(relative("P"),-V("maximumVolts"),V("maximumVolts"),"Actual thermoelectric P-to-N support");
        public void RequireAmbient(double chamber)
        {
            RequireKelvin(chamber+V("hotAmbientOffset"));
            RequireKelvin(chamber+V("coldAmbientOffset"));
        }
        public ThermoelectricModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing reciprocal model coefficient required.");
            return new ThermoelectricModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ThermoelectricModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent reciprocal constant-Seebeck two-face module; not manufacturer calibration");
            return new ThermoelectricModel("educational.two-face.thermoelectric",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Two-terminal reciprocal thermoelectric module with actual magnetic branch current and two independently solved thermal faces. Positive current P-to-N transports alpha*T from cold to hot. Electrical voltage opposes alpha*(Th-Tc); Joule heat splits equally. Internal thermal conduction, both finite reservoir contacts and parallel terminal field/leakage are explicit. Constant alpha implies zero Thomson coefficient; no temperature-dependent alpha, spatial leg temperature profile, radiation, thermal expansion, contact degradation or commercial cooling rating is inferred. Hot/cold are fixed geometric names and may invert in temperature. Reservoirs are prescribed energy boundaries, not simulated infinite heatsinks hidden from the ledger.";
    }
}
