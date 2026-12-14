using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorRefinementWitness
    {
        public BrushMotorQuantity Quantity { get; }
        public string Unit { get; }
        public double Start { get; }
        public double End { get; }
        public double MaximumDifference { get; }
        public double RmsDifference { get; }
        public double FinalDifference { get; }
        public double IntegralDifference { get; }
        internal MotorRefinementWitness(BrushMotorTrace coarse,BrushMotorTrace fine)
        {
            Quantity=coarse.Quantity;
            Unit=coarse.Unit;
            Start=Math.Max(coarse.Points[0].Seconds,fine.Points[0].Seconds);
            End=Math.Min(coarse.Points.Last().Seconds,fine.Points.Last().Seconds);
            if(End<=Start) throw new ArgumentException("No common actual trace coverage for refinement comparison.");
            var times=coarse.Points.Select(p=>p.Seconds).Concat(fine.Points.Select(p=>p.Seconds))
                .Where(t=>t>=Start&&t<=End).Append(Start).Append(End).Distinct().OrderBy(t=>t).ToArray();
            double Held(BrushMotorTrace trace,double time)
            {
                int low=0,high=trace.Points.Count-1;
                while(low<high)
                {
                    int middle=low+(high-low)/2;
                    if(trace.Points[middle].Seconds<time) low=middle+1;
                    else high=middle;
                }
                return trace.Points[low].Value;
            }
            double maximum=0,square=0,integral=0,final=0;
            for(int index=0;index<times.Length;index++)
            {
                double difference=Held(fine,times[index])-Held(coarse,times[index]);
                maximum=Math.Max(maximum,Math.Abs(difference));
                if(index>0)
                {
                    double dt=times[index]-times[index-1];
                    square+=dt*difference*difference;
                    integral+=dt*difference;
                }
                final=difference;
            }
            MaximumDifference=maximum;
            RmsDifference=Math.Sqrt(square/(End-Start));
            FinalDifference=final;
            IntegralDifference=integral;
        }
    }
    public sealed class BrushMotorRefinementReview
    {
        public IReadOnlyList<MotorRefinementWitness> Witnesses { get; }
        public double CoarseMaximumStep { get; }
        public double FineMaximumStep { get; }
        public bool BothComplete { get; }
        public double CoarseCombinedClosure { get; }
        public double FineCombinedClosure { get; }
        public BrushMotorRefinementReview(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component)
        {
            if(coarse==null||fine==null||coarse.Samples.Count<2||fine.Samples.Count<2)
                throw new ArgumentException("Two actual retained motor trajectories required; this review never runs them.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document))
                throw new ArgumentException("Refinement requires identical actual source/shaft/geometry/load/electrical graph, not merely equal component names.");
            if(fine.MaximumStep>=coarse.MaximumStep) throw new ArgumentException("Second actual run must have a strictly smaller configured maximum interval.");
            CoarseMaximumStep=coarse.MaximumStep;
            FineMaximumStep=fine.MaximumStep;
            BothComplete=coarse.IsComplete&&fine.IsComplete;
            var rows=new List<MotorRefinementWitness>();
            foreach(var quantity in Enum.GetValues<BrushMotorQuantity>())
                rows.Add(new MotorRefinementWitness(new BrushMotorTrace(coarse,component,quantity),new BrushMotorTrace(fine,component,quantity)));
            Witnesses=rows.AsReadOnly();
            CoarseCombinedClosure=new BrushMotorHistory(coarse,component).CombinedClosure;
            FineCombinedClosure=new BrushMotorHistory(fine,component).CombinedClosure;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual same-graph motor maximum-step refinement comparison\n");
            text.AppendLine("Coarse/fine configured step "+N(CoarseMaximumStep)+" / "+N(FineMaximumStep)+" s; both complete = "+BothComplete);
            text.AppendLine("Independent motor closure coarse/fine "+N(CoarseCombinedClosure)+" / "+N(FineCombinedClosure)+" J");
            foreach(var p in Witnesses)
                text.AppendLine(p.Quantity+" over ["+N(p.Start)+", "+N(p.End)+"] s | maximum/RMS/endpoint difference "+N(p.MaximumDifference)+" / "+N(p.RmsDifference)+" / "+N(p.FinalDifference)+" "+p.Unit+" | integral difference "+N(p.IntegralDifference)+" "+p.Unit+"*s");
            text.AppendLine("Comparison uses the union of accepted times and the stated right-held endpoint convention, not interpolated motor motion. Power/heat traces omit initialization and therefore start at the later first actual receipt. Each ledger closure refers to its own retained coverage; partial-run ledgers are not equal-window energy differences. Two grids cannot prove convergence order, hardware accuracy, hidden-event completeness, manufacturer calibration or stability. No trajectory is generated by this review.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,start_s,end_s,max_abs_difference,rms_difference,final_difference,integral_difference\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",p.Quantity.ToString(),InstrumentationComplexSystem.Quote(p.Unit),N(p.Start),N(p.End),N(p.MaximumDifference),N(p.RmsDifference),N(p.FinalDifference),N(p.IntegralDifference)));
            return text.ToString();
        }
    }
}
