using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldOccupancyRow
    {
        public int Selection { get; }
        public int Intervals { get; }
        public double Seconds { get; }
        public double HeatJoules { get; }
        public double TerminalJoules { get; }
        public double MaximumGateKcl { get; }
        public double MeanHeat => Seconds>0?HeatJoules/Seconds:0;
        internal TrackHoldOccupancyRow(int selection,IReadOnlyList<TrackHoldInterval> intervals)
        {
            Selection=selection;
            Intervals=intervals.Count;
            Seconds=intervals.Sum(p=>p.Step);
            HeatJoules=intervals.Sum(p=>p.Step*p.Reconstructed.Heat);
            TerminalJoules=intervals.Sum(p=>p.TerminalWork);
            MaximumGateKcl=intervals.Count>0?intervals.Max(p=>Math.Max(Math.Abs(p.Reconstructed.GateResidual),Math.Abs(p.Reconstructed.AbsorptionResidual))):0;
        }
    }
    public sealed class TrackHoldOccupancyReview
    {
        public IReadOnlyList<TrackHoldOccupancyRow> Commands { get; }
        public double WindowSeconds { get; }
        public TrackHoldOccupancyReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            var history=new TrackHoldHistory(run,component,first,last);
            var rows=new List<TrackHoldOccupancyRow>();
            foreach(int selection in new[] {-1,0,1}) rows.Add(new TrackHoldOccupancyRow(selection,history.Intervals.Where(p=>p.Reconstructed.Command==selection).ToArray()));
            Commands=rows.AsReadOnly();
            WindowSeconds=history.Intervals.Sum(p=>p.Step);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual interval-used track/hold command occupancy / signed work\n");
            text.AppendLine("Retained window duration "+N(WindowSeconds)+" s");
            foreach(var row in Commands) text.AppendLine("Command "+row.Selection+" | intervals "+row.Intervals+" | duration "+N(row.Seconds)+" s | fraction "+N(row.Seconds/WindowSeconds)+" | physical heat "+N(row.HeatJoules)+" J | total six-pin work "+N(row.TerminalJoules)+" J | right-endpoint mean heat "+N(row.MeanHeat)+" W | max gate/dielectric KCL "+N(row.MaximumGateKcl)+" A");
            text.AppendLine("Occupancy uses the command from PREVIOUS NextMemory that actually stamped each interval, not the newly committed endpoint selection. Empty classes report zero sums and zero mean with zero duration, not an observed operating point. Heat and signed terminal work need not match within one command class because gate/pin fields and thermal inventories cross class boundaries. These are command duties, not physical sample-path conduction duty or switching probabilities; actual gate discharge is reviewed separately.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("interval_selection,intervals,duration_s,fraction,heat_J,six_pin_work_J,mean_heat_W,max_gate_KCL_A\n");
            foreach(var row in Commands) text.AppendLine(string.Join(",",row.Selection,row.Intervals,N(row.Seconds),N(row.Seconds/WindowSeconds),N(row.HeatJoules),N(row.TerminalJoules),row.Seconds>0?N(row.MeanHeat):"",N(row.MaximumGateKcl)));
            return text.ToString();
        }
    }
}
