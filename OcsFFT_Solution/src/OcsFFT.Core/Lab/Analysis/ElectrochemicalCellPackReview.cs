using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellPackRow
    {
        public double Seconds { get; }
        public string Component { get; }
        public string PositiveNode { get; }
        public string NegativeNode { get; }
        public double TerminalVolts { get; }
        public double Fraction { get; }
        public double RemainingCoulombs { get; }
        public double ChargeMarginCoulombs { get; }
        public double DischargeMarginCoulombs { get; }
        public double ChemicalJoules { get; }
        public double ChemicalAboveLowerSupport { get; }
        public double DeliveredAmps { get; }
        public double Kelvin { get; }
        public double PolarizationJoules { get; }
        internal ElectrochemicalCellPackRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=run.Samples[endpoint];
            var receipt=new ElectrochemicalCellInterval(run,component,endpoint).Reconstructed;
            Seconds=p.Seconds;
            Component=component;
            PositiveNode=part.Node("P");
            NegativeNode=part.Node("N");
            TerminalVolts=receipt.Volts;
            Fraction=receipt.Fraction;
            RemainingCoulombs=m.V("capacityCoulombs")*Fraction;
            ChargeMarginCoulombs=m.V("capacityCoulombs")*(m.V("maximumFraction")-Fraction);
            DischargeMarginCoulombs=m.V("capacityCoulombs")*(Fraction-m.V("minimumFraction"));
            ChemicalJoules=receipt.ChemicalEnergy;
            ChemicalAboveLowerSupport=ChemicalJoules-m.ChemicalEnergy(m.V("minimumFraction"));
            DeliveredAmps=receipt.DeliveredAmps;
            Kelvin=receipt.Kelvin;
            PolarizationJoules=receipt.PolarizationEnergy;
        }
    }
    public sealed class ElectrochemicalCellPackReview
    {
        public IReadOnlyList<ElectrochemicalCellPackRow> Rows { get; }
        public int CellCount { get; }
        public double Start { get; }
        public double End { get; }
        public ElectrochemicalCellPackReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial multi-cell window required.");
            var parts=run.Document.Components.Where(p=>p.Analog?.ElectrochemicalCell!=null).ToArray();
            if(parts.Length<2||parts.Length>100) throw new ArgumentException("Bounded actual multi-cell graph required; no single-cell trace duplication.");
            CellCount=parts.Length;
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            var rows=new List<ElectrochemicalCellPackRow>();
            for(int i=first+1;i<=end;i++)
                foreach(var part in parts) rows.Add(new ElectrochemicalCellPackRow(run,part.Id,i));
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent multi-cell charge/polarization/thermal inventory\n");
            text.AppendLine("Cells "+CellCount+"; retained window ["+N(Start)+", "+N(End)+"] s");
            foreach(var group in Rows.GroupBy(p=>p.Component))
            {
                var p=group.Last();
                text.AppendLine(p.Component+" actual P="+p.PositiveNode+", N="+p.NegativeNode+"; final fraction "+N(p.Fraction)+"; terminal "+N(p.TerminalVolts)+" V; die "+N(p.Kelvin)+" K");
                text.AppendLine("  Final remaining / charge margin / discharge margin "+N(p.RemainingCoulombs)+" / "+N(p.ChargeMarginCoulombs)+" / "+N(p.DischargeMarginCoulombs)+" C");
                text.AppendLine("  Chemical / above-lower-support chemical / polarization inventory "+N(p.ChemicalJoules)+" / "+N(p.ChemicalAboveLowerSupport)+" / "+N(p.PolarizationJoules)+" J; delivered current range "+N(group.Min(r=>r.DeliveredAmps))+" .. "+N(group.Max(r=>r.DeliveredAmps))+" A");
            }
            var final=Rows.Where(p=>p.Seconds==End).ToArray();
            text.AppendLine("Final charge-fraction spread "+N(final.Max(p=>p.Fraction)-final.Min(p=>p.Fraction))+"; temperature spread "+N(final.Max(p=>p.Kelvin)-final.Min(p=>p.Kelvin))+" K");
            text.AppendLine("Final summed chemical above lower support "+N(final.Sum(p=>p.ChemicalAboveLowerSupport))+" J; this is a declared inventory difference, not extractable pack energy.");
            text.AppendLine("Node identities remain authoritative. No common current is imposed on series cells when actual bleeds or terminal capacitors draw extra current; parallel cells retain distinct bus drops and chemical states. Margin sums cannot predict weakest-cell cutoff, useful pack ampere-hours, thermal coupling, balancing success, matching, safety, BMS behavior or chemistry. This review never inserts protection or rewires topology.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string v) => "\""+v.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("seconds,component,P_node,N_node,terminal_V,fraction,remaining_C,charge_margin_C,discharge_margin_C,chemical_J,chemical_above_lower_support_J,delivered_A,die_K,polarization_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),Q(p.Component),Q(p.PositiveNode),Q(p.NegativeNode),N(p.TerminalVolts),N(p.Fraction),N(p.RemainingCoulombs),N(p.ChargeMarginCoulombs),N(p.DischargeMarginCoulombs),N(p.ChemicalJoules),N(p.ChemicalAboveLowerSupport),N(p.DeliveredAmps),N(p.Kelvin),N(p.PolarizationJoules)));
            return text.ToString();
        }
    }
}
