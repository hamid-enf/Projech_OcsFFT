using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public TrackHoldConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double ElectricalClosure => TerminalWork-Step*Reconstructed.Heat-Reconstructed.FieldIncrement-Reconstructed.FieldDefect;
        public double CombinedClosure => TerminalWork-Reconstructed.FieldIncrement-Reconstructed.FieldDefect-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork;
        public double CorrectedElectricalIdentity => ElectricalClosure+Reconstructed.ResidualWork;
        public TrackHoldInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted track/hold interval required, not initialization.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.TrackHold??throw new ArgumentException("Actual independent dielectric track/hold required.");
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            double State(string key) => point.State(run.Layout,part,key);
            double Before(string key) => previous.State(run.Layout,part,key);
            Reconstructed=new TrackHoldConstitutive(m,TrackHoldHybrid.Command(previous.NextMemory,component),Step,V,Old,
                State(TrackHoldModel.Gate),Before(TrackHoldModel.Gate),State(TrackHoldModel.Absorption),Before(TrackHoldModel.Absorption),State(TrackHoldModel.Temperature),Before(TrackHoldModel.Temperature),part.Environment.At((Start+End)*.5));
            TerminalWork=Step*TrackHoldModel.Pins.Sum(pin=>V(pin)*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=TrackHoldModel.Pins.Max(pin=>Math.Abs(Reconstructed.Currents[pin]-point.TerminalCurrents[component+":"+pin]));
            double observation=0;
            foreach(var item in Reconstructed.Observations)
            {
                if(!point.Observations.TryGetValue(component+".track-hold."+item.Key,out var actual)||actual.Unit!=item.Value.Unit) throw new ArgumentException("Missing or differently dimensioned retained track/hold observation: "+item.Key);
                observation=Math.Max(observation,Math.Abs(actual.Value-item.Value.Value));
            }
            MaximumObservationResidual=observation;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual track/hold interval reconstruction\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; used command "+p.Command+" (-1 unpowered, 0 hold, 1 track)");
            text.AppendLine("Actual gate "+N(p.GateVolts)+" V; absorption field "+N(p.AbsorptionVolts)+" V; sampling path "+N(p.ChannelSiemens)+" S");
            text.AppendLine("All-six-pin work "+N(TerminalWork)+" J; physical resistor/bias heat "+N(p.Heat)+" W; electrical field increment/BE defect "+N(p.FieldIncrement)+" / "+N(p.FieldDefect)+" J");
            text.AppendLine("Die increment/ambient export "+N(p.ThermalIncrement)+" / "+N(p.AmbientWork)+" J; electrical/thermal/combined closure "+N(ElectricalClosure)+" / "+N(p.ThermalResidual)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Gate/absorption KCL "+N(p.GateResidual)+" / "+N(p.AbsorptionResidual)+" A; internal residual work "+N(p.ResidualWork)+" J; corrected electrical identity "+N(CorrectedElectricalIdentity)+" J");
            text.AppendLine("Current reconstruction "+N(MaximumPinResidual)+" A; mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("The same published evaluator is used for interval reconstruction and stamping: this is receipt consistency, not independent validation. External VSS eliminates internal gate and dielectric KCL algebraically; remaining internal residual work is disclosed, never added to heat. H is an actual wired hold-capacitor node; OUT is a supply-powered resistive-divider buffer, not ideal voltage forcing or a calibrated op amp. Buffer gain/bandwidth, offset/noise and transistor switching are not inferred.");
            return text.ToString();
        }
    }
    public sealed class TrackHoldHistory
    {
        public System.Collections.Generic.IReadOnlyList<TrackHoldInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Intervals.Sum(p=>p.Reconstructed.FieldIncrement);
        public double FieldDefect => Intervals.Sum(p=>p.Reconstructed.FieldDefect);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double HeatWork => Intervals.Sum(p=>p.Step*p.Reconstructed.Heat);
        public double Closure => TerminalWork-FieldIncrement-FieldDefect-ThermalIncrement-AmbientWork;
        public TrackHoldHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty track/hold work window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual accepted track/hold energy history\nAll-pin work "+N(TerminalWork)+" J; field increment/BE defect "+N(FieldIncrement)+" / "+N(FieldDefect)+" J\nHeat "+N(HeatWork)+" J; die increment "+N(ThermalIncrement)+" J; ambient export "+N(AmbientWork)+" J; closure "+N(Closure)+" J\nInitial hold, gate and absorption fields are declared inventory, not source delivery. Numerical defect and internal KCL residual work are not die heating. No short-window efficiency or acquisition precision qualification is inferred.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,command,kelvin,heat_W,terminal_J,field_increment_J,BE_defect_J,thermal_increment_J,ambient_J,closure_J,gate_KCL_A,absorption_KCL_A,residual_work_J\n");
            foreach(var p in Intervals)
            {
                var q=p.Reconstructed;
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),q.Command,N(q.Kelvin),N(q.Heat),N(p.TerminalWork),N(q.FieldIncrement),N(q.FieldDefect),N(q.ThermalIncrement),N(q.AmbientWork),N(p.CombinedClosure),N(q.GateResidual),N(q.AbsorptionResidual),N(q.ResidualWork)));
            }
            return text.ToString();
        }
    }
}
