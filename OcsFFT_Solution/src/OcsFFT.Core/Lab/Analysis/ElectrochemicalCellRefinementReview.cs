using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellRefinementRow
    {
        public ElectrochemicalCellQuantity Quantity { get; }
        public string Unit { get; }
        public int MatchedEndpoints { get; }
        public double MaximumDifference { get; }
        public double RmsDifference { get; }
        public double MaximumDifferenceSeconds { get; }
        internal ElectrochemicalCellRefinementRow(ElectrochemicalCellQuantity quantity,string unit,int count,double maximum,double rms,double seconds)
        {
            Quantity=quantity;
            Unit=unit;
            MatchedEndpoints=count;
            MaximumDifference=maximum;
            RmsDifference=rms;
            MaximumDifferenceSeconds=seconds;
        }
    }
    public sealed class ElectrochemicalCellRefinementReview
    {
        public string Component { get; }
        public double CoarseStep { get; }
        public double FineStep { get; }
        public int UnmatchedCoarseEndpoints { get; }
        public IReadOnlyList<ElectrochemicalCellRefinementRow> Rows { get; }
        public double CoarseClosure { get; }
        public double FineClosure { get; }
        public double CoarseHeat { get; }
        public double FineHeat { get; }
        public ElectrochemicalCellRefinementReview(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component)
        {
            if(coarse==null||fine==null||!coarse.IsComplete||!fine.IsComplete) throw new ArgumentException("Two complete retained actual runs required; this review runs no solver.");
            if(fine.Document.Step>=coarse.Document.Step) throw new ArgumentException("Explicit strictly finer shared graph maximum step required.");
            string normalized(PhysicalAssemblyRun run)
            {
                var d=run.Document;
                return PhysicalAssemblyJson.Write(new Enf.OcsFFT.Core.Lab.Domain.PhysicalAssemblyDocument(d.Id,coarse.Document.Step,d.Duration,d.Nodes,d.Components));
            }
            if(normalized(coarse)!=normalized(fine)) throw new ArgumentException("Only shared maximum step may differ: exact topology, model, evidence, geometry, fields and source programs must match.");
            Component=component;
            CoarseStep=coarse.Document.Step;
            FineStep=fine.Document.Step;
            var pairs=new List<(int coarse,int fine)>();
            int cursor=0,unmatched=0;
            double tolerance=CoupledTimeGrid.Resolution(coarse.Document.Duration,coarse.Document.Duration);
            for(int index=0;index<coarse.Samples.Count;index++)
            {
                double seconds=coarse.Samples[index].Seconds;
                while(cursor+1<fine.Samples.Count&&fine.Samples[cursor+1].Seconds<=seconds+tolerance) cursor++;
                if(Math.Abs(fine.Samples[cursor].Seconds-seconds)<=tolerance) pairs.Add((index,cursor));
                else unmatched++;
            }
            if(pairs.Count<2) throw new ArgumentException("At least two exact-with-resolution shared retained endpoints required; interpolation is refused.");
            var rows=new List<ElectrochemicalCellRefinementRow>();
            foreach(var quantity in new[] {ElectrochemicalCellQuantity.TerminalVolts,ElectrochemicalCellQuantity.ChargeFraction,ElectrochemicalCellQuantity.Kelvin,ElectrochemicalCellQuantity.FastVolts,ElectrochemicalCellQuantity.SlowVolts})
            {
                var a=new ElectrochemicalCellTrace(coarse,component,quantity);
                var b=new ElectrochemicalCellTrace(fine,component,quantity);
                double max=0,square=0,at=0;
                foreach(var pair in pairs)
                {
                    double difference=Math.Abs(a.Points[pair.coarse].Value-b.Points[pair.fine].Value);
                    square+=difference*difference;
                    if(difference>max) {max=difference;at=a.Points[pair.coarse].Seconds;}
                }
                rows.Add(new ElectrochemicalCellRefinementRow(quantity,a.Unit,pairs.Count,max,Math.Sqrt(square/pairs.Count),at));
            }
            var coarseWork=new ElectrochemicalCellHistory(coarse,component);
            var fineWork=new ElectrochemicalCellHistory(fine,component);
            CoarseClosure=coarseWork.Closure;
            FineClosure=fineWork.Closure;
            CoarseHeat=coarseWork.Intervals.Sum(p=>p.Step*p.Reconstructed.Heat);
            FineHeat=fineWork.Intervals.Sum(p=>p.Step*p.Reconstructed.Heat);
            UnmatchedCoarseEndpoints=unmatched;
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" retained-only shared-time refinement comparison\n");
            text.AppendLine("Coarse/fine requested step caps "+N(CoarseStep)+" / "+N(FineStep)+" s; unmatched coarse endpoints "+UnmatchedCoarseEndpoints);
            foreach(var row in Rows)
                text.AppendLine(row.Quantity+" ["+row.Unit+"] | shared endpoints "+row.MatchedEndpoints+" | max absolute difference "+N(row.MaximumDifference)+" at "+N(row.MaximumDifferenceSeconds)+" s | endpoint RMS "+N(row.RmsDifference));
            text.AppendLine("Coarse/fine IC work closure "+N(CoarseClosure)+" / "+N(FineClosure)+" J; physical heat "+N(CoarseHeat)+" / "+N(FineHeat)+" J");
            text.AppendLine("No solver is run here. A smaller document cap may not refine every interval if the constitutive cap already dominates. Exact inventory comparison excludes only the shared step. Nonmatching hybrid event grids are explicitly omitted, not interpolated or counted as converged. Two trajectories do not establish asymptotic order, correctness, continuous-time accuracy or manufacturer agreement.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,matched_endpoints,max_absolute_difference,endpoint_rms_difference,max_difference_s\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",row.Quantity,row.Unit,row.MatchedEndpoints,N(row.MaximumDifference),N(row.RmsDifference),N(row.MaximumDifferenceSeconds)));
            return text.ToString();
        }
    }
}
