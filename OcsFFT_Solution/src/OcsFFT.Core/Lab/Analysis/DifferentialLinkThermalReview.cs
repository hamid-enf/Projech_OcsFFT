using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkThermalRow
    {
        public double Start { get; }
        public double End { get; }
        public double PreviousKelvin { get; }
        public double Kelvin { get; }
        public double AmbientKelvin { get; }
        public double HeatWork { get; }
        public double JunctionIncrement { get; }
        public double AmbientExport { get; }
        public double EntropyIncrement { get; }
        public double AmbientEntropyExport { get; }
        public double HeatEntropyInput { get; }
        public double AmbientConductionEntropy { get; }
        public double ThermalMethodEntropy { get; }
        public double EntropyClosure => EntropyIncrement+AmbientEntropyExport-HeatEntropyInput-AmbientConductionEntropy-ThermalMethodEntropy;
        internal DifferentialLinkThermalRow(PhysicalAssemblyRun run,string component,int index)
        {
            var interval=new DifferentialLinkInterval(run,component,index);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog.DifferentialLink;
            Start=interval.Start;
            End=interval.End;
            Kelvin=interval.Kelvin;
            PreviousKelvin=run.Samples[index-1].State(run.Layout,part,DifferentialLinkModel.Temperature);
            AmbientKelvin=interval.Ambient;
            HeatWork=interval.Step*interval.Heat;
            JunctionIncrement=interval.ThermalIncrement;
            AmbientExport=interval.AmbientWork;
            EntropyIncrement=model.V("thermalCapacity")*Math.Log(Kelvin/PreviousKelvin);
            AmbientEntropyExport=AmbientExport/AmbientKelvin;
            HeatEntropyInput=HeatWork/Kelvin;
            AmbientConductionEntropy=AmbientExport*(1/AmbientKelvin-1/Kelvin);
            ThermalMethodEntropy=EntropyIncrement-JunctionIncrement/Kelvin;
        }
    }
    public sealed class DifferentialLinkThermalReview
    {
        public IReadOnlyList<DifferentialLinkThermalRow> Rows { get; }
        public double HeatWork => Rows.Sum(p=>p.HeatWork);
        public double JunctionIncrement => Rows.Sum(p=>p.JunctionIncrement);
        public double AmbientExport => Rows.Sum(p=>p.AmbientExport);
        public double EnergyClosure => HeatWork-JunctionIncrement-AmbientExport;
        public double EntropyIncrement => Rows.Sum(p=>p.EntropyIncrement);
        public double AmbientEntropyExport => Rows.Sum(p=>p.AmbientEntropyExport);
        public double HeatEntropyInput => Rows.Sum(p=>p.HeatEntropyInput);
        public double AmbientConductionEntropy => Rows.Sum(p=>p.AmbientConductionEntropy);
        public double ThermalMethodEntropy => Rows.Sum(p=>p.ThermalMethodEntropy);
        public double EntropyClosure => EntropyIncrement+AmbientEntropyExport-HeatEntropyInput-AmbientConductionEntropy-ThermalMethodEntropy;
        public DifferentialLinkThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty junction/ambient window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new DifferentialLinkThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual lumped differential-link junction / prescribed ambient thermal review\n");
            text.AppendLine("Internal irreversible electrical heat "+N(HeatWork)+" J; junction sensible-energy increment "+N(JunctionIncrement)+" J; signed ambient export "+N(AmbientExport)+" J; energy closure "+N(EnergyClosure)+" J");
            text.AppendLine("Junction entropy increment Cth*ln(Tnew/Told) "+N(EntropyIncrement)+" J/K; ambient entropy export "+N(AmbientEntropyExport)+" J/K");
            text.AppendLine("Heat-at-junction entropy input "+N(HeatEntropyInput)+" J/K; ambient-path conduction production "+N(AmbientConductionEntropy)+" J/K; thermal BE entropy remainder "+N(ThermalMethodEntropy)+" J/K; entropy identity closure "+N(EntropyClosure)+" J/K");
            text.AppendLine("Retained junction extrema "+N(Rows.Min(p=>Math.Min(p.PreviousKelvin,p.Kelvin)))+" / "+N(Rows.Max(p=>Math.Max(p.PreviousKelvin,p.Kelvin)))+" K; minimum ambient-path production "+N(Rows.Min(p=>p.AmbientConductionEntropy))+" J/K");
            text.AppendLine("Ambient temperature is prescribed, not a finite thermal body; its signed exchange remains explicit. Constant positive lumped Cth permits the logarithmic entropy inventory. The BE entropy remainder is numerical quadrature, not additional physical heat. This lumped identity does not resolve die hotspots, substrate transport, package thermal impedance, aging or damage. Shutdown/restart are sampled gates only; no manufacturer thermal safety is established.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,old_K,new_K,ambient_K,heat_J,junction_increment_J,ambient_export_J,junction_entropy_J_per_K,ambient_entropy_J_per_K,heat_entropy_J_per_K,conduction_entropy_J_per_K,method_entropy_J_per_K,entropy_closure_J_per_K\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",N(row.Start),N(row.End),N(row.PreviousKelvin),N(row.Kelvin),N(row.AmbientKelvin),N(row.HeatWork),N(row.JunctionIncrement),N(row.AmbientExport),N(row.EntropyIncrement),N(row.AmbientEntropyExport),N(row.HeatEntropyInput),N(row.AmbientConductionEntropy),N(row.ThermalMethodEntropy),N(row.EntropyClosure)));
            return text.ToString();
        }
    }
}
