using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class PhotovoltaicModel
    {
        public const string Law="finite-carrier-depletion-photovoltaic-v1";
        public const string Junction="photovoltaic-junction";
        public const string Carrier="photovoltaic-excess-charge";
        public const string Temperature="photovoltaic-temperature";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("activeArea","m2",1e-8,.1,.0001,"Independent optically active area, not inferred from rendered die"),
            Rule("windowTransmission","1",0,1,.9,"Incident power fraction reaching active layer; remainder reflected/exported"),
            Rule("absorptivity","1",0,1,.8,"Fraction of transmitted light absorbed; remainder transmitted/exported"),
            Rule("quantumYield","1",0,1,.85,"Absorbed photons producing an excess electron-hole pair; unused photon energy heats die"),
            Rule("photonEv","eV",.2,10,1.65,"Monochromatic incident photon energy, not a broadband solar spectrum"),
            Rule("gapEv","eV",.1,5,1.12,"Constant excess-pair stored energy per elementary charge"),
            Rule("collectionSeconds","s",1e-9,1,.00002,"Phenomenological finite excess-charge extraction lifetime"),
            Rule("recombinationSeconds","s",1e-9,1,.0001,"First-order excess-pair recombination lifetime"),
            Rule("bimolecular","1/C/s",0,1e16,1e9,"Nonnegative quadratic charge recombination coefficient"),
            Rule("radiativeFraction","1",0,1,.1,"Fraction of recombination gap energy escaping as optical radiation"),
            Rule("initialCarrierCoulombs","C",0,.1,0,"Declared initial excess charge reservoir; not terminal electrostatic charge"),
            Rule("maximumCarrierCoulombs","C",1e-12,1,.001,"Excess-charge constitutive support, not charge clamping"),
            Rule("maximumIrradiance","W/m2",1,1e6,2000,"Actual prescribed incident irradiance support"),
            Rule("kneeVolts","V",.1,100,5.1,"Positive cathode P-to-anode N dark avalanche knee at thermal origin"),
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
        public PhotovoltaicModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered reference thermal support required.");
            RequireKelvin(V("initialKelvin"));
            if(V("photonEv")<V("gapEv")) throw new ArgumentException("Above-gap monochromatic photons required; subgap absorption law is absent.");
            if(V("maximumForwardVolts")>=V("gapEv")) throw new ArgumentException("Forward support must keep collected-pair thermalization nonnegative.");
            if(V("initialCarrierCoulombs")>V("maximumCarrierCoulombs")) throw new ArgumentException("Supported declared initial excess charge required.");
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
        public double IncidentWatts(double irradiance) => irradiance*V("activeArea");
        public double AbsorbedWatts(double irradiance) => IncidentWatts(irradiance)*V("windowTransmission")*V("absorptivity");
        public double GenerationAmps(double irradiance) => AbsorbedWatts(irradiance)*V("quantumYield")/V("photonEv");
        public double CollectedAmps(double excessCharge) => excessCharge/V("collectionSeconds");
        public double RecombinedAmps(double excessCharge) => excessCharge/V("recombinationSeconds")+V("bimolecular")*excessCharge*excessCharge;
        public double CarrierEnergy(double excessCharge) => V("gapEv")*excessCharge;
        public void RequireLight(double irradiance) => Range(irradiance,0,V("maximumIrradiance"),"Actual prescribed monochromatic irradiance support");
        public void RequireCarrier(double excessCharge) => Range(excessCharge,0,V("maximumCarrierCoulombs"),"Actual excess-pair reservoir support");
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual avalanche-reference die/chamber support");
        public void RequireAmbient(double value) => RequireKelvin(value);
        public void RequireJunction(double value) => Range(value,-V("maximumForwardVolts"),V("maximumReverseVolts"),"Actual illuminated junction-voltage support");
        public void RequirePins(Func<string,double> relative) => RequireJunction(relative("P"));
        public PhotovoltaicModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent photovoltaic coefficient required.");
            return new PhotovoltaicModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static PhotovoltaicModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent monochromatic finite-carrier photovoltaic/depletion model; no manufacturer solar-cell or photodiode calibration");
            return new PhotovoltaicModel("educational.carrier.photovoltaic",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Monochromatic illuminated two-terminal junction with cathode P and anode N. Positive cathode voltage is reverse bias; photovoltaic generation occurs at negative P-to-N voltage with positive collected current. Finite excess-pair charge has generation, collection, linear/quadratic recombination and explicit gap-energy storage. Nonlinear depletion charge, dark avalanche/forward leakage and finite lead resistance are separate. Absorbed optical input, reflected/transmitted export, radiative recombination, carrier store, electrostatic store, physical heat and chamber export are distinct. This is a bounded phenomenological collection model, not microscopic drift-diffusion, detailed-balance solar efficiency, spectrum integration, diffusion capacitance, avalanche gain, noise, damage or manufacturer qualification.";
    }
}
