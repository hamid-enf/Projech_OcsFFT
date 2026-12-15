using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceCumulativeRow
    {
        public double Seconds { get; }
        public double TerminalWork { get; }
        public double FieldChange { get; }
        public double SensibleChange { get; }
        public double AmbientExport { get; }
        public double MethodDefect { get; }
        public double LeadHeat { get; }
        public double JunctionHeat { get; }
        public double InsulationHeat { get; }
        public double ChargeTransfer { get; }
        public double Closure => TerminalWork-FieldChange-SensibleChange-AmbientExport-MethodDefect;
        internal ShuntReferenceCumulativeRow(double seconds,double work,double field,double sensible,double ambient,double defect,double lead,double junction,double insulation,double charge)
        {
            Seconds=seconds;
            TerminalWork=work;
            FieldChange=field;
            SensibleChange=sensible;
            AmbientExport=ambient;
            MethodDefect=defect;
            LeadHeat=lead;
            JunctionHeat=junction;
            InsulationHeat=insulation;
            ChargeTransfer=charge;
        }
    }
    public sealed class ShuntReferenceCumulativeReview
    {
        public IReadOnlyList<ShuntReferenceCumulativeRow> Rows { get; }
        public ShuntReferenceCumulativeReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained cumulative window required.");
            var rows=new List<ShuntReferenceCumulativeRow>();
            double work=0,field=0,sensible=0,ambient=0,defect=0,lead=0,junction=0,insulation=0,charge=0;
            rows.Add(new ShuntReferenceCumulativeRow(run.Samples[first].Seconds,0,0,0,0,0,0,0,0,0));
            for(int i=first+1;i<=end;i++)
            {
                var interval=new ShuntReferenceInterval(run,component,i);
                var p=interval.Reconstructed;
                work+=interval.TerminalWork;
                field+=p.FieldIncrement;
                sensible+=p.ThermalIncrement;
                ambient+=p.AmbientWork;
                defect+=p.FieldDefect;
                lead+=p.Step*p.LeadHeat;
                junction+=p.Step*p.JunctionHeat;
                insulation+=p.Step*p.InsulationHeat;
                charge+=p.Step*p.ChargeAmps;
                rows.Add(new ShuntReferenceCumulativeRow(run.Samples[i].Seconds,work,field,sensible,ambient,defect,lead,junction,insulation,charge));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Rows[Rows.Count-1];
            var text=new StringBuilder("Actual reference cumulative interval accounting\n");
            text.AppendLine("Signed terminal work "+N(p.TerminalWork)+" J; field / sensible change "+N(p.FieldChange)+" / "+N(p.SensibleChange)+" J");
            text.AppendLine("Signed chamber export / field numerical defect "+N(p.AmbientExport)+" / "+N(p.MethodDefect)+" J");
            text.AppendLine("Internal lead / junction / insulation heat "+N(p.LeadHeat)+" / "+N(p.JunctionHeat)+" / "+N(p.InsulationHeat)+" J (already enters sensible+ambient accounting)");
            text.AppendLine("Integrated depletion current "+N(p.ChargeTransfer)+" C; final closure "+N(p.Closure)+" J; worst cumulative absolute closure "+N(Rows.Max(r=>Math.Abs(r.Closure)))+" J");
            text.AppendLine("Every cumulative trace starts from the explicitly selected retained boundary. Signed export/work may change direction; cumulative defects are not dissipated thermal energy. A small final residual can hide large intermediate cancellation; the full CSV preserves that history. No solver, decimation or monotonicity forcing is used.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,cumulative_terminal_J,field_change_J,sensible_change_J,cumulative_ambient_J,cumulative_field_BE_J,cumulative_lead_heat_J,cumulative_junction_heat_J,cumulative_insulation_heat_J,net_junction_charge_C,cumulative_closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.TerminalWork),N(p.FieldChange),N(p.SensibleChange),N(p.AmbientExport),N(p.MethodDefect),N(p.LeadHeat),N(p.JunctionHeat),N(p.InsulationHeat),N(p.ChargeTransfer),N(p.Closure)));
            return text.ToString();
        }
    }
}
