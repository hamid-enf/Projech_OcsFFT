using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellNetworkRow
    {
        public double Start { get; }
        public double End { get; }
        public double ElectricalSource { get; }
        public double ExternalHeat { get; }
        public double ChemicalIncrement { get; }
        public double FieldIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientExport { get; }
        public double MethodDefect { get; }
        public double TerminalTellegen { get; }
        public double Closure => ElectricalSource-ExternalHeat-ChemicalIncrement-FieldIncrement-ThermalIncrement-AmbientExport-MethodDefect;
        internal ElectrochemicalCellNetworkRow(PhysicalAssemblyRun run,int endpoint)
        {
            if(!run.Document.Components.Any(p=>p.Analog?.ElectrochemicalCell!=null)||run.Document.Components.Any(p=>p.Analog!=null&&p.Analog.ElectrochemicalCell==null)||run.Document.Components.Any(p=>p.Analog==null&&!p.Primitive.HasValue)) throw new ArgumentException("Complete cell network review supports independent cells plus explicit primitives only.");
            Start=run.Samples[endpoint-1].Seconds;
            End=run.Samples[endpoint].Seconds;
            double source=0,heat=0,chemical=0,field=0,thermal=0,ambient=0,defect=0,terminal=0;
            foreach(var part in run.Document.Components)
            {
                if(part.Analog?.ElectrochemicalCell!=null)
                {
                    var interval=new ElectrochemicalCellInterval(run,part.Id,endpoint);
                    var p=interval.Reconstructed;
                    chemical+=p.ChemicalIncrement;
                    field+=p.PolarizationIncrement+p.PinIncrement;
                    thermal+=p.ThermalIncrement;
                    ambient+=p.AmbientWork;
                    defect+=p.MethodDefect;
                    terminal+=interval.TerminalWork;
                }
                else
                {
                    var p=new PowerStageComponentWork(run,part,endpoint);
                    source+=p.SourceEmfWork;
                    heat+=p.HeatOrAmbientExport;
                    field+=p.FieldIncrement;
                    defect+=p.MethodDefect;
                    terminal+=p.TerminalWork;
                }
            }
            ElectricalSource=source;
            ExternalHeat=heat;
            ChemicalIncrement=chemical;
            FieldIncrement=field;
            ThermalIncrement=thermal;
            AmbientExport=ambient;
            MethodDefect=defect;
            TerminalTellegen=terminal;
        }
    }
    public sealed class ElectrochemicalCellNetworkReview
    {
        public IReadOnlyList<ElectrochemicalCellNetworkRow> Rows { get; }
        public double Closure => Rows.Sum(p=>p.Closure);
        public ElectrochemicalCellNetworkReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty complete cell-network window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrochemicalCellNetworkRow(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual cell / finite charger / load complete-network work\n");
            text.AppendLine("External EMF work / external resistor and source-series heat "+N(Rows.Sum(p=>p.ElectricalSource))+" / "+N(Rows.Sum(p=>p.ExternalHeat))+" J");
            text.AppendLine("Chemical / polarization+electrical / sensible increments "+N(Rows.Sum(p=>p.ChemicalIncrement))+" / "+N(Rows.Sum(p=>p.FieldIncrement))+" / "+N(Rows.Sum(p=>p.ThermalIncrement))+" J");
            text.AppendLine("Signed chamber export / numerical defects "+N(Rows.Sum(p=>p.AmbientExport))+" / "+N(Rows.Sum(p=>p.MethodDefect))+" J");
            text.AppendLine("Closure "+N(Closure)+" J; maximum all-terminal Tellegen sum "+N(Rows.Max(p=>Math.Abs(p.TerminalTellegen)))+" J");
            text.AppendLine("Chemical initial inventory supplies actual external load heat without being relabeled as ideal source EMF work. Every actual finite charger/load-branch EMF has signed work. Physical internal losses already enter sensible/chamber accounting and are not subtracted twice. Source absorption is mathematical, not real charger sink qualification. This identity cannot certify cycle efficiency, BMS protection, chemistry, aging, thermal safety or numerical convergence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,electrical_source_J,external_heat_J,chemical_increment_J,field_increment_J,sensible_increment_J,ambient_export_J,method_defect_J,closure_J,terminal_tellegen_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.ElectricalSource),N(p.ExternalHeat),N(p.ChemicalIncrement),N(p.FieldIncrement),N(p.ThermalIncrement),N(p.AmbientExport),N(p.MethodDefect),N(p.Closure),N(p.TerminalTellegen)));
            return text.ToString();
        }
    }
}
