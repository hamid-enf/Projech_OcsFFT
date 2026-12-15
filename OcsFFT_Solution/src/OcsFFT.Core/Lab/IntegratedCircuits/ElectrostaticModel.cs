using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class ElectrostaticModel
    {
        public const string Law="variable-gap-charge-energy-electrostatic-v1";
        public const string Position="electrostatic-displacement";
        public const string Velocity="electrostatic-velocity";
        public const string Absorption="electrostatic-absorption-volts";
        public const string Temperature="electrostatic-temperature";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("gapFarads","F",1e-13,.01,1e-9,"Declared zero-displacement gap capacitance; independent of display plate area"),
            Rule("parasiticFarads","F",1e-14,.01,1e-10,"Fixed terminal capacitance that contributes no mechanical force"),
            Rule("restGap","m",1e-6,.02,.001,"Actual zero-coordinate electrical plate separation"),
            Rule("minimumGap","m",1e-7,.01,.0002,"Strict positive constitutive clearance; not an impact stop or breakdown rating"),
            Rule("mass","kg",1e-9,100,.00001,"Actual lumped moving mechanical mass"),
            Rule("spring","N/m",.001,1e10,10,"Positive linear restoring stiffness"),
            Rule("cubicSpring","N/m3",0,1e20,1e7,"Nonnegative convex cubic restoring-force coefficient"),
            Rule("internalDamping","N s/m",0,1e6,.0002,"Internal viscous heat path to solved plate/suspension temperature"),
            Rule("externalDamping","N s/m",0,1e6,.0001,"Mechanical energy export to external load damping, not die heat"),
            Rule("absorptionOhms","ohm",.001,1e14,1e6,"Finite series resistor feeding distinct dielectric relaxation capacitor"),
            Rule("absorptionAlpha","1/K",-.01,.01,.001,"Supported linear thermal slope of dielectric relaxation resistance"),
            Rule("absorptionFarads","F",1e-14,.1,1e-10,"Independent dielectric relaxation field storage, not hysteretic domain switching"),
            Rule("leakOhms","ohm",1,1e16,1e11,"Actual direct terminal leakage"),
            Rule("thermalCapacity","J/K",1e-7,1e6,.2,"Lumped plate/suspension/contact sensible heat capacity"),
            Rule("ambientConductance","W/K",0,1e4,.01,"Finite prescribed-chamber thermal contact"),
            Rule("referenceKelvin","K",100,1000,298.15,"Dielectric resistance and sensible-energy origin"),
            Rule("initialPosition","m",-.01,.01,0,"Declared initial tip-coordinate displacement, not static force equilibrium"),
            Rule("initialVelocity","m/s",-100,100,0,"Declared initial mechanical velocity"),
            Rule("initialAbsorptionVolts","V",-1000,1000,0,"Declared initial internal dielectric relaxation field"),
            Rule("initialKelvin","K",100,1000,298.15,"Declared initial plate/suspension temperature"),
            Rule("minimumKelvin","K",100,999,250,"Lower constitutive thermal support"),
            Rule("maximumKelvin","K",101,1000,400,"Upper constitutive support, not contact or breakdown prediction"),
            Rule("maximumVolts","V",.01,10000,100,"Signed terminal/internal relaxation voltage support, not a clamp"),
            Rule("maximumAmps","A",.00001,1e5,10,"Terminal and dielectric relaxation current support, not limiting"),
            Rule("maximumPosition","m",1e-7,.1,.0005,"Signed coordinate support, not contact/collision mechanics"),
            Rule("maximumVelocity","m/s",.0001,1000,10,"Signed mechanical velocity support"),
            Rule("maximumForce","N",.00001,1e6,10,"Signed prescribed opposing mechanical load support"),
            Rule("maximumStep","s",1e-9,.01,5e-6,"Shared field/mechanical/dielectric/thermal cap")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public ElectrostaticModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered explicit electrostatic thermal support required.");
            if(V("minimumGap")>=V("restGap")||V("maximumPosition")>=V("restGap")-V("minimumGap"))
                throw new ArgumentException("The entire declared displacement support must retain strict positive gap clearance.");
            RequireKelvin(V("initialKelvin"));
            RequirePosition(V("initialPosition"));
            RequireVelocity(V("initialVelocity"));
            RequireVolts(V("initialAbsorptionVolts"));
            foreach(double t in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(AbsorptionResistance(t)<=0) throw new ArgumentException("Positive dielectric relaxation resistance throughout thermal support required.");
        }
        public double V(string key) => Inputs[key];
        public double SpringForce(double x) => V("spring")*x+V("cubicSpring")*x*x*x;
        public double SpringSlope(double x) => V("spring")+3*V("cubicSpring")*x*x;
        public double SpringEnergy(double x) => .5*V("spring")*x*x+.25*V("cubicSpring")*x*x*x*x;
        public double AbsorptionResistance(double kelvin) => V("absorptionOhms")*(1+V("absorptionAlpha")*(kelvin-V("referenceKelvin")));
        public double Gap(double x)
        {
            if(!double.IsFinite(x)||V("restGap")-x<=V("minimumGap")) throw new ArgumentException("Electrostatic gap collapsed or outside strict clearance; contact is not modeled.");
            return V("restGap")-x;
        }
        public double Capacitance(double x) => V("parasiticFarads")+V("gapFarads")*V("restGap")/Gap(x);
        public double CapacitanceSlope(double x) => V("gapFarads")*V("restGap")/(Gap(x)*Gap(x));
        public double CapacitanceCurvature(double x) => 2*V("gapFarads")*V("restGap")/(Gap(x)*Gap(x)*Gap(x));
        public double CapacitanceThird(double x) => 6*V("gapFarads")*V("restGap")/Math.Pow(Gap(x),4);
        public double Charge(double volts,double x) => Capacitance(x)*volts;
        public double FieldEnergy(double volts,double absorption,double x) => .5*Capacitance(x)*volts*volts+.5*V("absorptionFarads")*absorption*absorption;
        public double KineticEnergy(double velocity) => .5*V("mass")*velocity*velocity;
        public double Force(double volts,double x) => .5*CapacitanceSlope(x)*volts*volts;
        public double ForceVoltageSlope(double volts,double x) => CapacitanceSlope(x)*volts;
        public double ForcePositionSlope(double volts,double x) => .5*CapacitanceCurvature(x)*volts*volts;
        public double EffectiveStiffness(double volts,double x) => SpringSlope(x)-ForcePositionSlope(volts,x);
        public double TotalDamping => V("internalDamping")+V("externalDamping");
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual plate/suspension/chamber thermal support");
        public void RequireAmbient(double value) => RequireKelvin(value);
        public void RequirePosition(double value) => Range(value,-V("maximumPosition"),V("maximumPosition"),"Actual electrostatic displacement support");
        public void RequireVelocity(double value) => Range(value,-V("maximumVelocity"),V("maximumVelocity"),"Actual electrostatic velocity support");
        public void RequireVolts(double value) => Range(value,-V("maximumVolts"),V("maximumVolts"),"Actual terminal/internal dielectric voltage support");
        public void RequireForce(double value) => Range(value,-V("maximumForce"),V("maximumForce"),"Actual prescribed opposing mechanical force support");
        public void RequirePins(Func<string,double> relative) => RequireVolts(relative("P"));
        public ElectrostaticModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independently declared electrostatic coefficient required.");
            return new ElectrostaticModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static ElectrostaticModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent reciprocal lumped electrostatic gap actuator with dielectric relaxation; not manufacturer plate/suspension/domain calibration");
            return new ElectrostaticModel("educational.reciprocal.electrostatic",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Actual variable-gap electrostatic capacitor with moving mass and convex suspension. Positive displacement closes the gap. C(x)=Cparasitic+Cgap0*g0/(g0-x), q=C(x)*v, stored field=.5*C(x)*v² and attractive force=.5*Cprime(x)*v². Force is polarity even; motion sensing requires electrical bias or initial field inventory. Independent dielectric absorption and leakage, internal/external viscous damping, prescribed signed opposing force and thermal chamber remain explicit. Force and charge are derived from the same electrical energy, not a constant piezoelectric coupling. Gap support is refused before contact, never clipped into an impact or safe rating. No fringing-field mesh, squeeze-film gas, dielectric breakdown, stiction, contact bounce, pull-in continuation, acoustic field, microscopic surface physics or manufacturer calibration is inferred.";
    }
}
