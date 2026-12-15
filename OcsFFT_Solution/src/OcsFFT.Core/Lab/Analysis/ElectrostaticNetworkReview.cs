using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticNetworkRow
    {
        public double Start { get; }
        public double End { get; }
        public double ElectricalSource { get; }
        public double ExternalHeat { get; }
        public double FieldIncrement { get; }
        public double MechanicalIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double LoadWork { get; }
        public double DampingExport { get; }
        public double MethodDefect { get; }
        public double TerminalTellegen { get; }
        public double Closure => ElectricalSource-ExternalHeat-FieldIncrement-MechanicalIncrement-ThermalIncrement-AmbientWork-LoadWork-DampingExport-MethodDefect;
        internal ElectrostaticNetworkRow(PhysicalAssemblyRun run,int endpoint)
        {
            if(!run.Document.Components.Any(p=>p.Analog?.Electrostatic!=null)||run.Document.Components.Any(p=>p.Analog!=null&&p.Analog.Electrostatic==null)||run.Document.Components.Any(p=>p.Analog==null&&!p.Primitive.HasValue)) throw new ArgumentException("Independent electrostatic transducers and actual electrical primitives only in this complete network review.");
            Start=run.Samples[endpoint-1].Seconds;
            End=run.Samples[endpoint].Seconds;
            double source=0,heat=0,field=0,mechanical=0,thermal=0,ambient=0,load=0,damping=0,defect=0,terminal=0;
            foreach(var part in run.Document.Components)
            {
                if(part.Analog?.Electrostatic!=null)
                {
                    var interval=new ElectrostaticInterval(run,part.Id,endpoint);
                    var p=interval.Reconstructed;
                    field+=p.FieldIncrement;
                    mechanical+=p.KineticIncrement+p.PotentialIncrement;
                    thermal+=p.ThermalIncrement;
                    ambient+=p.AmbientWork;
                    load+=p.LoadWork;
                    damping+=p.DampingExport;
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
            FieldIncrement=field;
            MechanicalIncrement=mechanical;
            ThermalIncrement=thermal;
            AmbientWork=ambient;
            LoadWork=load;
            DampingExport=damping;
            MethodDefect=defect;
            TerminalTellegen=terminal;
        }
    }
    public sealed class ElectrostaticNetworkReview
    {
        public IReadOnlyList<ElectrostaticNetworkRow> Rows { get; }
        public double Closure => Rows.Sum(p=>p.Closure);
        public ElectrostaticNetworkReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained nonempty complete electrostatic network window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrostaticNetworkRow(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite-driver/load/electrostatic complete-network energy\n");
            text.AppendLine("All finite electrical EMFs delivered / external resistive heat "+N(Rows.Sum(p=>p.ElectricalSource))+" / "+N(Rows.Sum(p=>p.ExternalHeat))+" J");
            text.AppendLine("Field / mechanical / sensible increments "+N(Rows.Sum(p=>p.FieldIncrement))+" / "+N(Rows.Sum(p=>p.MechanicalIncrement))+" / "+N(Rows.Sum(p=>p.ThermalIncrement))+" J");
            text.AppendLine("Chamber / signed prescribed mechanical load / external damping export "+N(Rows.Sum(p=>p.AmbientWork))+" / "+N(Rows.Sum(p=>p.LoadWork))+" / "+N(Rows.Sum(p=>p.DampingExport))+" J");
            text.AppendLine("Numerical defects "+N(Rows.Sum(p=>p.MethodDefect))+" J; closure "+N(Closure)+" J; maximum all-terminal Tellegen sum "+N(Rows.Max(p=>Math.Abs(p.TerminalTellegen)))+" J");
            text.AppendLine("Electrical sensing load and driver act on the actual shared node, not a replayed electrostatic voltage. Negative prescribed-load work supplies mechanical energy; external damping exports energy but is not a resolved sound field. Internal heat is not subtracted twice after sensible/chamber terms. Source sink capability, acoustic pressure, microscopic electrode/suspension physics, continuous-time accuracy and manufacturer calibration remain unqualified.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,electrical_source_J,external_heat_J,field_increment_J,mechanical_increment_J,sensible_increment_J,ambient_J,signed_load_J,external_damping_J,method_defect_J,closure_J,terminal_tellegen_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.ElectricalSource),N(p.ExternalHeat),N(p.FieldIncrement),N(p.MechanicalIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.LoadWork),N(p.DampingExport),N(p.MethodDefect),N(p.Closure),N(p.TerminalTellegen)));
            return text.ToString();
        }
    }
}
