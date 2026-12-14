using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricNetworkRow
    {
        public double Start { get; }
        public double End { get; }
        public double EmfDelivered { get; }
        public double ExternalHeat { get; }
        public double ElectricalFieldIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double MethodDefect { get; }
        public double TerminalTellegen { get; }
        public double Closure => EmfDelivered-ExternalHeat-ElectricalFieldIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        internal ThermoelectricNetworkRow(PhysicalAssemblyRun run,int index)
        {
            var links=run.Document.Components.Where(p=>p.Analog?.Thermoelectric!=null).ToArray();
            if(links.Length==0||run.Document.Components.Any(p=>p.Analog!=null&&p.Analog.Thermoelectric==null)||run.Document.Components.Any(p=>p.Analog==null&&!p.Primitive.HasValue)) throw new ArgumentException("Independent thermoelectric network review supports actual thermoelectric links and explicit primitives only.");
            Start=run.Samples[index-1].Seconds;
            End=run.Samples[index].Seconds;
            double source=0,external=0,field=0,thermal=0,ambient=0,defect=0,terminal=0;
            foreach(var part in run.Document.Components)
            {
                if(part.Analog?.Thermoelectric!=null)
                {
                    var p=new ThermoelectricInterval(run,part.Id,index);
                    field+=p.Reconstructed.FieldIncrement;
                    thermal+=p.Reconstructed.ThermalIncrement;
                    ambient+=p.Reconstructed.AmbientWork;
                    defect+=p.Reconstructed.FieldDefect;
                    terminal+=p.TerminalWork;
                }
                else
                {
                    var p=new PowerStageComponentWork(run,part,index);
                    source+=p.SourceEmfWork;
                    external+=p.HeatOrAmbientExport;
                    field+=p.FieldIncrement;
                    defect+=p.MethodDefect;
                    terminal+=p.TerminalWork;
                }
            }
            EmfDelivered=source;
            ExternalHeat=external;
            ElectricalFieldIncrement=field;
            ThermalIncrement=thermal;
            AmbientWork=ambient;
            MethodDefect=defect;
            TerminalTellegen=terminal;
        }
    }
    public sealed class ThermoelectricNetworkReview
    {
        public IReadOnlyList<ThermoelectricNetworkRow> Rows { get; }
        public double Closure => Rows.Sum(p=>p.Closure);
        public ThermoelectricNetworkReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty thermoelectric network work window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ThermoelectricNetworkRow(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual complete external electrical / internal thermoelectric / two-face network energy\n");
            text.AppendLine("All finite source EMFs delivered "+N(Rows.Sum(p=>p.EmfDelivered))+" J; external resistor/source-series heat "+N(Rows.Sum(p=>p.ExternalHeat))+" J");
            text.AppendLine("Electrical field increment "+N(Rows.Sum(p=>p.ElectricalFieldIncrement))+" J; die energy increment "+N(Rows.Sum(p=>p.ThermalIncrement))+" J");
            text.AppendLine("Signed chamber export "+N(Rows.Sum(p=>p.AmbientWork))+" J; numerical field BE defect "+N(Rows.Sum(p=>p.MethodDefect))+" J");
            text.AppendLine("Network closure "+N(Closure)+" J; maximum interval closure "+N(Rows.Max(p=>Math.Abs(p.Closure)))+" J; maximum absolute Tellegen terminal-work sum "+N(Rows.Max(p=>Math.Abs(p.TerminalTellegen)))+" J");
            text.AppendLine("All actual finite supply, control, signal and reference source EMFs enter with signed work; source series resistances and external load heat are retained. Internal irreversible heat is not counted twice after die sensible-energy and ambient terms. Magnetic/terminal field increments and BE defects remain explicit. Terminal Tellegen sum is an independent graph-level current/work consistency diagnostic. Source absorption is mathematical, not real driver sink qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,source_delivered_J,external_heat_J,electrical_field_increment_J,thermal_increment_J,ambient_J,BE_defect_J,network_closure_J,terminal_tellegen_J\n");
            foreach(var p in Rows)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.EmfDelivered),N(p.ExternalHeat),N(p.ElectricalFieldIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.MethodDefect),N(p.Closure),N(p.TerminalTellegen)));
            return text.ToString();
        }
    }
}
