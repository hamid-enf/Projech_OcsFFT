using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilLocalReview
    {
        public double Position { get; }
        public double Velocity { get; }
        public double Amps { get; }
        public double Kelvin { get; }
        public double ForceFactor { get; }
        public double FactorDerivative { get; }
        public double SpringDerivative { get; }
        public double ElectricalCurrent { get; }
        public double ElectricalPosition { get; }
        public double ElectricalVelocity { get; }
        public double ElectricalKelvin { get; }
        public double ForceCurrent { get; }
        public double ForcePosition { get; }
        public double ForceVelocity { get; }
        public double HeatCurrent { get; }
        public double HeatVelocity { get; }
        public double HeatKelvin { get; }
        public double MagneticTau { get; }
        public double FrozenResonance { get; }
        public MovingCoilLocalReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained moving-coil endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var p=run.Samples[endpoint];
            Position=p.State(run.Layout,part,MovingCoilModel.Position);
            Velocity=p.State(run.Layout,part,MovingCoilModel.Velocity);
            Amps=p.State(run.Layout,part,MovingCoilModel.Current);
            Kelvin=p.State(run.Layout,part,MovingCoilModel.Temperature);
            ForceFactor=m.Factor(Position);
            double length=m.V("factorLength"),ratio=Position/length;
            FactorDerivative=-2*m.V("forceFactor")*Position/(length*length*(1+ratio*ratio)*(1+ratio*ratio));
            SpringDerivative=m.V("stiffness")+3*m.V("cubicStiffness")*Position*Position;
            ElectricalCurrent=-m.Resistance(Kelvin);
            ElectricalPosition=-FactorDerivative*Velocity;
            ElectricalVelocity=-ForceFactor;
            ElectricalKelvin=-m.V("resistance")*m.V("resistanceAlpha")*Amps;
            ForceCurrent=ForceFactor;
            ForcePosition=FactorDerivative*Amps-SpringDerivative;
            ForceVelocity=-m.V("suspensionDamping")-m.V("acousticDamping");
            HeatCurrent=2*m.Resistance(Kelvin)*Amps;
            HeatVelocity=2*m.V("suspensionDamping")*Velocity;
            HeatKelvin=m.V("resistance")*m.V("resistanceAlpha")*Amps*Amps-m.V("ambientConductance");
            MagneticTau=m.V("inductance")/m.Resistance(Kelvin);
            FrozenResonance=Math.Sqrt(SpringDerivative/m.V("mass"))/(2*Math.PI);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual-state analytic continuous-drive partials\n");
            text.AppendLine("x/u/I/T "+N(Position)+" m / "+N(Velocity)+" m/s / "+N(Amps)+" A / "+N(Kelvin)+" K");
            text.AppendLine("Bl / dBl/dx / differential stiffness "+N(ForceFactor)+" N/A / "+N(FactorDerivative)+" N/(A m) / "+N(SpringDerivative)+" N/m");
            text.AppendLine("Electrical drive partials by I,x,u,T: "+N(ElectricalCurrent)+" ohm, "+N(ElectricalPosition)+" V/m, "+N(ElectricalVelocity)+" V/(m/s), "+N(ElectricalKelvin)+" V/K");
            text.AppendLine("Mechanical drive partials by I,x,u: "+N(ForceCurrent)+" N/A, "+N(ForcePosition)+" N/m, "+N(ForceVelocity)+" N/(m/s)");
            text.AppendLine("Thermal drive partials by I,u,T: "+N(HeatCurrent)+" W/A, "+N(HeatVelocity)+" W/(m/s), "+N(HeatKelvin)+" W/K");
            text.AppendLine("Frozen-temperature L/R "+N(MagneticTau)+" s; local uncoupled differential spring/mass resonance "+N(FrozenResonance)+" Hz");
            text.AppendLine("Terminal voltage, cavity pressure and chamber are held fixed for these state partials. These are not coupled-system eigenvalues, network AC transfer or stability proof. The full circuit includes reciprocal back EMF, electrical damping and thermal feedback. A positive heat slope alone neither proves runaway nor supplies a thermal limit law. No additional solve is launched.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Bl_NpA,dBl_dx_NpApm,dFspring_dx_Npm,electrical_I_ohm,electrical_x_Vpm,electrical_u,electrical_T_VpK,mechanical_I_NpA,mechanical_x_Npm,mechanical_u,thermal_I_WpA,thermal_u,thermal_T_WpK,LpR_s,frozen_resonance_Hz\n"+string.Join(",",N(ForceFactor),N(FactorDerivative),N(SpringDerivative),N(ElectricalCurrent),N(ElectricalPosition),N(ElectricalVelocity),N(ElectricalKelvin),N(ForceCurrent),N(ForcePosition),N(ForceVelocity),N(HeatCurrent),N(HeatVelocity),N(HeatKelvin),N(MagneticTau),N(FrozenResonance))+"\n";
        }
    }
}
