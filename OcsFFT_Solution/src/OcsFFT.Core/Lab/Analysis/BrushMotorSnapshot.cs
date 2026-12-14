using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BrushMotorSnapshot
    {
        public string Component { get; }
        public double Seconds { get; }
        public bool HasInterval { get; }
        public double ArmatureCurrentState { get; }
        public double Speed { get; }
        public double Rpm => Speed*60/(2*Math.PI);
        public double UnwrappedAngle { get; }
        public double DisplayDegrees => Math.IEEERemainder(UnwrappedAngle,2*Math.PI)*180/Math.PI;
        public double Kelvin { get; }
        public double Volts { get; }
        public double? ActualIntoPlus { get; }
        public double? TerminalWatts { get; }
        public double MagneticEnergy { get; }
        public double RotorKineticEnergy { get; }
        public double LoadKineticEnergy { get; }
        public double SpringEnergy { get; }
        public double SignedThermalReferenceOffset { get; }
        public IReadOnlyDictionary<string,IsolatedPackagePoint> FixedTerminalEnds { get; }
        public BrushMotorSnapshot(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained motor endpoint including explicit initialization required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual motor construction required.");
            var sample=run.Samples[index];
            Component=component;
            Seconds=sample.Seconds;
            HasInterval=sample.HasIntervalReceipt;
            ArmatureCurrentState=sample.State(run.Layout,part,BrushMotorModel.Current);
            Speed=sample.State(run.Layout,part,BrushMotorModel.Speed);
            UnwrappedAngle=sample.State(run.Layout,part,BrushMotorModel.Angle);
            Kelvin=sample.State(run.Layout,part,BrushMotorModel.Temperature);
            Volts=sample.NodeVolts[part.Node("M+")]-sample.NodeVolts[part.Node("M-")];
            if(HasInterval)
            {
                ActualIntoPlus=sample.TerminalCurrents[component+":M+"];
                TerminalWatts=Volts*ActualIntoPlus.Value;
            }
            MagneticEnergy=.5*m.V("inductance")*ArmatureCurrentState*ArmatureCurrentState;
            RotorKineticEnergy=.5*m.V("rotorInertia")*Speed*Speed;
            LoadKineticEnergy=.5*m.Load.V("inertia")*Speed*Speed;
            SpringEnergy=m.Load.Potential(UnwrappedAngle);
            SignedThermalReferenceOffset=m.V("thermalCapacity")*(Kelvin-m.V("referenceKelvin"));
            FixedTerminalEnds=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IsolatedPackagePoint>(part.Analog.Package.Pins.ToDictionary(
                p=>p.Id,p=>part.Pose.Apply(p.End.X,p.End.Y,p.End.Z),StringComparer.Ordinal));
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unavailable: no interval receipt";
            var text=new StringBuilder("Actual retained motor physical/state/field snapshot / "+Component+"\n");
            text.AppendLine("Endpoint "+N(Seconds)+" s; has interval receipt = "+HasInterval);
            text.AppendLine("Armature CURRENT STATE "+N(ArmatureCurrentState)+" A; actual into-M+ receipt "+N(ActualIntoPlus)+" A; differential potential "+N(Volts)+" V; actual terminal power "+N(TerminalWatts)+" W");
            text.AppendLine("Shaft speed "+N(Speed)+" rad/s = "+N(Rpm)+" rpm; unwrapped angle "+N(UnwrappedAngle)+" rad; renderer-only reduced angle "+N(DisplayDegrees)+" deg; motor temperature "+N(Kelvin)+" K");
            text.AppendLine("Magnetic "+N(MagneticEnergy)+" J; MOTOR rotor kinetic "+N(RotorKineticEnergy)+" J; INDEPENDENT load kinetic "+N(LoadKineticEnergy)+" J; spring potential "+N(SpringEnergy)+" J");
            text.AppendLine("Signed thermal reference offset "+N(SignedThermalReferenceOffset)+" J; NOT absolute thermodynamic energy or a positive available-energy reservoir");
            foreach(var pin in FixedTerminalEnds)
                text.AppendLine("Fixed "+pin.Key+" world end = ("+N(pin.Value.X)+", "+N(pin.Value.Y)+", "+N(pin.Value.Z)+") m; rotation of rotor does not move or rewire this terminal.");
            text.AppendLine("Initialization is explicit assumed current/speed/angle/temperature/potential and field energy, not solved DC/mechanical equilibrium. Initial pin-current/power receipts remain unavailable. Housing, magnets, brush carrier and terminals are fixed; only internal rotor/commutator/shaft and attached disk rotate. Visible coil/bar count does not assert a commutation-ripple field solver, manufacturer CAD or calibrated mass/flux/material.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("component,seconds,has_interval,current_state_A,actual_into_plus_A,volts,terminal_W,speed_rad_s,rpm,unwrapped_angle_rad,display_angle_deg,kelvin,magnetic_J,rotor_kinetic_J,load_kinetic_J,spring_J,signed_thermal_reference_J\n");
            text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(Seconds),HasInterval?"true":"false",N(ArmatureCurrentState),N(ActualIntoPlus),N(Volts),N(TerminalWatts),N(Speed),N(Rpm),N(UnwrappedAngle),N(DisplayDegrees),N(Kelvin),N(MagneticEnergy),N(RotorKineticEnergy),N(LoadKineticEnergy),N(SpringEnergy),N(SignedThermalReferenceOffset)));
            return text.ToString();
        }
    }
}
