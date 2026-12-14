using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BrushMotorHistory
    {
        public string Component { get; }
        public IReadOnlyList<BrushMotorInterval> Points { get; }
        public double TerminalWork { get; }
        public double ShaftSourceWork { get; }
        public double MagneticIncrement { get; }
        public double KineticIncrement { get; }
        public double SpringIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double LoadHeat { get; }
        public double MethodDefect { get; }
        public double CombinedClosure => TerminalWork+ShaftSourceWork-MagneticIncrement-KineticIncrement-SpringIncrement-ThermalIncrement-AmbientWork-LoadHeat-MethodDefect;
        public double GeneratingSeconds { get; }
        public double MotoringSeconds { get; }
        public double MaximumPinResidual { get; }
        public double MaximumVoltageResidual { get; }
        public double MaximumTorqueResidual { get; }
        public double MaximumThermalResidual { get; }
        public double MinimumSpeed { get; }
        public double MaximumSpeed { get; }
        public double MinimumKelvin { get; }
        public double MaximumKelvin { get; }
        public double NetRevolutions { get; }
        public BrushMotorHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained motor interval window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.Motor==null) throw new ArgumentException("Actual motor construction required.");
            var rows=Enumerable.Range(first+1,end-first).Select(i=>new BrushMotorInterval(run,component,i)).ToArray();
            Component=component;
            Points=Array.AsReadOnly(rows);
            TerminalWork=rows.Sum(p=>p.TerminalWork);
            ShaftSourceWork=rows.Sum(p=>p.ShaftSourceWork);
            MagneticIncrement=rows.Sum(p=>p.MagneticIncrement);
            KineticIncrement=rows.Sum(p=>p.KineticIncrement);
            SpringIncrement=rows.Sum(p=>p.SpringIncrement);
            ThermalIncrement=rows.Sum(p=>p.ThermalIncrement);
            AmbientWork=rows.Sum(p=>p.AmbientWork);
            LoadHeat=rows.Sum(p=>p.Step*p.LoadFrictionHeat);
            MethodDefect=rows.Sum(p=>p.MethodDefect);
            GeneratingSeconds=rows.Where(p=>p.Volts*p.Amps<0).Sum(p=>p.Step);
            MotoringSeconds=rows.Where(p=>p.Volts*p.Amps>0).Sum(p=>p.Step);
            MaximumPinResidual=rows.Max(p=>p.MaximumPinResidual);
            MaximumVoltageResidual=rows.Max(p=>Math.Abs(p.VoltageLawResidual));
            MaximumTorqueResidual=rows.Max(p=>Math.Abs(p.TorqueLawResidual));
            MaximumThermalResidual=rows.Max(p=>Math.Abs(p.ThermalResidual));
            MinimumSpeed=Math.Min(run.Samples[first].State(run.Layout,part,BrushMotorModel.Speed),rows.Min(p=>p.Speed));
            MaximumSpeed=Math.Max(run.Samples[first].State(run.Layout,part,BrushMotorModel.Speed),rows.Max(p=>p.Speed));
            MinimumKelvin=Math.Min(run.Samples[first].State(run.Layout,part,BrushMotorModel.Temperature),rows.Min(p=>p.Kelvin));
            MaximumKelvin=Math.Max(run.Samples[first].State(run.Layout,part,BrushMotorModel.Temperature),rows.Max(p=>p.Kelvin));
            NetRevolutions=(rows.Last().Angle-run.Samples[first].State(run.Layout,part,BrushMotorModel.Angle))/(2*Math.PI);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual motor selected-window field/shaft/thermal ledger / "+Component+"\n");
            text.AppendLine("Accepted intervals "+Points.Count+"; "+N(Points[0].Start)+" to "+N(Points.Last().End)+" s");
            text.AppendLine("Signed terminal work "+N(TerminalWork)+" J; external shaft-source work "+N(ShaftSourceWork)+" J");
            text.AppendLine("Magnetic/kinetic/spring increments "+N(MagneticIncrement)+" / "+N(KineticIncrement)+" / "+N(SpringIncrement)+" J");
            text.AppendLine("Motor thermal increment "+N(ThermalIncrement)+" J; motor ambient export "+N(AmbientWork)+" J; external load friction export "+N(LoadHeat)+" J; method defect "+N(MethodDefect)+" J");
            text.AppendLine("Combined closure "+N(CombinedClosure)+" J; actual motoring/generating exposure "+N(MotoringSeconds)+" / "+N(GeneratingSeconds)+" s");
            text.AppendLine("Speed min/max "+N(MinimumSpeed)+" / "+N(MaximumSpeed)+" rad/s; motor temperature min/max "+N(MinimumKelvin)+" / "+N(MaximumKelvin)+" K; net unwrapped travel "+N(NetRevolutions)+" revolutions");
            text.AppendLine("Maximum pin/voltage/torque/thermal residuals "+N(MaximumPinResidual)+" A / "+N(MaximumVoltageResidual)+" V / "+N(MaximumTorqueResidual)+" N*m / "+N(MaximumThermalResidual)+" J");
            text.AppendLine("A finite window can consume/release initial kinetic, magnetic, spring or thermal energy. No terminal-work ratio is relabelled as steady-state motor efficiency. Regenerative terminal power does not establish bench-source sink capability; inspect actual bus-source absorption and reservoir work separately. No executed accuracy or regression verdict is implied.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,start_s,end_s,volts,amps,speed_rad_s,angle_rad,kelvin,back_emf_V,electromagnetic_Nm,external_Nm,terminal_J,shaft_source_J,magnetic_increment_J,kinetic_increment_J,spring_increment_J,thermal_increment_J,ambient_J,load_heat_J,method_defect_J,combined_closure_J,voltage_residual_V,torque_residual_Nm,pin_residual_A\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(p.Start),N(p.End),N(p.Volts),N(p.Amps),N(p.Speed),N(p.Angle),N(p.Kelvin),N(p.BackEmf),N(p.ElectromagneticTorque),N(p.ExternalTorque),N(p.TerminalWork),N(p.ShaftSourceWork),N(p.MagneticIncrement),N(p.KineticIncrement),N(p.SpringIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.Step*p.LoadFrictionHeat),N(p.MethodDefect),N(p.CombinedClosure),N(p.VoltageLawResidual),N(p.TorqueLawResidual),N(p.MaximumPinResidual)));
            return text.ToString();
        }
    }
}
