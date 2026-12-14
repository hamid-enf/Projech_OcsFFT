using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpRefinementWitness
    {
        public PumpTraceQuantity Quantity { get; }
        public string Unit { get; }
        public double Start { get; }
        public double End { get; }
        public double MaximumDifference { get; }
        public double RmsDifference { get; }
        public double SignedIntegralDifference { get; }
        public double EndpointDifference { get; }
        internal PumpRefinementWitness(ChargePumpTrace coarse,ChargePumpTrace fine)
        {
            Quantity=coarse.Quantity;
            Unit=coarse.Unit;
            Start=Math.Max(coarse.Points[0].Seconds,fine.Points[0].Seconds);
            End=Math.Min(coarse.Points.Last().Seconds,fine.Points.Last().Seconds);
            if(End<=Start) throw new ArgumentException("Common actual retained nonempty trace coverage required.");
            var times=coarse.Points.Select(p=>p.Seconds).Concat(fine.Points.Select(p=>p.Seconds)).Append(Start).Append(End)
                .Where(t=>t>=Start&&t<=End).Distinct().OrderBy(t=>t).ToArray();
            double Held(ChargePumpTrace trace,double time)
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
            double maximum=0,square=0,integral=0,last=0;
            for(int i=0;i<times.Length;i++)
            {
                double difference=Held(fine,times[i])-Held(coarse,times[i]);
                maximum=Math.Max(maximum,Math.Abs(difference));
                if(i>0)
                {
                    double dt=times[i]-times[i-1];
                    square+=dt*difference*difference;
                    integral+=dt*difference;
                }
                last=difference;
            }
            MaximumDifference=maximum;
            RmsDifference=Math.Sqrt(square/(End-Start));
            SignedIntegralDifference=integral;
            EndpointDifference=last;
        }
    }
    public sealed class ChargePumpRefinementReview
    {
        public IReadOnlyList<PumpRefinementWitness> Witnesses { get; }
        public double CoarseStep { get; }
        public double FineStep { get; }
        public bool BothComplete { get; }
        public double CoarseIcClosure { get; }
        public double FineIcClosure { get; }
        public ChargePumpRefinementReview(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component)
        {
            if(coarse==null||fine==null||coarse.Samples.Count<2||fine.Samples.Count<2) throw new ArgumentException("Two actual retained autonomous pump runs required; this review never launches them.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document)) throw new ArgumentException("Exactly identical actual source/load/field/geometry/pump graph required, not merely shared recipe IDs.");
            if(fine.MaximumStep>=coarse.MaximumStep) throw new ArgumentException("Second retained run must use a strictly smaller maximum step.");
            var rows=new List<PumpRefinementWitness>();
            foreach(var quantity in Enum.GetValues<PumpTraceQuantity>().Where(q=>q!=PumpTraceQuantity.Phase))
                rows.Add(new PumpRefinementWitness(new ChargePumpTrace(coarse,component,quantity),new ChargePumpTrace(fine,component,quantity)));
            Witnesses=rows.AsReadOnly();
            CoarseStep=coarse.MaximumStep;
            FineStep=fine.MaximumStep;
            BothComplete=coarse.IsComplete&&fine.IsComplete;
            CoarseIcClosure=new ChargePumpHistory(coarse,component).Closure;
            FineIcClosure=new ChargePumpHistory(fine,component).Closure;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual SAME-graph autonomous pump step refinement\n");
            text.AppendLine("Coarse/fine maximum step "+N(CoarseStep)+" / "+N(FineStep)+" s; both complete "+BothComplete+"; IC closure coarse/fine "+N(CoarseIcClosure)+" / "+N(FineIcClosure)+" J");
            foreach(var p in Witnesses)
                text.AppendLine(p.Quantity+" ["+N(p.Start)+", "+N(p.End)+"] s | max/RMS/endpoint difference "+N(p.MaximumDifference)+" / "+N(p.RmsDifference)+" / "+N(p.EndpointDifference)+" "+p.Unit+" | signed integral difference "+N(p.SignedIntegralDifference)+" "+p.Unit+"*s");
            text.AppendLine("Comparison uses the union of actual accepted times with explicit right-held endpoint convention; no interpolated charge or hidden phase alignment is added. Source/enable/UVLO startup is sampled, so smaller first endpoint can shift autonomous origin and hence phase; pointwise switching differences are not solely amplitude errors. Enum phase codes are not subtracted as physical quantities. Closure numbers refer to each run's own retained coverage; partial ledgers are not equal-window energy comparisons. Two grids do not prove convergence order, stability, manufacturer accuracy or exact crossings.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,start_s,end_s,max_abs_difference,rms_difference,endpoint_difference,signed_integral_difference\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",p.Quantity.ToString(),p.Unit,N(p.Start),N(p.End),N(p.MaximumDifference),N(p.RmsDifference),N(p.EndpointDifference),N(p.SignedIntegralDifference)));
            return text.ToString();
        }
    }
}
