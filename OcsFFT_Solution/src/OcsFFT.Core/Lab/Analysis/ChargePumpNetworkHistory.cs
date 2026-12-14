using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpNetworkHistoryRow
    {
        public string Component { get; }
        public double LocalSupplyMinimum { get; }
        public double LocalSupplyMaximum { get; }
        public double OutputAbsoluteMinimum { get; }
        public double OutputAbsoluteMaximum { get; }
        public double OutputLocalMinimum { get; }
        public double OutputLocalMaximum { get; }
        public double ReturnMinimum { get; }
        public double ReturnMaximum { get; }
        public double RelativePinWork { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double PinStorageIncrement { get; }
        public double PinMethodDefect { get; }
        public double Closure { get; }
        public double MaximumKelvin { get; }
        internal PumpNetworkHistoryRow(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            Component=part.Id;
            var selected=run.Samples.Skip(first+1).Take(last-first).ToArray();
            double V(PhysicalAssemblySnapshot point,string pin) => point.NodeVolts[part.Node(pin)];
            LocalSupplyMinimum=selected.Min(p=>V(p,"VDD")-V(p,"VSS"));
            LocalSupplyMaximum=selected.Max(p=>V(p,"VDD")-V(p,"VSS"));
            OutputAbsoluteMinimum=selected.Min(p=>V(p,"OUT"));
            OutputAbsoluteMaximum=selected.Max(p=>V(p,"OUT"));
            OutputLocalMinimum=selected.Min(p=>V(p,"OUT")-V(p,"VSS"));
            OutputLocalMaximum=selected.Max(p=>V(p,"OUT")-V(p,"VSS"));
            ReturnMinimum=selected.Min(p=>V(p,"VSS"));
            ReturnMaximum=selected.Max(p=>V(p,"VSS"));
            MaximumKelvin=selected.Max(p=>p.State(run.Layout,part,ChargePumpModel.Temperature));
            var history=new ChargePumpHistory(run,part.Id,first,last);
            RelativePinWork=history.TerminalWork;
            ThermalIncrement=history.ThermalIncrement;
            AmbientWork=history.AmbientWork;
            PinStorageIncrement=history.PinFieldIncrement;
            PinMethodDefect=history.PinMethodDefect;
            Closure=history.Closure;
        }
    }
    public sealed class ChargePumpNetworkHistory
    {
        public IReadOnlyList<PumpNetworkHistoryRow> Pumps { get; }
        public MotorDriveLedger WholeNetwork { get; }
        public double Start { get; }
        public double End { get; }
        public ChargePumpNetworkHistory(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty shared pump-network trajectory window required.");
            var pumps=run.Document.Components.Where(p=>p.Analog?.ChargePump!=null).ToArray();
            if(pumps.Length==0) throw new ArgumentException("Actual independent autonomous pump network required.");
            var rows=pumps.Select(p=>new PumpNetworkHistoryRow(run,p,first,end)).ToArray();
            Pumps=Array.AsReadOnly(rows);
            WholeNetwork=new MotorDriveLedger(run,first,end);
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual shared-energy autonomous pump network trajectory\n");
            text.AppendLine("Actual window ["+N(Start)+", "+N(End)+"] s; independent pumps "+Pumps.Count);
            foreach(var p in Pumps)
            {
                text.AppendLine(p.Component+" | actual LOCAL supply "+N(p.LocalSupplyMinimum)+" .. "+N(p.LocalSupplyMaximum)+" V | absolute OUT "+N(p.OutputAbsoluteMinimum)+" .. "+N(p.OutputAbsoluteMaximum)+" V");
                text.AppendLine("LOCAL OUT "+N(p.OutputLocalMinimum)+" .. "+N(p.OutputLocalMaximum)+" V | actual local-return absolute voltage "+N(p.ReturnMinimum)+" .. "+N(p.ReturnMaximum)+" V | peak junction "+N(p.MaximumKelvin)+" K");
                text.AppendLine("Total all-pin input work "+N(p.RelativePinWork)+" J | pin storage/BE defect "+N(p.PinStorageIncrement)+" / "+N(p.PinMethodDefect)+" J | junction/ambient "+N(p.ThermalIncrement)+" / "+N(p.AmbientWork)+" J | closure "+N(p.Closure)+" J");
            }
            text.AppendLine("Each local return remains its actual node. Absolute output and output relative to local VSS are different for floating-return ladders. No downstream nominal multiplication or guessed isolation is inserted. Interstage current/voltage changes follow the shared nonlinear solve, with external ESR/field and all local thermal states. Per-stage all-pin work is not summed as independent source energy; global sources/field/ambient/method-defect accounting below avoids double-counting shared interstage transfers.");
            text.AppendLine(WholeNetwork.Describe());
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pump,local_supply_min_V,local_supply_max_V,absolute_out_min_V,absolute_out_max_V,local_out_min_V,local_out_max_V,return_min_V,return_max_V,max_kelvin,total_all_pin_input_J,pin_field_increment_J,pin_defect_J,thermal_increment_J,ambient_J,closure_J\n");
            foreach(var p in Pumps)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),N(p.LocalSupplyMinimum),N(p.LocalSupplyMaximum),N(p.OutputAbsoluteMinimum),N(p.OutputAbsoluteMaximum),N(p.OutputLocalMinimum),N(p.OutputLocalMaximum),N(p.ReturnMinimum),N(p.ReturnMaximum),N(p.MaximumKelvin),N(p.RelativePinWork),N(p.PinStorageIncrement),N(p.PinMethodDefect),N(p.ThermalIncrement),N(p.AmbientWork),N(p.Closure)));
            return text.ToString();
        }
    }
}
