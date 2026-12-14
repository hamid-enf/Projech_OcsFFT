using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public WeightedDacConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double MaximumGateResidual => Reconstructed.GateResiduals.Max(v=>Math.Abs(v));
        public double ElectricalClosure => TerminalWork-Step*Reconstructed.Heat-Reconstructed.FieldIncrement-Reconstructed.FieldDefect;
        public double CombinedClosure => TerminalWork-Reconstructed.FieldIncrement-Reconstructed.FieldDefect-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork;
        public double GateCorrectedElectricalIdentity => ElectricalClosure+Reconstructed.GateResidualWork;
        public WeightedDacInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted weighted DAC interval required, not initialization.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.WeightedDac??throw new ArgumentException("Actual independent finite-gate weighted DAC required.");
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            var gates=Enumerable.Range(0,5).Select(c=>point.State(run.Layout,part,WeightedDacModel.Gate(c))).ToArray();
            var old=Enumerable.Range(0,5).Select(c=>previous.State(run.Layout,part,WeightedDacModel.Gate(c))).ToArray();
            double kelvin=point.State(run.Layout,part,WeightedDacModel.Temperature),prior=previous.State(run.Layout,part,WeightedDacModel.Temperature);
            Reconstructed=new WeightedDacConstitutive(m,WeightedDacHybrid.Word(previous.NextMemory,component),Step,V,Old,gates,old,kelvin,prior,part.Environment.At((Start+End)*.5));
            TerminalWork=Step*WeightedDacModel.Pins.Sum(pin=>V(pin)*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=WeightedDacModel.Pins.Max(pin=>Math.Abs(Reconstructed.Currents[pin]-point.TerminalCurrents[component+":"+pin]));
            double observation=0;
            foreach(var item in Reconstructed.Observations)
            {
                if(!point.Observations.TryGetValue(component+".weighted-dac."+item.Key,out var actual)||actual.Unit!=item.Value.Unit) throw new ArgumentException("Missing or differently dimensioned retained weighted DAC observation: "+item.Key);
                observation=Math.Max(observation,Math.Abs(actual.Value-item.Value.Value));
            }
            MaximumObservationResidual=observation;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual finite-gate interval reconstruction\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; interval-used command "+p.Word+" (-1 unpowered; bits 0..3 data, bit 4 enable; not instantaneous conduction)");
            for(int i=0;i<5;i++) text.AppendLine("Gate "+i+" | actual internal gate "+N(p.GateVolts[i])+" V | actual gate weight "+N(p.GateWeights[i])+" normalized weight | gate KCL "+N(p.GateResiduals[i])+" A");
            text.AppendLine("All-nine-pin work "+N(TerminalWork)+" J; resistor/bias heat "+N(p.Heat)+" W; field increment "+N(p.FieldIncrement)+" J; numerical BE field defect "+N(p.FieldDefect)+" J");
            text.AppendLine("Thermal increment "+N(p.ThermalIncrement)+" J; signed ambient export "+N(p.AmbientWork)+" J; electrical/thermal/combined closure "+N(ElectricalClosure)+" / "+N(p.ThermalResidual)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Internal gate residual work "+N(p.GateResidualWork)+" J; electrical closure + gate-residual work "+N(GateCorrectedElectricalIdentity)+" J");
            text.AppendLine("Pin reconstruction maximum "+N(MaximumPinResidual)+" A; mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("The interval is reconstructed from actual pins/states and PREVIOUS NextMemory using the same published constitutive evaluator as stamping. This is an observation/current consistency check, not independent proof of that law. VSS current uses eliminated internal gate KCL to preserve exact external nine-pin KCL during numerical trials; residual gate work explicitly measures remaining internal KCL error and is not heat. Capacitive feedthrough draws real rail/source energy; no ideal charge-injection pulse or forced output voltage exists.");
            return text.ToString();
        }
    }
    public sealed class WeightedDacHistory
    {
        public System.Collections.Generic.IReadOnlyList<WeightedDacInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Intervals.Sum(p=>p.Reconstructed.FieldIncrement);
        public double FieldDefect => Intervals.Sum(p=>p.Reconstructed.FieldDefect);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double HeatWork => Intervals.Sum(p=>p.Step*p.Reconstructed.Heat);
        public double Closure => TerminalWork-FieldIncrement-FieldDefect-ThermalIncrement-AmbientWork;
        public WeightedDacHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty weighted DAC work window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new WeightedDacInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual weighted DAC accepted work history\nAll-nine-pin work "+N(TerminalWork)+" J; field increment/BE defect "+N(FieldIncrement)+" / "+N(FieldDefect)+" J\nPhysical heat "+N(HeatWork)+" J; die increment "+N(ThermalIncrement)+" J; ambient export "+N(AmbientWork)+" J; closure "+N(Closure)+" J\nMaximum internal gate residual "+N(Intervals.Max(p=>p.MaximumGateResidual))+" A; maximum current reconstruction difference "+N(Intervals.Max(p=>p.MaximumPinResidual))+" A\nInitial gate/pin fields are declared inventory, not current/source receipts. Numerical defect and internal KCL residual work are not dissipated heat. Short-window ratios are not efficiency or guaranteed weighted DAC insertion loss.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,selection,kelvin,heat_W,terminal_J,field_increment_J,field_defect_J,thermal_increment_J,ambient_J,combined_closure_J,gate_KCL_A,gate_residual_work_J\n");
            foreach(var p in Intervals)
            {
                var r=p.Reconstructed;
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),r.Selected,N(r.Kelvin),N(r.Heat),N(p.TerminalWork),N(r.FieldIncrement),N(r.FieldDefect),N(r.ThermalIncrement),N(r.AmbientWork),N(p.CombinedClosure),N(p.MaximumGateResidual),N(r.GateResidualWork)));
            }
            return text.ToString();
        }
    }
}
