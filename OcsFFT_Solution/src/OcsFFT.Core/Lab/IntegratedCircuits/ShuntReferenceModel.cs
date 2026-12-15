using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class ShuntReferenceModel
    {
        public const string Law="finite-lead-depletion-avalanche-shunt-v1";
        public const string Junction="shunt-reference-junction";
        public const string Temperature="shunt-reference-temperature";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("kneeVolts","V",.1,100,5.1,"Positive cathode P-to-anode N avalanche knee at thermal origin"),
            Rule("kneeSlope","V/K",-.05,.05,.001,"Explicit linear avalanche-knee temperature slope"),
            Rule("avalancheSiemens","S",1e-6,100,.05,"High-overdrive avalanche differential conductance"),
            Rule("kneeRounding","V",1e-5,10,.05,"Smooth onset overdrive; Iav=G*y²/(y+s) for y=max(Vj-Vk,0)"),
            Rule("forwardAmps","A",1e-18,.001,1e-12,"Fixed forward saturation coefficient; no hidden temperature-dependent Is fit"),
            Rule("ideality","1",1,4,1.5,"Forward exponential thermal-voltage factor"),
            Rule("junctionLeakOhms","ohm",1,1e16,1e9,"Junction parallel leakage"),
            Rule("leadOhms","ohm",.001,1e6,2,"Finite internal contact/lead electrical resistance"),
            Rule("leadAlpha","1/K",0,.01,.003,"Linear lead resistance thermal slope"),
            Rule("zeroFarads","F",1e-15,.01,1e-9,"Junction zero-bias depletion capacitance"),
            Rule("builtInVolts","V",.01,10,.7,"Depletion potential scale; reverse C=C0/sqrt(1+Vj/phi)"),
            Rule("pinFarads","F",0,.01,5e-12,"Separate external terminal capacitance"),
            Rule("pinLeakOhms","ohm",1,1e16,1e11,"External insulation leakage to N, independent of junction"),
            Rule("thermalCapacity","J/K",1e-7,1e4,.02,"Lumped die/contact sensible thermal capacity"),
            Rule("ambientConductance","W/K",0,1000,.01,"Actual die-to-prescribed-chamber finite thermal path"),
            Rule("referenceKelvin","K",100,1000,298.15,"Knee and lead thermal origin"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit initial die temperature"),
            Rule("initialJunctionVolts","V",-1,100,0,"Explicit junction field initialization; not a nominal reference source"),
            Rule("minimumKelvin","K",100,999,200,"Lower die/chamber constitutive support"),
            Rule("maximumKelvin","K",101,1000,500,"Upper support, not damage/shutdown prediction"),
            Rule("maximumReverseVolts","V",.1,200,20,"Positive terminal/junction support, not an avalanche breakdown limit"),
            Rule("maximumForwardVolts","V",.01,2,.65,"Negative terminal/junction magnitude support"),
            Rule("maximumAmps","A",.00001,100,1,"Total terminal/lead/junction current support, not limiting"),
            Rule("maximumStep","s",1e-10,.01,1e-7,"Common circuit/depletion/thermal step cap")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public ShuntReferenceModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered reference thermal support required.");
            RequireKelvin(V("initialKelvin"));
            RequireJunction(V("initialJunctionVolts"));
            foreach(double t in new[] {V("minimumKelvin"),V("maximumKelvin")})
            {
                if(Knee(t)<=0||Knee(t)>=V("maximumReverseVolts")) throw new ArgumentException("Positive supported avalanche knee required throughout thermal window.");
                if(LeadResistance(t)<=0) throw new ArgumentException("Positive lead resistance throughout thermal support required.");
                if(V("maximumForwardVolts")/ThermalVoltage(t)>70) throw new ArgumentException("Forward exponential support exceeds explicit numerical range.");
            }
        }
        public double V(string key) => Inputs[key];
        public double Knee(double kelvin) => V("kneeVolts")+V("kneeSlope")*(kelvin-V("referenceKelvin"));
        public double LeadResistance(double kelvin) => V("leadOhms")*(1+V("leadAlpha")*(kelvin-V("referenceKelvin")));
        public double ThermalVoltage(double kelvin) => 8.617333262145e-5*V("ideality")*kelvin;
        public double Avalanche(double volts,double kelvin)
        {
            double over=Math.Max(0,volts-Knee(kelvin));
            return V("avalancheSiemens")*over*over/(over+V("kneeRounding"));
        }
        public double Forward(double volts,double kelvin)
            => volts<0?-V("forwardAmps")*(Math.Exp(-volts/ThermalVoltage(kelvin))-1):0;
        public double ConductiveCurrent(double volts,double kelvin) => Avalanche(volts,kelvin)+Forward(volts,kelvin)+volts/V("junctionLeakOhms");
        public double Capacitance(double volts) => volts<=0?V("zeroFarads"):V("zeroFarads")/Math.Sqrt(1+volts/V("builtInVolts"));
        public double Charge(double volts)
        {
            if(volts<=0) return V("zeroFarads")*volts;
            double ratio=volts/V("builtInVolts"),u=ratio/(Math.Sqrt(1+ratio)+1);
            return 2*V("zeroFarads")*V("builtInVolts")*u;
        }
        public double Energy(double volts)
        {
            if(volts<=0) return .5*V("zeroFarads")*volts*volts;
            double ratio=volts/V("builtInVolts"),u=ratio/(Math.Sqrt(1+ratio)+1);
            return 2*V("zeroFarads")*V("builtInVolts")*V("builtInVolts")*(u*u+u*u*u/3);
        }
        public double Conductance(double volts,double kelvin)
        {
            double over=Math.Max(0,volts-Knee(kelvin)),s=V("kneeRounding");
            double avalanche=V("avalancheSiemens")*over*(over+2*s)/((over+s)*(over+s));
            double forward=volts<0?V("forwardAmps")*Math.Exp(-volts/ThermalVoltage(kelvin))/ThermalVoltage(kelvin):0;
            return avalanche+forward+1/V("junctionLeakOhms");
        }
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual avalanche-reference die/chamber support");
        public void RequireAmbient(double value) => RequireKelvin(value);
        public void RequireJunction(double value) => Range(value,-V("maximumForwardVolts"),V("maximumReverseVolts"),"Actual shunt junction-voltage support");
        public void RequirePins(Func<string,double> relative) => RequireJunction(relative("P"));
        public ShuntReferenceModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent shunt-reference coefficient required.");
            return new ShuntReferenceModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ShuntReferenceModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent phenomenological avalanche-shunt/depletion model; not manufacturer Zener, bandgap or buried-reference calibration");
            return new ShuntReferenceModel("educational.depletion.shunt-reference",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Passive two-terminal cathode P/anode N avalanche shunt, not an ideal voltage source. A finite internal lead resistor and nonlinear depletion charge are solved with actual terminal loading and die temperature. Reverse onset is a smooth educational conductance law; forward polarity has a supported exponential branch. Junction charge/energy use consistent C(V) integrals independent of temperature. Joule, junction and insulation powers heat one thermal lump. No bandgap transistor network, avalanche buildup delay, diffusion storage, microscopic multiplication, noise, tunnelling, damage, precision trim, aging or manufacturer reference stability is inferred.";
    }
}
