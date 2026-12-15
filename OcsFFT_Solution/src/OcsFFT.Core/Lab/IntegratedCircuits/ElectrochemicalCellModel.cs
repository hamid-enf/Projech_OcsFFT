using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class ElectrochemicalCellModel
    {
        public const string Law="finite-charge-two-polarization-electrothermal-cell-v1";
        public const string Charge="cell-charge-fraction";
        public const string Fast="cell-fast-polarization";
        public const string Slow="cell-slow-polarization";
        public const string Temperature="cell-die-temperature";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("capacityCoulombs","C",.001,1e8,10,"Independent finite usable charge inventory, coulombs not ampere-hours"),
            Rule("baseVolts","V",.1,100,3.1,"Temperature-independent reversible OCV intercept"),
            Rule("slopeVolts","V",.0001,20,.8,"Positive reversible OCV slope versus normalized remaining charge"),
            Rule("plateauVolts","V",0,10,.12,"Nonnegative smooth OCV transition amplitude; no chemistry calibration inferred"),
            Rule("plateauWidth","1",.01,1,.12,"Explicit normalized charge width of tanh OCV transition"),
            Rule("seriesOhms","ohm",.0001,1e6,.15,"Actual internal series resistance at reference temperature"),
            Rule("seriesAlpha","1/K",-.01,.01,-.002,"Linear supported temperature slope of actual internal resistance"),
            Rule("fastOhms","ohm",.0001,1e7,.2,"Fast polarization branch dissipative relaxation resistance"),
            Rule("fastFarads","F",1e-8,1e6,.02,"Fast polarization branch effective storage coefficient"),
            Rule("slowOhms","ohm",.0001,1e7,.5,"Slow polarization branch dissipative relaxation resistance"),
            Rule("slowFarads","F",1e-8,1e6,.2,"Slow polarization branch effective storage coefficient"),
            Rule("pinFarads","F",0,.1,1e-7,"Independent external terminal electrostatic capacitance"),
            Rule("pinLeakOhms","ohm",1,1e16,1e9,"External insulation leakage, not a hidden SOC self-discharge path"),
            Rule("thermalCapacity","J/K",1e-6,1e7,2,"Constant lumped internal sensible heat capacity"),
            Rule("ambientConductance","W/K",0,1e5,.02,"Finite prescribed chamber thermal contact"),
            Rule("referenceKelvin","K",100,1000,298.15,"Internal resistance and sensible-energy reference origin"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit internal initial temperature"),
            Rule("initialFraction","1",.001,.999,.75,"Declared initial remaining charge; not a solved equilibrium"),
            Rule("initialFastVolts","V",-100,100,0,"Explicit initial fast polarization voltage"),
            Rule("initialSlowVolts","V",-100,100,0,"Explicit initial slow polarization voltage"),
            Rule("minimumFraction","1",0,.99,.02,"Lower charge support; not a discharge cutoff or damage event"),
            Rule("maximumFraction","1",.01,1,.98,"Upper charge support; not a charger or BMS clamp"),
            Rule("minimumKelvin","K",100,999,250,"Lower temperature support of declared resistance law"),
            Rule("maximumKelvin","K",101,1000,400,"Upper support, not thermal runaway or safety rating"),
            Rule("maximumPolarization","V",.001,100,2,"Signed fast/slow polarization support, not a voltage clamp"),
            Rule("maximumVolts","V",.1,1000,10,"Signed actual terminal support"),
            Rule("maximumAmps","A",.001,1e5,20,"Signed electrochemical and total terminal-current support, not limiting"),
            Rule("maximumStep","s",1e-9,.1,.00002,"Shared polarization/charge/electrical/thermal cap")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public ElectrochemicalCellModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumFraction")>=V("maximumFraction")||V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered explicit cell charge/thermal support required.");
            RequireFraction(V("initialFraction"));
            RequireKelvin(V("initialKelvin"));
            RequirePolarization(V("initialFastVolts"));
            RequirePolarization(V("initialSlowVolts"));
            foreach(double t in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(SeriesResistance(t)<=0) throw new ArgumentException("Positive internal series resistance throughout thermal support required.");
            foreach(double fraction in new[] {V("minimumFraction"),V("maximumFraction")})
                if(OpenCircuitVolts(fraction)<=0||OpenCircuitVolts(fraction)>=V("maximumVolts")) throw new ArgumentException("Positive supported reversible OCV over charge domain required.");
        }
        public double V(string key) => Inputs[key];
        public double OpenCircuitVolts(double fraction) => V("baseVolts")+V("slopeVolts")*fraction+V("plateauVolts")*Math.Tanh((fraction-.5)/V("plateauWidth"));
        public double OpenCircuitSlope(double fraction)
        {
            double t=Math.Tanh((fraction-.5)/V("plateauWidth"));
            return V("slopeVolts")+V("plateauVolts")*(1-t*t)/V("plateauWidth");
        }
        public double SeriesResistance(double kelvin) => V("seriesOhms")*(1+V("seriesAlpha")*(kelvin-V("referenceKelvin")));
        private static double LogCosh(double x)
        {
            double a=Math.Abs(x);
            return a+Math.Log(1+Math.Exp(-2*a))-Math.Log(2);
        }
        public double ChemicalEnergy(double fraction)
        {
            double w=V("plateauWidth");
            double primitive=V("baseVolts")*fraction+.5*V("slopeVolts")*fraction*fraction+V("plateauVolts")*w*(LogCosh((fraction-.5)/w)-LogCosh(-.5/w));
            return V("capacityCoulombs")*primitive;
        }
        public double DeliveredAmps(double terminal,double fraction,double fast,double slow,double kelvin)
            => (OpenCircuitVolts(fraction)-fast-slow-terminal)/SeriesResistance(kelvin);
        public double PolarizationEnergy(double fast,double slow) => .5*V("fastFarads")*fast*fast+.5*V("slowFarads")*slow*slow;
        public double PolarizationHeat(double fast,double slow) => fast*fast/V("fastOhms")+slow*slow/V("slowOhms");
        public void RequireFraction(double value) => Range(value,V("minimumFraction"),V("maximumFraction"),"Actual remaining-charge support; no BMS cutoff is invented");
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual cell/chamber thermal support");
        public void RequireAmbient(double value) => RequireKelvin(value);
        public void RequirePolarization(double value) => Range(value,-V("maximumPolarization"),V("maximumPolarization"),"Actual signed polarization support");
        public void RequirePins(Func<string,double> relative) => Range(relative("P"),-V("maximumVolts"),V("maximumVolts"),"Actual cell terminal voltage support");
        public ElectrochemicalCellModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent electrochemical coefficient required.");
            return new ElectrochemicalCellModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ElectrochemicalCellModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent finite-charge two-RC electrothermal cell; not lithium-ion, lead-acid or manufacturer calibration");
            return new ElectrochemicalCellModel("educational.finite-charge.cell",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Two-terminal rechargeable finite-charge cell. Positive electrochemical current leaves P and depletes remaining charge; positive current entering P charges it. Actual terminal voltage follows monotone reversible OCV, two dissipative polarization stores and supported R(T). Chemical energy is the exact charge integral of OCV; OCV is deliberately temperature independent so no hidden entropic heat is invented. Physical ohmic/polarization/insulation heat enters one thermal lump. Numerical charge/polarization BE defects are not heaters. No coulombic inefficiency, capacity fade, hysteresis, diffusion PDE, gas, dendrites, thermal runaway, BMS, safety cutoff or manufacturer chemistry is implied.";
    }
}
