using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public ElectrostaticConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double CombinedClosure => TerminalWork-Reconstructed.FieldIncrement-Reconstructed.KineticIncrement-Reconstructed.PotentialIncrement-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork-Reconstructed.DampingExport-Reconstructed.LoadWork-Reconstructed.MethodDefect;
        public ElectrostaticInterval(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial electrostatic interval required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic construction required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Component=component;
            Start=old.Seconds;
            End=p.Seconds;
            double S(string key) => p.State(run.Layout,part,key);
            double Old(string key) => old.State(run.Layout,part,key);
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            Reconstructed=new ElectrostaticConstitutive(m,Step,v,ov,S(ElectrostaticModel.Position),Old(ElectrostaticModel.Position),S(ElectrostaticModel.Velocity),Old(ElectrostaticModel.Velocity),S(ElectrostaticModel.Absorption),Old(ElectrostaticModel.Absorption),S(ElectrostaticModel.Temperature),Old(ElectrostaticModel.Temperature),part.Environment.At((Start+End)*.5),part.Drive.At((Start+End)*.5));
            TerminalWork=Step*ElectrostaticModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=Math.Max(Math.Abs(p.TerminalCurrents[component+":P"]-Reconstructed.TerminalAmps),Math.Abs(p.TerminalCurrents[component+":N"]+Reconstructed.TerminalAmps));
            double maximum=0;
            foreach(var observation in Reconstructed.Observations)
            {
                if(!p.Observations.TryGetValue(component+".electrostatic."+observation.Key,out var actual)||actual.Unit!=observation.Value.Unit) throw new ArgumentException("Missing/differently dimensioned actual electrostatic observation "+observation.Key);
                maximum=Math.Max(maximum,Math.Abs(actual.Value-observation.Value.Value));
            }
            MaximumObservationResidual=maximum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual reciprocal electrostatic interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; terminal / internal dielectric "+N(p.Volts)+" / "+N(p.AbsorptionVolts)+" V");
            text.AppendLine("Actual displacement / velocity "+N(p.Position)+" m / "+N(p.Velocity)+" m/s; electrode/suspension / chamber "+N(p.Kelvin)+" / "+N(p.Ambient)+" K");
            text.AppendLine("Terminal / clamped-field / motion / absorption / leakage current "+N(p.TerminalAmps)+" / "+N(p.ClampedAmps)+" / "+N(p.MotionAmps)+" / "+N(p.AbsorptionAmps)+" / "+N(p.LeakAmps)+" A");
            text.AppendLine("Electric / spring / prescribed opposing force "+N(p.ElectricForce)+" / "+N(p.SpringForce)+" / "+N(p.LoadForce)+" N");
            text.AppendLine("Dielectric / leakage / internal damping heat "+N(p.DielectricHeat)+" / "+N(p.LeakHeat)+" / "+N(p.DampingHeat)+" W");
            text.AppendLine("All-terminal input "+N(TerminalWork)+" J; field / kinetic / spring / sensible increments "+N(p.FieldIncrement)+" / "+N(p.KineticIncrement)+" / "+N(p.PotentialIncrement)+" / "+N(p.ThermalIncrement)+" J");
            text.AppendLine("Chamber / external damping / signed mechanical load export "+N(p.AmbientWork)+" / "+N(p.DampingExport)+" / "+N(p.LoadWork)+" J");
            text.AppendLine("Gap "+N(p.Observations["gap"].Value)+" m; the variable-gap field remainder is signed and is not a physical heater or guaranteed numerical dissipation.");
            text.AppendLine("Signed field / kinetic / spring BE terms "+N(p.FieldDefect)+" / "+N(p.KineticDefect)+" / "+N(p.SpringDefect)+" J");
            text.AppendLine("Kinematic / force / dielectric / thermal residuals "+N(p.KinematicResidual)+" m / "+N(p.MechanicalResidual)+" N / "+N(p.AbsorptionResidual)+" C / "+N(p.ThermalResidual)+" J");
            text.AppendLine("Combined closure "+N(CombinedClosure)+" J; closure minus residual-work identity "+N(p.Closure-p.ResidualWork)+" J; pin reconstruction "+N(MaximumPinResidual)+" A; maximum mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("Gap current is computed from the exact endpoint charge change, with C(new)*deltaVoltage plus oldVoltage*deltaC; it is never replaced by a guessed constant coupling times velocity. This preserves the explicit kinematic-residual work identity. Positive load force opposes positive velocity; signed negative load work supplies mechanical energy. Initial field/motion inventory may return electrical work. This shared-evaluator receipt is not independent law validation, microscopic electrode/suspension physics, sound radiation, safety or manufacturer qualification.");
            return text.ToString();
        }
    }
    public sealed class ElectrostaticHistory
    {
        public IReadOnlyList<ElectrostaticInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Intervals.Sum(p=>p.Reconstructed.FieldIncrement);
        public double KineticIncrement => Intervals.Sum(p=>p.Reconstructed.KineticIncrement);
        public double PotentialIncrement => Intervals.Sum(p=>p.Reconstructed.PotentialIncrement);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double MechanicalWork => Intervals.Sum(p=>p.Reconstructed.LoadWork+p.Reconstructed.DampingExport);
        public double MethodDefect => Intervals.Sum(p=>p.Reconstructed.MethodDefect);
        public double Closure => TerminalWork-FieldIncrement-KineticIncrement-PotentialIncrement-ThermalIncrement-AmbientWork-MechanicalWork-MethodDefect;
        public ElectrostaticHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained nonempty electrostatic work window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrostaticInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual coupled electrostatic field / motion / thermal history\n");
            text.AppendLine("Terminal input "+N(TerminalWork)+" J; field / kinetic / spring changes "+N(FieldIncrement)+" / "+N(KineticIncrement)+" / "+N(PotentialIncrement)+" J");
            text.AppendLine("Sensible increment / chamber export / mechanical load+damping export "+N(ThermalIncrement)+" / "+N(AmbientWork)+" / "+N(MechanicalWork)+" J");
            text.AppendLine("Numerical defects "+N(MethodDefect)+" J; physical internal heat "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.Heat))+" J (already in sensible/chamber accounting); closure "+N(Closure)+" J");
            text.AppendLine("Finite-window energy can move in either electrical/mechanical direction. External damping is exported mechanical energy, not electrode/suspension heating or a resolved acoustic field. The variable-gap field remainder may be signed; it and other numerical defects remain distinct from physical losses. This is not actuator efficiency, sensor calibration, acoustic power, fatigue or timestep convergence certification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,terminal_J,field_increment_J,kinetic_increment_J,spring_increment_J,sensible_increment_J,ambient_J,external_damping_J,signed_load_J,field_BE_J,kinetic_BE_J,spring_BE_J,heat_W,closure_J\n");
            foreach(var interval in Intervals)
            {
                var p=interval.Reconstructed;
                text.AppendLine(string.Join(",",N(interval.Start),N(interval.End),N(interval.TerminalWork),N(p.FieldIncrement),N(p.KineticIncrement),N(p.PotentialIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.DampingExport),N(p.LoadWork),N(p.FieldDefect),N(p.KineticDefect),N(p.SpringDefect),N(p.Heat),N(interval.CombinedClosure)));
            }
            return text.ToString();
        }
    }
}
