using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticWindowDriftRow
    {
        public ElectrostaticQuantity Quantity { get; }
        public string Unit { get; }
        public double Initial { get; }
        public double Final { get; }
        public double Difference => Final-Initial;
        public double Range { get; }
        public double SecantPerSecond { get; }
        public double EndpointResidualFromMean { get; }
        internal ElectrostaticWindowDriftRow(PhysicalAssemblyRun run,string component,ElectrostaticQuantity quantity,int first,int last)
        {
            var trace=new ElectrostaticTrace(run,component,quantity,first,last);
            Quantity=quantity;
            Unit=trace.Unit;
            Initial=trace.Points.First().Value;
            Final=trace.Points.Last().Value;
            Range=trace.Maximum-trace.Minimum;
            SecantPerSecond=Difference/(trace.Points.Last().Seconds-trace.Points.First().Seconds);
            EndpointResidualFromMean=Final-trace.TimeMean;
        }
    }
    public sealed class ElectrostaticWindowDriftReview
    {
        public double Start { get; }
        public double End { get; }
        public IReadOnlyList<ElectrostaticWindowDriftRow> Rows { get; }
        public ElectrostaticWindowDriftReview(PhysicalAssemblyRun run,string component,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count) throw new ArgumentException("Actual nonempty retained state-drift window required.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            var quantities=new[] {
                ElectrostaticQuantity.TerminalVolts,ElectrostaticQuantity.Position,ElectrostaticQuantity.Velocity,
                ElectrostaticQuantity.AbsorptionVolts,ElectrostaticQuantity.Kelvin,ElectrostaticQuantity.TerminalCharge,
                ElectrostaticQuantity.FieldJoules,ElectrostaticQuantity.KineticJoules,ElectrostaticQuantity.SpringJoules
            };
            Rows=Array.AsReadOnly(quantities.Select(q=>new ElectrostaticWindowDriftRow(run,component,q,first,last)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic retained state drift between "+N(Start)+" and "+N(End)+" s\n");
            foreach(var p in Rows) text.AppendLine(p.Quantity+" ["+p.Unit+"]: boundary difference "+N(p.Difference)+"; full retained range "+N(p.Range)+"; secant "+N(p.SecantPerSecond)+" per s");
            text.AppendLine("Small boundary drift does not establish steady state, settled resonance or periodic closure: oscillatory coordinates can return while carrying a large interior range. The secant is not an endpoint derivative. Actual event boundaries, phase, observation-window length and distinct thermal/dielectric scales remain relevant. Initial fields/motion are included when first endpoint is initialization. No fitted settling threshold or invented calibrated tolerance is applied.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,quantity,unit,initial,final,difference,retained_range,secant_per_s,final_minus_time_mean\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(Start),N(End),p.Quantity,p.Unit,N(p.Initial),N(p.Final),N(p.Difference),N(p.Range),N(p.SecantPerSecond),N(p.EndpointResidualFromMean)));
            return text.ToString();
        }
    }
}
