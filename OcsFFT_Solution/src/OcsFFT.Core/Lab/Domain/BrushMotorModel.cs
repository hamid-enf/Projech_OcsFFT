using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class MotorShaftLoad
    {
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("inertia","kg*m^2",0,1,5e-6,"Independent rigidly attached load inertia; not inferred from a drawn disk"),
            Rule("viscous","N*m*s/rad",0,10,1e-5,"External load viscous drag; exported mechanical heat, not motor winding heat"),
            Rule("coulomb","N*m",0,10,.0005,"External load smooth sliding-friction torque magnitude"),
            Rule("frictionSpeed","rad/s",.001,100,.2,"Explicit smoothing speed; not static-friction or stick-slip physics"),
            Rule("spring","N*m/rad",0,1000,0,"External torsional spring stiffness about actual rest angle"),
            Rule("restAngle","rad",-1000,1000,0,"Explicit external spring equilibrium angle"),
            Rule("lowerStop","rad",-1000,0,-20,"Lower compliant-stop angle; not a hard kinematic clamp"),
            Rule("upperStop","rad",0,1000,20,"Upper compliant-stop angle"),
            Rule("stopStiffness","N*m/rad",0,10000,0,"Finite conservative unilateral stop stiffness; zero disables stop energy/torque"),
            Rule("maximumTorque","N*m",.001,100,2,"Supported prescribed shaft source torque magnitude"),
            Rule("maximumDeflection","rad",.01,10000,1000,"Supported spring/stop deflection magnitude, not a strength rating")
        });
        public MotorShaftLoad(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var value in Inputs.Export()) BrushMotorModel.RequireExact(value);
            if(V("lowerStop")>=V("upperStop")) throw new ArgumentException("Strictly ordered independent compliant stops required.");
        }
        public double V(string key) => Inputs[key];
        public double Potential(double angle)
        {
            double displacement=angle-V("restAngle");
            double above=Math.Max(0,angle-V("upperStop"));
            double below=Math.Min(0,angle-V("lowerStop"));
            return .5*V("spring")*displacement*displacement+.5*V("stopStiffness")*(above*above+below*below);
        }
        public double Restoring(double angle)
        {
            return V("spring")*(angle-V("restAngle"))+V("stopStiffness")*(Math.Max(0,angle-V("upperStop"))+Math.Min(0,angle-V("lowerStop")));
        }
        public double Drag(double speed)
        {
            return V("viscous")*speed+V("coulomb")*Math.Tanh(speed/V("frictionSpeed"));
        }
        public double TangentStiffness(double angle)
        {
            return V("spring")+(angle>V("upperStop")||angle<V("lowerStop")?V("stopStiffness"):0);
        }
        public double DragSlope(double speed)
        {
            double t=Math.Tanh(speed/V("frictionSpeed"));
            return V("viscous")+V("coulomb")/V("frictionSpeed")*(1-t*t);
        }
        public MotorShaftLoad With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(p=>p.Key==key)??throw new ArgumentException("Existing independent shaft-load coefficient required.");
            BrushMotorModel.RequireUser(evidence);
            return new MotorShaftLoad(Inputs.Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
        public static MotorShaftLoad Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational rigid attached load, smooth drag and optional conservative torsional spring/stops; no measured machine or impact/contact calibration");
            return new MotorShaftLoad("motor.external-shaft-load",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
    }
    public sealed class BrushMotorModel
    {
        public const string Law="reciprocal-brush-motor-electromagnetic-shaft-thermal-v1";
        public const string Current="motor-current";
        public const string Speed="motor-speed";
        public const string Angle="motor-angle";
        public const string Temperature="motor-junction";
        public InstrumentedInputs Inputs { get; }
        public MotorShaftLoad Load { get; }
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"M+","M-"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("resistance","ohm",.001,1e5,2,"Actual lumped armature winding resistance at reference temperature"),
            Rule("inductance","H",1e-8,100,.002,"Actual constant armature inductance; no commutator-position or saturation law"),
            Rule("constant","N*m/A",1e-6,100,.04,"One reciprocal SI torque/back-EMF constant; N*m/A equals V*s/rad"),
            Rule("rotorInertia","kg*m^2",1e-10,10,2e-5,"Motor rotor inertia independent from load inertia and visible geometry"),
            Rule("viscous","N*m*s/rad",0,10,2e-5,"Motor bearing/windage linear drag; its dissipation enters motor thermal state"),
            Rule("coulomb","N*m",0,10,.001,"Motor smooth sliding-friction magnitude; no static lock or breakaway solver"),
            Rule("frictionSpeed","rad/s",.001,100,.2,"Explicit motor-friction smoothing speed"),
            Rule("brushDrop","V",0,10,.2,"Smooth odd brush drop magnitude; dissipates nonnegative I*Vbrush"),
            Rule("brushCurrent","A",1e-6,10,.01,"Explicit smooth brush-drop current scale"),
            Rule("resistanceAlpha","1/K",0,.02,.0039,"Winding R(T) linear temperature coefficient about separate reference"),
            Rule("referenceKelvin","K",100,1000,298.15,"Electrical resistance thermal origin; not ambient or an initial solution"),
            Rule("thermalCapacity","J/K",1e-4,1e5,5,"Lumped winding/body effective heat capacity, not geometry-derived"),
            Rule("ambientConductance","W/K",1e-6,1e4,.05,"Motor-to-prescribed-environment heat conductance"),
            Rule("initialCurrent","A",-100,100,0,"Explicit initial armature current and associated magnetic energy"),
            Rule("initialSpeed","rad/s",-10000,10000,0,"Explicit initial rotor/load shaft angular speed"),
            Rule("initialAngle","rad",-1000,1000,0,"Unwrapped initial shaft angle; graphics alone reduce angle modulo a revolution"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit motor initial thermal state"),
            Rule("minimumKelvin","K",100,999,200,"Retained lower thermal support; no cryogenic calibration"),
            Rule("maximumKelvin","K",101,1000,500,"Retained upper thermal support; no irreversible damage model"),
            Rule("maximumCurrent","A",.001,1000,30,"Actual signed armature-current support, not current limiting"),
            Rule("maximumSpeed","rad/s",.01,100000,3000,"Actual signed shaft-speed support, not an automatic overspeed brake"),
            Rule("maximumVoltage","V",.01,10000,100,"Actual differential motor voltage support, not insulation qualification"),
            Rule("maximumStep","s",1e-9,.01,2e-6,"Maximum accepted electromechanical interval, not a numerical accuracy claim")
        });
        public BrushMotorModel(string id,IEnumerable<ParameterSpec> coefficients,MotorShaftLoad load)
        {
            Inputs=new InstrumentedInputs(id,Rules,coefficients);
            Load=load??throw new ArgumentNullException(nameof(load));
            foreach(var value in Inputs.Export()) BrushMotorModel.RequireExact(value);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered motor thermal support required.");
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(Resistance(kelvin)<=0) throw new ArgumentException("Motor winding resistance must remain positive throughout support.");
            RequireState(V("initialCurrent"),V("initialSpeed"),V("initialAngle"),V("initialKelvin"));
        }
        public double V(string key) => Inputs[key];
        public double Inertia => V("rotorInertia")+Load.V("inertia");
        public double Resistance(double kelvin) => V("resistance")*(1+V("resistanceAlpha")*(kelvin-V("referenceKelvin")));
        public double ResistanceSlope => V("resistance")*V("resistanceAlpha");
        public double BrushVoltage(double amps) => V("brushDrop")*Math.Tanh(amps/V("brushCurrent"));
        public double BrushSlope(double amps)
        {
            double t=Math.Tanh(amps/V("brushCurrent"));
            return V("brushDrop")/V("brushCurrent")*(1-t*t);
        }
        public double MotorDrag(double speed) => V("viscous")*speed+V("coulomb")*Math.Tanh(speed/V("frictionSpeed"));
        public double MotorDragSlope(double speed)
        {
            double t=Math.Tanh(speed/V("frictionSpeed"));
            return V("viscous")+V("coulomb")/V("frictionSpeed")*(1-t*t);
        }
        public void RequireState(double amps,double speed,double angle,double kelvin)
        {
            Range(amps,-V("maximumCurrent"),V("maximumCurrent"),"Actual motor current support, no clipping");
            Range(speed,-V("maximumSpeed"),V("maximumSpeed"),"Actual shaft speed support, no speed enforcement");
            Range(angle,-10000,10000,"Unwrapped shaft position support");
            Range(kelvin,V("minimumKelvin"),V("maximumKelvin"),"Actual motor thermal support");
            Range(angle-Load.V("restAngle"),-Load.V("maximumDeflection"),Load.V("maximumDeflection"),"Actual external spring displacement support");
        }
        internal static void RequireExact(ParameterSpec scalar)
        {
            RetainedPhysicalScalar.Exact(scalar);
            if(scalar.Validity!=null||scalar.FrequencyValidity!=null)
                throw new ArgumentException("Exact motor construction uses law-level support; optional scalar validity must not be silently discarded.");
        }
        internal static void RequireUser(Provenance evidence)
        {
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference))
                throw new ArgumentException("Changed educational motor/load assumptions require explicit user attribution.");
        }
        public BrushMotorModel With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing actual motor coefficient required.");
            RequireUser(evidence);
            return new BrushMotorModel(Inputs.Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p),Load);
        }
        public BrushMotorModel WithLoad(MotorShaftLoad load) => new BrushMotorModel(Inputs.Id,Inputs.Export(),load);
        public static BrushMotorModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit reciprocal educational brushed DC motor with constant flux/inductance, lumped thermal state and separate rigid external load assumptions; not a commercial motor or driver PN");
            return new BrushMotorModel("motor.reciprocal.educational",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)),MotorShaftLoad.Educational());
        }
        public string Describe()
        {
            return "Actual M+/M- armature path has R(T), L*dI/dt, smooth odd brush drop and reciprocal K*omega back-EMF. Mechanical torque is the SAME SI K times current. Rotor and explicitly attached load share one rigid speed but retain separate inertia/drag provenance. External shaft source torque is part.Drive, positive assisting the positive shaft direction; it is not an invented resisting torque inferred from current. Optional external spring/stops store conservative potential. Motor copper/brush/bearing heat enters one motor thermal state; external load friction is exported separately, not hidden in winding temperature. No PWM source, speed servo, current clipping, saturation, commutation ripple, iron-loss calibration, static friction, impact restitution, gearbox compliance, brush wear, noise or damage is inferred. This is educational, not manufacturer qualified.";
        }
    }
}
