using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayContactHistory
    {
        public string Component { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<RelayContactInterval> Intervals { get; }
        public double RepresentedSeconds { get; }
        public double CoreWork { get; }
        public double CompleteWork { get; }
        public double MagneticIncrement { get; }
        public double MechanicalIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double MethodDefect { get; }
        public double Closure => CoreWork-MagneticIncrement-MechanicalIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        public double PhysicalHardStopHeat { get; }
        public double PhysicalDampingHeat { get; }
        public double CoilJouleHeat { get; }
        public double NoJouleHeat { get; }
        public double NcJouleHeat { get; }
        public double MaximumAbsoluteIntervalClosure { get; }
        public double MaximumAbsoluteThermalResidual { get; }
        public int RepresentedNoTouchChanges { get; }
        public int RepresentedNcTouchChanges { get; }
        public double RepresentedBothOpenSeconds { get; }
        public double RepresentedNoTouchSeconds { get; }
        public double RepresentedNcTouchSeconds { get; }
        public RelayContactHistory(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted compliant-relay history required.");
            var intervals=Enumerable.Range(1,run.Samples.Count-1).Select(i=>new RelayContactInterval(run,component,i)).ToArray();
            int noChanges=0,ncChanges=0;
            for(int index=1;index<intervals.Length;index++)
            {
                if(intervals[index].Start!=intervals[index-1].End) throw new ArgumentException("Actual compliant relay interval inventory has a gap.");
                if(intervals[index].No.Touching!=intervals[index-1].No.Touching) noChanges++;
                if(intervals[index].Nc.Touching!=intervals[index-1].Nc.Touching) ncChanges++;
            }
            Component=component;
            CompleteRun=run.IsComplete;
            Intervals=Array.AsReadOnly(intervals);
            RepresentedSeconds=intervals.Sum(p=>p.Seconds);
            CoreWork=intervals.Sum(p=>p.CoreTerminalWork);
            CompleteWork=intervals.Sum(p=>p.CompleteComponentWork);
            MagneticIncrement=intervals.Sum(p=>p.MagneticIncrement);
            MechanicalIncrement=intervals.Sum(p=>p.MechanicalIncrement);
            ThermalIncrement=intervals.Sum(p=>p.ThermalIncrement);
            AmbientWork=intervals.Sum(p=>p.AmbientWork);
            MethodDefect=intervals.Sum(p=>p.TotalMethodDefect);
            PhysicalHardStopHeat=intervals.Sum(p=>p.HardStopWork);
            PhysicalDampingHeat=intervals.Sum(p=>p.FrameDampingWork+p.ContactDampingWork);
            CoilJouleHeat=intervals.Sum(p=>p.CoilJouleWork);
            NoJouleHeat=intervals.Sum(p=>p.NoJouleWork);
            NcJouleHeat=intervals.Sum(p=>p.NcJouleWork);
            MaximumAbsoluteIntervalClosure=intervals.Max(p=>Math.Abs(p.Closure));
            MaximumAbsoluteThermalResidual=intervals.Max(p=>Math.Max(Math.Abs(p.CoilThermalResidual),Math.Max(Math.Abs(p.NoThermalResidual),Math.Abs(p.NcThermalResidual))));
            RepresentedNoTouchChanges=noChanges;
            RepresentedNcTouchChanges=ncChanges;
            RepresentedBothOpenSeconds=intervals.Where(p=>!p.No.Touching&&!p.Nc.Touching).Sum(p=>p.Seconds);
            RepresentedNoTouchSeconds=intervals.Where(p=>p.No.Touching).Sum(p=>p.Seconds);
            RepresentedNcTouchSeconds=intervals.Where(p=>p.Nc.Touching).Sum(p=>p.Seconds);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual represented pressure-contact relay history / "+Component+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; accepted intervals = "+Intervals.Count+"; represented time = "+N(RepresentedSeconds)+" s");
            text.AppendLine("Core terminal work = "+N(CoreWork)+" J; complete component work = "+N(CompleteWork)+" J; added dielectric contribution = "+N(CompleteWork-CoreWork)+" J");
            text.AppendLine("Magnetic / mechanical / thermal storage increments = "+N(MagneticIncrement)+" / "+N(MechanicalIncrement)+" / "+N(ThermalIncrement)+" J");
            text.AppendLine("Signed ambient export = "+N(AmbientWork)+" J; numerical method defect = "+N(MethodDefect)+" J");
            text.AppendLine("Core combined closure = "+N(Closure)+" J; maximum absolute interval closure = "+N(MaximumAbsoluteIntervalClosure)+" J");
            text.AppendLine("Actual coil / NO / NC Joule heat = "+N(CoilJouleHeat)+" / "+N(NoJouleHeat)+" / "+N(NcJouleHeat)+" J");
            text.AppendLine("Physical hard-stop / viscous-contact heat deposited in retained thermal states = "+N(PhysicalHardStopHeat)+" / "+N(PhysicalDampingHeat)+" J");
            text.AppendLine("Maximum actual thermal rate residual = "+N(MaximumAbsoluteThermalResidual)+" W");
            text.AppendLine("Represented NO / NC touching durations = "+N(RepresentedNoTouchSeconds)+" / "+N(RepresentedNcTouchSeconds)+" s; both geometrically open = "+N(RepresentedBothOpenSeconds)+" s");
            text.AppendLine("Represented adjacent-endpoint NO / NC touching changes = "+RepresentedNoTouchChanges+" / "+RepresentedNcTouchChanges);
            text.AppendLine("Touch changes and durations are endpoint-held represented evidence, not hidden substep crossings, a prescribed bounce waveform, continuous-time contact chatter or a calibrated operate/release specification. Positive geometrical compression can still have zero compressive force during unilateral release, so touching alone does not imply pressure conductance.");
            text.AppendLine("Joule, physical damping and impact heat are INTERNAL transfers into thermal storage; adding them again as external losses would double-count. Numerical BE/splitting defects remain separate and are not deposited as material heat.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,start_s,end_s,position_m,BE_velocity_m_per_s,linkage_Vs,coil_kelvin,NO_kelvin,NC_kelvin,ambient_kelvin,coil_ohms,coil_a,NO_a,NC_a,NO_compression_m,NC_compression_m,NO_normal_N,NC_normal_N,NO_pressure_S,NC_pressure_S,core_work_J,complete_work_J,magnetic_increment_J,mechanical_increment_J,thermal_increment_J,ambient_work_J,method_defect_J,closure_J,physical_stop_heat_J,physical_damping_heat_J,NO_touching,NC_touching\n");
            foreach(var r in Intervals)
            {
                var fields=new List<string> {Q(Component)};
                fields.AddRange(new[] {r.Start,r.End,r.Position,r.IntervalVelocity,r.Linkage,r.CoilKelvin,r.NoKelvin,r.NcKelvin,r.Ambient,r.CoilOhms,r.CoilAmps,r.NoAmps,r.NcAmps,r.No.Compression,r.Nc.Compression,r.No.NormalForce,r.Nc.NormalForce,r.No.Conductance,r.Nc.Conductance,r.CoreTerminalWork,r.CompleteComponentWork,r.MagneticIncrement,r.MechanicalIncrement,r.ThermalIncrement,r.AmbientWork,r.TotalMethodDefect,r.Closure,r.HardStopWork,r.FrameDampingWork+r.ContactDampingWork}.Select(N));
                fields.Add(r.No.Touching?"true":"false");
                fields.Add(r.Nc.Touching?"true":"false");
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
