using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class MovingCoilModel
    {
        public const string Law="reciprocal-moving-coil-convex-suspension-v1";
        public const string Current="moving-coil-current";
        public const string Position="moving-coil-position";
        public const string Velocity="moving-coil-velocity";
        public const string Pressure="moving-coil-back-pressure";
        public const string Temperature="moving-coil-temperature";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"P","N"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("resistance","ohm",.01,10000,6,"Voice-coil resistance at thermal origin"),
            Rule("resistanceAlpha","1/K",0,.01,.0039,"Coil resistance linear temperature slope"),
            Rule("referenceKelvin","K",100,1000,298.15,"Resistance and sensible-energy origin"),
            Rule("inductance","H",1e-7,1,.0005,"Constant voice-coil inductance; no position reluctance force inferred"),
            Rule("forceFactor","N/A",.001,100,4,"Reciprocal force factor Bl at centered diaphragm"),
            Rule("factorLength","m",.0001,.1,.006,"Symmetric force-factor rolloff length; Bl(x)=Bl0/(1+(x/l)^2)"),
            Rule("mass","kg",1e-6,10,.01,"Effective moving diaphragm/coil mass"),
            Rule("stiffness","N/m",.01,1e8,1000,"Linear suspension stiffness"),
            Rule("cubicStiffness","N/m3",0,1e14,1e8,"Convex symmetric cubic suspension coefficient"),
            Rule("suspensionDamping","N*s/m",0,1000,.5,"Internal viscous mechanical loss deposited in coil thermal lump"),
            Rule("acousticDamping","N*s/m",0,1000,.2,"External radiation/load viscous power export; not a frequency-resolved acoustic field"),
            Rule("backVolume","m3",1e-6,1,.003,"Finite enclosed air volume; linear adiabatic acoustic compliance"),
            Rule("airDensity","kg/m3",.1,10,1.2,"Explicit homogeneous cavity air density"),
            Rule("soundSpeed","m/s",50,1000,343,"Explicit small-signal cavity sound speed"),
            Rule("ventOhms","Pa*s/m3",1,1e15,1e8,"Finite resistive cavity leak; exported power p²/R, no port inertance"),
            Rule("initialPressure","Pa",-10000,10000,0,"Explicit initial gauge cavity pressure"),
            Rule("maximumPressure","Pa",1,100000,3000,"Symmetric linear acoustic pressure support; no shock or nonlinear gas law"),
            Rule("pistonArea","m2",1e-6,1,.003,"Explicit effective area for volume velocity diagnostics, independent of drawing"),
            Rule("pinFarads","F",0,.01,1e-9,"Parallel electrical terminal capacitance"),
            Rule("leakOhms","ohm",1,1e16,1e9,"Parallel insulation leakage deposited as coil heat"),
            Rule("thermalCapacity","J/K",1e-5,1e5,2,"Single coil/body effective sensible thermal capacity"),
            Rule("ambientConductance","W/K",0,1e4,.2,"Coil-to-prescribed-chamber finite thermal path"),
            Rule("initialCurrent","A",-100,100,0,"Explicit magnetic current initialization"),
            Rule("initialPosition","m",-.1,.1,0,"Explicit diaphragm position initialization"),
            Rule("initialVelocity","m/s",-100,100,0,"Explicit moving mass velocity initialization"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit sensible thermal initialization"),
            Rule("minimumKelvin","K",100,999,200,"Lower coil/chamber constitutive support"),
            Rule("maximumKelvin","K",101,1000,500,"Upper support, not insulation damage prediction"),
            Rule("maximumVolts","V",.01,1000,50,"Signed terminal voltage support, not a clamp"),
            Rule("maximumAmps","A",.001,1000,10,"Branch/total current support, not limiting"),
            Rule("maximumPosition","m",.00001,.1,.008,"Signed suspension travel support; no hard-stop collision is inferred"),
            Rule("maximumVelocity","m/s",.001,100,10,"Signed moving mass velocity support"),
            Rule("maximumStep","s",1e-8,.01,5e-6,"Shared electrical/mechanical/thermal integration cap")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public MovingCoilModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export()) DifferentialLinkModel.RequireExact(scalar);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered coil thermal support required.");
            RequireKelvin(V("initialKelvin"));
            if(V("maximumPressure")>.1*V("airDensity")*V("soundSpeed")*V("soundSpeed")) throw new ArgumentException("Declared linear acoustic pressure support must stay within ten percent of rho*c²; no large-compression extrapolation.");
            double tangent=V("stiffness")+3*V("cubicStiffness")*V("maximumPosition")*V("maximumPosition");
            if(V("maximumStep")>.25*Math.Sqrt(V("mass")/tangent)) throw new ArgumentException("Common cap must resolve declared maximum-travel differential suspension coefficient.");
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(Resistance(kelvin)<=0) throw new ArgumentException("Positive coil resistance throughout support required.");
            if(Math.Abs(V("initialCurrent"))>V("maximumAmps")||Math.Abs(V("initialPosition"))>V("maximumPosition")||Math.Abs(V("initialVelocity"))>V("maximumVelocity")||Math.Abs(V("initialPressure"))>V("maximumPressure")) throw new ArgumentException("Explicit initial mechanical/magnetic state outside support.");
        }
        public double V(string key) => Inputs[key];
        public double Resistance(double kelvin) => V("resistance")*(1+V("resistanceAlpha")*(kelvin-V("referenceKelvin")));
        public double Factor(double position)
        {
            double ratio=position/V("factorLength");
            return V("forceFactor")/(1+ratio*ratio);
        }
        public double AcousticCompliance => V("backVolume")/(V("airDensity")*V("soundSpeed")*V("soundSpeed"));
        public double SpringForce(double position) => V("stiffness")*position+V("cubicStiffness")*position*position*position;
        public double SpringEnergy(double position) => .5*V("stiffness")*position*position+.25*V("cubicStiffness")*position*position*position*position;
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual moving-coil temperature support");
        public void RequireAmbient(double value) => RequireKelvin(value);
        public void RequirePins(Func<string,double> relative) => Range(relative("P"),-V("maximumVolts"),V("maximumVolts"),"Actual moving-coil P-to-N voltage support");
        public MovingCoilModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing moving-coil coefficient required.");
            return new MovingCoilModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static MovingCoilModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent reciprocal voice-coil/convex suspension example, not manufacturer Thiele-Small data");
            return new MovingCoilModel("educational.reciprocal.moving-coil",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Two-terminal moving-coil transducer with actual branch current, displacement, velocity, temperature and back-volume gauge pressure solved together. Bl(x) appears identically in force and opposing back EMF. Convex cubic suspension stores real potential; moving mass and coil inductance store kinetic/magnetic energy. Finite back-volume pressure stores compressive energy and opposes cone motion; its resistive leak exports real pressure-flow power. Internal damping, Joule and insulation losses heat the thermal lump; acoustic viscous damping exports energy to an explicit unmodelled environment. Fixed basket and moving diaphragm are separate graphical constructions. Cavity uses linear homogeneous compliance and resistive leakage without port inertance. No room sound field, calibrated SPL, cone breakup, eddy-current loss, magnetic hysteresis, hard stops, variable inductance, microphone calibration or commercial power rating is inferred.";
    }
}
