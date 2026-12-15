using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class PiezoelectricModel
    {
        public const string Law="reciprocal-charge-force-lossy-piezoelectric-v1";
        public const string Position="piezo-displacement";
        public const string Velocity="piezo-velocity";
        public const string Absorption="piezo-absorption-volts";
        public const string Temperature="piezo-temperature";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("clampedFarads","F",1e-12,.1,1e-6,"Positive clamped electrical storage at fixed mechanical coordinate"),
            Rule("coupling","C/m",1e-8,100,.01,"Reciprocal charge/displacement coefficient; same numeric N/V force coefficient"),
            Rule("mass","kg",1e-9,100,.0002,"Actual lumped moving mechanical mass"),
            Rule("spring","N/m",.001,1e10,2000,"Positive linear restoring stiffness"),
            Rule("cubicSpring","N/m3",0,1e20,1e10,"Nonnegative convex cubic restoring-force coefficient"),
            Rule("internalDamping","N s/m",0,1e6,.02,"Internal viscous heat path to solved ceramic temperature"),
            Rule("externalDamping","N s/m",0,1e6,.01,"Mechanical energy export to external load damping, not die heat"),
            Rule("absorptionOhms","ohm",.001,1e14,10000,"Finite series resistor feeding distinct dielectric relaxation capacitor"),
            Rule("absorptionAlpha","1/K",-.01,.01,.001,"Supported linear thermal slope of dielectric relaxation resistance"),
            Rule("absorptionFarads","F",1e-14,.1,1e-7,"Independent dielectric relaxation field storage, not hysteretic domain switching"),
            Rule("leakOhms","ohm",1,1e16,1e9,"Actual direct terminal leakage"),
            Rule("thermalCapacity","J/K",1e-7,1e6,.2,"Lumped ceramic/contact sensible heat capacity"),
            Rule("ambientConductance","W/K",0,1e4,.01,"Finite prescribed-chamber thermal contact"),
            Rule("referenceKelvin","K",100,1000,298.15,"Dielectric resistance and sensible-energy origin"),
            Rule("initialPosition","m",-.01,.01,0,"Declared initial tip-coordinate displacement, not static force equilibrium"),
            Rule("initialVelocity","m/s",-100,100,0,"Declared initial mechanical velocity"),
            Rule("initialAbsorptionVolts","V",-1000,1000,0,"Declared initial internal dielectric relaxation field"),
            Rule("initialKelvin","K",100,1000,298.15,"Declared initial ceramic temperature"),
            Rule("minimumKelvin","K",100,999,250,"Lower constitutive thermal support"),
            Rule("maximumKelvin","K",101,1000,400,"Upper constitutive support, not Curie point or depoling prediction"),
            Rule("maximumVolts","V",.01,10000,100,"Signed terminal/internal relaxation voltage support, not a clamp"),
            Rule("maximumAmps","A",.00001,1e5,10,"Terminal and dielectric relaxation current support, not limiting"),
            Rule("maximumPosition","m",1e-7,.1,.001,"Signed coordinate support, not contact/collision mechanics"),
            Rule("maximumVelocity","m/s",.0001,1000,10,"Signed mechanical velocity support"),
            Rule("maximumForce","N",.00001,1e6,10,"Signed prescribed opposing mechanical load support"),
            Rule("maximumStep","s",1e-9,.01,5e-6,"Shared field/mechanical/dielectric/thermal cap")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public PiezoelectricModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered explicit piezoelectric thermal support required.");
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
        public double Charge(double volts,double x) => V("clampedFarads")*volts+V("coupling")*x;
        public double FieldEnergy(double volts,double absorption) => .5*V("clampedFarads")*volts*volts+.5*V("absorptionFarads")*absorption*absorption;
        public double KineticEnergy(double velocity) => .5*V("mass")*velocity*velocity;
        public double Force(double volts) => V("coupling")*volts;
        public double TotalDamping => V("internalDamping")+V("externalDamping");
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual ceramic/chamber thermal support");
        public void RequireAmbient(double value) => RequireKelvin(value);
        public void RequirePosition(double value) => Range(value,-V("maximumPosition"),V("maximumPosition"),"Actual piezoelectric displacement support");
        public void RequireVelocity(double value) => Range(value,-V("maximumVelocity"),V("maximumVelocity"),"Actual piezoelectric velocity support");
        public void RequireVolts(double value) => Range(value,-V("maximumVolts"),V("maximumVolts"),"Actual terminal/internal dielectric voltage support");
        public void RequireForce(double value) => Range(value,-V("maximumForce"),V("maximumForce"),"Actual prescribed opposing mechanical force support");
        public void RequirePins(Func<string,double> relative) => RequireVolts(relative("P"));
        public PiezoelectricModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independently declared piezoelectric coefficient required.");
            return new PiezoelectricModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static PiezoelectricModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent reciprocal lumped piezoelectric bender with dielectric relaxation; not manufacturer ceramic/domain calibration");
            return new PiezoelectricModel("educational.reciprocal.piezoelectric",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Two-terminal reciprocal piezoelectric electromechanical coordinate. q=Cclamped*v+theta*x and electric force=theta*v use the same coupling coefficient. Motion creates terminal charge; actual electrical loading feeds back on mechanical force. Convex linear/cubic spring, moving mass, internal heat damping, external damping export and signed prescribed opposing force are explicit. Finite dielectric absorption RC and leakage are independent of mechanical motion. Initial fields/motion/temperature are declared inventory. No ferroelectric hysteresis, domain switching, depoling, Curie transition, dielectric breakdown, fatigue, contact collision, acoustic radiation field, particle animation or manufacturer qualification is inferred.";
    }
}
