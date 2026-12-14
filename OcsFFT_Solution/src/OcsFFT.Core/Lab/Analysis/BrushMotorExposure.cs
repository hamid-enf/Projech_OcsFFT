using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorExposureSegment
    {
        public double Start { get; }
        public double End { get; internal set; }
        public string Mode { get; }
        public int AcceptedIntervals { get; internal set; }
        public double SignedTerminalWork { get; internal set; }
        public double SignedShaftSourceWork { get; internal set; }
        public double MotorHeatWork { get; internal set; }
        public double LoadHeatWork { get; internal set; }
        public double MaximumAbsCurrent { get; internal set; }
        public double MaximumAbsSpeed { get; internal set; }
        public double MaximumKelvin { get; internal set; }
        internal MotorExposureSegment(double start,string mode)
        {
            Start=start;
            End=start;
            Mode=mode;
        }
    }
    public sealed class BrushMotorExposure
    {
        public IReadOnlyList<MotorExposureSegment> Segments { get; }
        public double StandstillBand { get; }
        public double TorqueBand { get; }
        public double PeakCurrent { get; }
        public double PeakSpeed { get; }
        public double PeakKelvin { get; }
        public double TotalSeconds { get; }
        public BrushMotorExposure(PhysicalAssemblyRun run,string component,double speedBand,double torqueBand)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(speedBand)||!double.IsFinite(torqueBand)||speedBand<0||torqueBand<0)
                throw new ArgumentException("Actual retained motor trajectory and explicit nonnegative classification bands required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.Motor?.Model??throw new ArgumentException("Actual motor required.");
            if(speedBand>=model.V("maximumSpeed")||torqueBand>=model.V("maximumCurrent")*model.V("constant"))
                throw new ArgumentException("Exposure classification bands must lie inside independently retained motor support.");
            StandstillBand=speedBand;
            TorqueBand=torqueBand;
            var rows=new List<MotorExposureSegment>();
            MotorExposureSegment active=null;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=new BrushMotorInterval(run,component,index);
                bool slow=Math.Abs(point.Speed)<=speedBand;
                bool weak=Math.Abs(point.ElectromagneticTorque)<=torqueBand;
                string mode=slow?(weak?"near-rest-low-torque":"near-rest-loaded"):
                    weak?"moving-low-electromagnetic-torque":point.Speed*point.ElectromagneticTorque>0?"electromagnetic-motoring":"electromagnetic-braking";
                if(active==null||active.Mode!=mode)
                {
                    active=new MotorExposureSegment(point.Start,mode);
                    rows.Add(active);
                }
                active.End=point.End;
                active.AcceptedIntervals++;
                active.SignedTerminalWork+=point.TerminalWork;
                active.SignedShaftSourceWork+=point.ShaftSourceWork;
                active.MotorHeatWork+=point.Step*point.MotorHeat;
                active.LoadHeatWork+=point.Step*point.LoadFrictionHeat;
                active.MaximumAbsCurrent=Math.Max(active.MaximumAbsCurrent,Math.Abs(point.Amps));
                active.MaximumAbsSpeed=Math.Max(active.MaximumAbsSpeed,Math.Abs(point.Speed));
                active.MaximumKelvin=Math.Max(active.MaximumKelvin,point.Kelvin);
            }
            Segments=rows.AsReadOnly();
            PeakCurrent=rows.Max(p=>p.MaximumAbsCurrent);
            PeakSpeed=rows.Max(p=>p.MaximumAbsSpeed);
            PeakKelvin=rows.Max(p=>p.MaximumKelvin);
            TotalSeconds=rows.Sum(p=>p.End-p.Start);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted motor mode exposure, not hidden crossing estimates\n");
            text.AppendLine("Explicit speed/torque bands "+N(StandstillBand)+" rad/s / "+N(TorqueBand)+" N*m; represented duration "+N(TotalSeconds)+" s");
            text.AppendLine("Peak accepted |I| / |speed| / temperature "+N(PeakCurrent)+" A / "+N(PeakSpeed)+" rad/s / "+N(PeakKelvin)+" K");
            foreach(var p in Segments)
                text.AppendLine("["+N(p.Start)+", "+N(p.End)+"] s "+p.Mode+" | intervals "+p.AcceptedIntervals+" | signed terminal/shaft work "+N(p.SignedTerminalWork)+" / "+N(p.SignedShaftSourceWork)+" J | motor/load heat "+N(p.MotorHeatWork)+" / "+N(p.LoadHeatWork)+" J");
            text.AppendLine("Segments classify accepted endpoints with explicit bands and coalesce only adjacent equal modes. Boundaries are accepted interval boundaries, NOT interpolated exact zero-speed, stall, current-zero, contact, impact or commutation crossings. Near-rest-loaded does not certify hardware stall, static equilibrium, locked rotor, rated torque or safe exposure duration. Negative torque-speed conversion does not by itself prove source regeneration; magnetic storage, terminal losses and bus storage remain independent receipts. Initial assumptions do not add fictitious exposure time.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,mode,intervals,signed_terminal_J,signed_shaft_source_J,motor_heat_J,load_heat_J,max_abs_current_A,max_abs_speed_rad_s,max_kelvin\n");
            foreach(var p in Segments)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.Mode,p.AcceptedIntervals,N(p.SignedTerminalWork),N(p.SignedShaftSourceWork),N(p.MotorHeatWork),N(p.LoadHeatWork),N(p.MaximumAbsCurrent),N(p.MaximumAbsSpeed),N(p.MaximumKelvin)));
            return text.ToString();
        }
    }
}
