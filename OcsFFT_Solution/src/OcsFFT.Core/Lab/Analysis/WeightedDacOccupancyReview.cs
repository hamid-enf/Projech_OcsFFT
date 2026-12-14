using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacOccupancyRow
    {
        public int Selection { get; }
        public int Intervals { get; }
        public double Seconds { get; }
        public double HeatJoules { get; }
        public double TerminalJoules { get; }
        public double MaximumGateKcl { get; }
        public double MeanHeat => Seconds>0?HeatJoules/Seconds:0;
        internal WeightedDacOccupancyRow(int selection,IReadOnlyList<WeightedDacInterval> intervals)
        {
            Selection=selection;
            Intervals=intervals.Count;
            Seconds=intervals.Sum(p=>p.Step);
            HeatJoules=intervals.Sum(p=>p.Step*p.Reconstructed.Heat);
            TerminalJoules=intervals.Sum(p=>p.TerminalWork);
            MaximumGateKcl=intervals.Count>0?intervals.Max(p=>p.MaximumGateResidual):0;
        }
    }
    public sealed class WeightedDacOccupancyReview
    {
        public IReadOnlyList<WeightedDacOccupancyRow> Commands { get; }
        public double WindowSeconds { get; }
        public WeightedDacOccupancyReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            var history=new WeightedDacHistory(run,component,first,last);
            var rows=new List<WeightedDacOccupancyRow>();
            foreach(int selection in history.Intervals.Select(p=>p.Reconstructed.Word).Distinct().OrderBy(p=>p)) rows.Add(new WeightedDacOccupancyRow(selection,history.Intervals.Where(p=>p.Reconstructed.Word==selection).ToArray()));
            Commands=rows.AsReadOnly();
            WindowSeconds=history.Intervals.Sum(p=>p.Step);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual interval-used weighted DAC command occupancy / signed work\n");
            text.AppendLine("Retained window duration "+N(WindowSeconds)+" s");
            foreach(var row in Commands) text.AppendLine("Command "+row.Selection+" | intervals "+row.Intervals+" | duration "+N(row.Seconds)+" s | fraction "+N(row.Seconds/WindowSeconds)+" | physical heat "+N(row.HeatJoules)+" J | total nine-pin work "+N(row.TerminalJoules)+" J | right-endpoint mean heat "+N(row.MeanHeat)+" W | max gate KCL "+N(row.MaximumGateKcl)+" A");
            text.AppendLine("Occupancy uses the command from PREVIOUS NextMemory that actually stamped each interval, not the newly committed endpoint selection. Empty classes report zero sums and zero mean with zero duration, not an observed operating point. Heat and signed terminal work need not match within one command class because gate/pin fields and thermal inventories cross class boundaries. These are command duties, not physical bit/enable gate conduction duties or switching probabilities; residual overlap is reviewed separately.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("interval_selection,intervals,duration_s,fraction,heat_J,nine_pin_work_J,mean_heat_W,max_gate_KCL_A\n");
            foreach(var row in Commands) text.AppendLine(string.Join(",",row.Selection,row.Intervals,N(row.Seconds),N(row.Seconds/WindowSeconds),N(row.HeatJoules),N(row.TerminalJoules),row.Seconds>0?N(row.MeanHeat):"",N(row.MaximumGateKcl)));
            return text.ToString();
        }
    }
}
