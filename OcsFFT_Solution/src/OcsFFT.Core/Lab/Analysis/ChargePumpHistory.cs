using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ChargePumpHistory
    {
        public IReadOnlyList<ChargePumpInterval> Points { get; }
        public double TerminalWork { get; }
        public double PinFieldIncrement { get; }
        public double PinMethodDefect { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double HeatWork { get; }
        public double MaximumCurrentResidual { get; }
        public double MaximumElectricalClosure { get; }
        public double MaximumThermalClosure { get; }
        public double MaximumCombinedClosure { get; }
        public double MaximumObservationResidual { get; }
        public double Closure => TerminalWork-PinFieldIncrement-PinMethodDefect-ThermalIncrement-AmbientWork;
        public ChargePumpHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty retained pump work window required.");
            var rows=Enumerable.Range(first+1,end-first).Select(index=>new ChargePumpInterval(run,component,index)).ToArray();
            Points=Array.AsReadOnly(rows);
            TerminalWork=rows.Sum(p=>p.TerminalWork);
            PinFieldIncrement=rows.Sum(p=>p.PinEnergyIncrement);
            PinMethodDefect=rows.Sum(p=>p.PinMethodDefect);
            ThermalIncrement=rows.Sum(p=>p.ThermalIncrement);
            AmbientWork=rows.Sum(p=>p.AmbientWork);
            HeatWork=rows.Sum(p=>p.Step*p.Heat);
            MaximumCurrentResidual=rows.Max(p=>p.MaximumPinResidual);
            MaximumElectricalClosure=rows.Max(p=>Math.Abs(p.ElectricalClosure));
            MaximumThermalClosure=rows.Max(p=>Math.Abs(p.ThermalClosure));
            MaximumCombinedClosure=rows.Max(p=>Math.Abs(p.CombinedClosure));
            MaximumObservationResidual=rows.Max(p=>p.MaximumObservationResidual);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent reconstructed actual pump IC work history\n");
            text.AppendLine("Retained actual window ["+N(Points[0].Start)+", "+N(Points.Last().End)+"] s / "+Points.Count+" intervals");
            text.AppendLine("Terminal input work "+N(TerminalWork)+" J; internal pin field increment "+N(PinFieldIncrement)+" J; pin storage BE defect "+N(PinMethodDefect)+" J");
            text.AppendLine("Physical internal heat "+N(HeatWork)+" J; junction increment "+N(ThermalIncrement)+" J; signed ambient export "+N(AmbientWork)+" J; total closure "+N(Closure)+" J");
            text.AppendLine("Maximum interval electrical/thermal/combined closure "+N(MaximumElectricalClosure)+" / "+N(MaximumThermalClosure)+" / "+N(MaximumCombinedClosure)+" J");
            text.AppendLine("Maximum independent pin-current residual "+N(MaximumCurrentResidual)+" A; mixed-unit observation residual "+N(MaximumObservationResidual));
            foreach(var phase in Enum.GetValues<ChargePumpPhase>())
            {
                var selected=Points.Where(p=>p.Phase==phase).ToArray();
                text.AppendLine(phase+" | "+selected.Length+" intervals | "+N(selected.Sum(p=>p.Step))+" s | device heat "+N(selected.Sum(p=>p.Step*p.Heat))+" J");
            }
            text.AppendLine("Only accepted actual intervals contribute. Initial field/junction assumptions are not power receipts. Signed ambient work may be inward when ambient is warmer; it is not clamped into a positive 'loss'. Device terminal work includes all six pins; selected output load work is external. No finite-window input/output ratio is certified efficiency; field and thermal changes remain explicit.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,phase,kelvin,ambient_K,terminal_J,pin_field_increment_J,pin_defect_J,heat_W,thermal_increment_J,ambient_J,electrical_closure_J,thermal_closure_J,combined_closure_J,max_current_residual_A,max_observation_residual_mixed\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.Phase.ToString(),N(p.Kelvin),N(p.Ambient),N(p.TerminalWork),N(p.PinEnergyIncrement),N(p.PinMethodDefect),N(p.Heat),N(p.ThermalIncrement),N(p.AmbientWork),N(p.ElectricalClosure),N(p.ThermalClosure),N(p.CombinedClosure),N(p.MaximumPinResidual),N(p.MaximumObservationResidual)));
            return text.ToString();
        }
    }
}
