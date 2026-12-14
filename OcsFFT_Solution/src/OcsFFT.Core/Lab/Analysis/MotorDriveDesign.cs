using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum MotorDriveExperiment { DirectForward, DirectGenerating, SpringReturn, BridgeReversal, BridgePwm, ExternalTorqueStep }
    public sealed class MotorDriveDesign
    {
        public BrushMotorConstruction Motor { get; }
        public MotorDriveExperiment Experiment { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("busVolts","V",.1,48,12,"Actual finite reversible Thevenin bus setpoint; real hardware sink capability is not implied"),
            Rule("sourceOhms","ohm",.001,100,.2,"Actual input source internal resistance for motoring/regeneration"),
            Rule("busFarads","F",1e-8,.1,100e-6,"Independent external DC-link capacitor, never part of the motor inductance"),
            Rule("busEsr","ohm",.001,100,.1,"Independent DC-link series resistance"),
            Rule("logicVolts","V",3,12,5,"Actual finite driver/control source setpoint"),
            Rule("logicOhms","ohm",.01,1000,1,"Actual control source resistance"),
            Rule("gatePulldown","ohm",100,1e8,10000,"External diagonal gate-node discharge/leakage resistor"),
            Rule("gateFarads","F",0,1e-6,100e-12,"Actual external driver load capacitance, separate from each power switch pin C"),
            Rule("switchOhms","ohm",.001,100,.08,"Actual educational bilateral power path on resistance"),
            Rule("offOhms","ohm",1e4,1e14,1e9,"Actual off-state path resistance; not an ideal open switch"),
            Rule("diodeKnee","V",0,5,.3,"External educational recirculation rectifier knee"),
            Rule("diodeOhms","ohm",.001,100,.1,"Independent recirculation rectifier forward slope resistance"),
            Rule("powerPinFarads","F",0,1e-7,2e-12,"Per nonsupply transfer pin capacitance to control return"),
            Rule("powerCurrentSupport","A",.01,100,30,"Actual transfer-device pin current support; not a limiter"),
            Rule("powerVoltageSupport","V",10,500,100,"Signed power terminals support; no isolation or dielectric rating"),
            Rule("powerThermalCapacity","J/K",1e-5,100,.05,"Separate thermal reservoir per switch/rectifier"),
            Rule("powerAmbientConductance","W/K",1e-6,100,.02,"Separate transfer-device environment path"),
            Rule("driverDeadSeconds","s",1e-8,.001,4e-6,"Actual bridge gate-driver coast-before-drive delay"),
            Rule("frequency","Hz",100,20000,2000,"Explicit externally imposed PWM frequency, not an internal speed loop"),
            Rule("duty","1",.05,.95,.6,"External enable-source active duty; actual power conduction remains delayed/loaded"),
            Rule("reverseFraction","1",.2,.8,.55,"Actual source direction reversal time fraction"),
            Rule("torqueFraction","1",.1,.9,.4,"Actual external shaft torque source step start fraction"),
            Rule("shaftTorque","N*m",-2,2,-.02,"Prescribed external shaft source torque after step; positive assists positive rotation"),
            Rule("duration","s",.0001,.2,.02,"Retained electromechanical observation duration, not steady state"),
            Rule("maximumStep","s",1e-8,1e-5,2e-6,"Shared maximum integration interval"),
            Rule("ambientKelvin","K",250,400,298.15,"Actual prescribed environment for motor and transfer devices")
        });
        public MotorDriveDesign(MotorDriveExperiment experiment,BrushMotorConstruction motor,IEnumerable<ParameterSpec> values)
        {
            if(!Enum.IsDefined(experiment)) throw new ArgumentException("Known motor experiment required.");
            Motor=motor??throw new ArgumentNullException(nameof(motor));
            Experiment=experiment;
            Inputs=new InstrumentedInputs("motor-drive."+experiment.ToString().ToLowerInvariant(),Rules,values);
            foreach(var p in Inputs.Export()) BrushMotorModel.RequireExact(p);
            if(Duration/Step>14000) throw new ArgumentException("Motor run exceeds conservative shared accepted-grid budget.");
            if(Step>motor.Model.V("maximumStep")) throw new ArgumentException("Graph maximum step exceeds actual installed motor support.");
            if(Duration*V("frequency")>900) throw new ArgumentException("Actual PWM timeline exceeds bounded source-edge inventory.");
            if(Math.Min(V("duty"),1-V("duty"))/V("frequency")<2*Step)
                throw new ArgumentException("External PWM source needs represented on/off intervals, not hidden subgrid duty.");
            if(V("powerVoltageSupport")<2*V("busVolts")||V("busVolts")>motor.Model.V("maximumVoltage"))
                throw new ArgumentException("Declared motor/power-path voltage support must contain selected bus and signed recirculation exposure.");
            if(Math.Abs(V("shaftTorque"))>motor.Model.Load.V("maximumTorque")) throw new ArgumentException("Actual shaft-source torque exceeds independent load support.");
            if(V("offOhms")<=V("switchOhms")) throw new ArgumentException("Actual off paths must exceed on resistance.");
            InstrumentedInputs.Range(V("ambientKelvin"),motor.Model.V("minimumKelvin"),motor.Model.V("maximumKelvin"),"Actual motor environment support");
        }
        public ParameterSpec Scalar(string source,string target,string unit)
        {
            var original=Inputs.Export().Single(p=>p.Name==source);
            if(original.Unit!=unit) throw new ArgumentException("No implicit motor-drive coefficient unit conversion.");
            return ParameterSpec.Exact(target,unit,original.Typ,original.Provenance);
        }
        public double V(string key) => Inputs[key];
        public double Duration => V("duration");
        public double Step => V("maximumStep");
        public bool IsBridge => Experiment==MotorDriveExperiment.BridgeReversal||Experiment==MotorDriveExperiment.BridgePwm||Experiment==MotorDriveExperiment.ExternalTorqueStep;
        public MotorDriveDesign WithMotor(BrushMotorConstruction motor) => new MotorDriveDesign(Experiment,motor,Inputs.Export());
        public MotorDriveDesign With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Known actual motor-drive coefficient required.");
            BrushMotorModel.RequireUser(evidence);
            return new MotorDriveDesign(Experiment,Motor,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
        public static MotorDriveDesign Educational(MotorDriveExperiment experiment=MotorDriveExperiment.DirectForward)
        {
            var motor=BrushMotorConstruction.Educational();
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit independent motor experiment, finite sources, physical recirculation and external source programs; no commercial motor-driver or regenerative supply guarantee");
            if(experiment==MotorDriveExperiment.DirectGenerating)
                motor=new BrushMotorConstruction(motor.Model.With("initialSpeed",400,evidence),motor.Body);
            if(experiment==MotorDriveExperiment.SpringReturn)
            {
                var load=motor.Model.Load.With("spring",.05,evidence);
                motor=new BrushMotorConstruction(motor.Model.WithLoad(load).With("initialAngle",1,evidence),motor.Body);
            }
            return new MotorDriveDesign(experiment,motor,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe()
        {
            return Experiment+": actual external R/L/back-EMF rotor/load/thermal system. "+Motor.Model.Describe()+
                " The bridge experiment uses a finite electrical H-bridge output macro as a diagonal gate driver, not as a hidden ideal power stage. Four separate bilateral power switches and four separate recirculation rectifiers carry motor current. Direction inputs never intentionally request the unsupported both-diagonals-on state. Actual gate timing/conduction overlap must still be inspected. PWM changes EN externally; no hidden speed/current servo exists. Direct spring return has an explicitly zero-EMF finite bus termination, not an open circuit or forced zero shaft speed.";
        }
    }
}
