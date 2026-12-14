using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public MovingCoilConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double StoredIncrement => Reconstructed.FieldIncrement+Reconstructed.KineticIncrement+Reconstructed.PotentialIncrement+Reconstructed.ThermalIncrement;
        public double MethodDefect => Reconstructed.FieldDefect+Reconstructed.InertialDefect+Reconstructed.SuspensionDefect;
        public double ExportWork => Reconstructed.AmbientWork+Reconstructed.AcousticWork;
        public double CombinedClosure => TerminalWork-StoredIncrement-MethodDefect-ExportWork;
        public MovingCoilInterval(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial moving-coil interval required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving-coil construction required.");
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            double S(string key) => point.State(run.Layout,part,key);
            double P(string key) => previous.State(run.Layout,part,key);
            double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            double old=previous.NodeVolts[part.Node("P")]-previous.NodeVolts[part.Node("N")];
            Reconstructed=new MovingCoilConstitutive(m,Step,volts,old,S(MovingCoilModel.Current),P(MovingCoilModel.Current),S(MovingCoilModel.Position),P(MovingCoilModel.Position),S(MovingCoilModel.Velocity),P(MovingCoilModel.Velocity),S(MovingCoilModel.Temperature),P(MovingCoilModel.Temperature),S(MovingCoilModel.Pressure),P(MovingCoilModel.Pressure),part.Environment.At((Start+End)*.5));
            TerminalWork=Step*MovingCoilModel.Pins.Sum(pin=>point.NodeVolts[part.Node(pin)]*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=Math.Max(Math.Abs(point.TerminalCurrents[component+":P"]-Reconstructed.TerminalAmps),Math.Abs(point.TerminalCurrents[component+":N"]+Reconstructed.TerminalAmps));
            double maximum=0;
            foreach(var observation in Reconstructed.Observations)
            {
                if(!point.Observations.TryGetValue(component+".moving-coil."+observation.Key,out var actual)||actual.Unit!=observation.Value.Unit) throw new ArgumentException("Missing/differently dimensioned moving-coil observation "+observation.Key);
                maximum=Math.Max(maximum,Math.Abs(actual.Value-observation.Value.Value));
            }
            MaximumObservationResidual=maximum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual reciprocal moving-coil interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s | terminal voltage / branch current / total current "+N(p.Volts)+" V / "+N(p.Amps)+" A / "+N(p.TerminalAmps)+" A");
            text.AppendLine("Actual displacement / velocity / coil temperature "+N(p.Position)+" m / "+N(p.Velocity)+" m/s / "+N(p.Kelvin)+" K");
            text.AppendLine("Reciprocal force / back EMF "+N(p.Force)+" N / "+N(p.BackEmf)+" V; restoring force "+N(p.SpringForce)+" N");
            text.AppendLine("Actual back-cavity gauge pressure "+N(p.Pressure)+" Pa; pressure-flow residual "+N(p.PressureResidual)+" m³/s; resistive vent export "+N(p.CavityVentWatts)+" W");
            text.AppendLine("Joule / leakage / suspension heat "+N(p.JouleHeat)+" / "+N(p.LeakHeat)+" / "+N(p.SuspensionHeat)+" W; acoustic viscous export "+N(p.AcousticWatts)+" W");
            text.AppendLine("Actual terminal work "+N(TerminalWork)+" J; electric+magnetic+compressive / kinetic / suspension / thermal increments "+N(p.FieldIncrement)+" / "+N(p.KineticIncrement)+" / "+N(p.PotentialIncrement)+" / "+N(p.ThermalIncrement)+" J");
            text.AppendLine("Field / inertia / convex suspension numerical defects "+N(p.FieldDefect)+" / "+N(p.InertialDefect)+" / "+N(p.SuspensionDefect)+" J");
            text.AppendLine("Ambient / acoustic exports "+N(p.AmbientWork)+" / "+N(p.AcousticWork)+" J; combined closure "+N(CombinedClosure)+" J");
            text.AppendLine("Electrical / mechanical / kinematic / thermal residual "+N(p.ElectricalResidual)+" V / "+N(p.MechanicalResidual)+" N / "+N(p.KinematicResidual)+" m / "+N(p.ThermalResidual)+" J");
            text.AppendLine("Closure minus explicit residual work "+N(p.Closure-p.ResidualWork)+" J; pin / mixed-unit observation reconstruction "+N(MaximumPinResidual)+" A / "+N(MaximumObservationResidual));
            text.AppendLine("Reuses published stamping law for consistency, not independent validation. Initial fields and motion are inventory, not input work. All three method defects are numerical, never heat or acoustic output. Acoustic damping exports lumped energy; no room pressure, dB SPL, radiation pattern, air density or calibrated sound waveform is inferred. Bl(x) is used reciprocally in force and back EMF; no hidden imposed cone motion exists.");
            return text.ToString();
        }
    }
    public sealed class MovingCoilHistory
    {
        public IReadOnlyList<MovingCoilInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double StoredIncrement => Intervals.Sum(p=>p.StoredIncrement);
        public double MethodDefect => Intervals.Sum(p=>p.MethodDefect);
        public double ExportWork => Intervals.Sum(p=>p.ExportWork);
        public double Closure => TerminalWork-StoredIncrement-MethodDefect-ExportWork;
        public MovingCoilHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Nonempty retained actual moving-coil window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new MovingCoilInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual moving-coil window energy\n");
            text.AppendLine("Terminal input "+N(TerminalWork)+" J; total storage increment "+N(StoredIncrement)+" J; numerical defects "+N(MethodDefect)+" J; ambient+acoustic export "+N(ExportWork)+" J; closure "+N(Closure)+" J");
            text.AppendLine("Joule+insulation+suspension dissipated work "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.Heat))+" J (already enters thermal storage/export; do not subtract twice)");
            text.AppendLine("Acoustic viscous energy "+N(Intervals.Sum(p=>p.Reconstructed.AcousticWork))+" J; reversible electromagnetic work "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.Force*p.Reconstructed.Velocity))+" J");
            text.AppendLine("Signed window input can be negative when initial mechanical or magnetic energy regenerates into the circuit. Near-zero final residual does not exclude larger interval residuals; maximum absolute interval closure "+N(Intervals.Max(p=>Math.Abs(p.CombinedClosure)))+" J. This is not electrical-to-sound efficiency certification or convergence evidence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,terminal_J,field_increment_J,kinetic_increment_J,potential_increment_J,thermal_increment_J,field_BE_J,inertial_BE_J,suspension_BE_J,ambient_J,acoustic_J,closure_J\n");
            foreach(var interval in Intervals)
            {
                var p=interval.Reconstructed;
                text.AppendLine(string.Join(",",N(interval.Start),N(interval.End),N(interval.TerminalWork),N(p.FieldIncrement),N(p.KineticIncrement),N(p.PotentialIncrement),N(p.ThermalIncrement),N(p.FieldDefect),N(p.InertialDefect),N(p.SuspensionDefect),N(p.AmbientWork),N(p.AcousticWork),N(interval.CombinedClosure)));
            }
            return text.ToString();
        }
    }
}
