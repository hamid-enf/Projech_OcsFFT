using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticWindowMetric
    {
        public ElectrostaticQuantity Quantity { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Mean { get; }
        public double Rms { get; }
        public double AbsoluteMean { get; }
        public double PositiveDuration { get; }
        public double NegativeDuration { get; }
        public double Duration { get; }
        internal ElectrostaticWindowMetric(PhysicalAssemblyRun run,string component,ElectrostaticQuantity quantity,int first,int last)
        {
            var trace=new ElectrostaticTrace(run,component,quantity,first,last);
            Quantity=quantity;
            Unit=trace.Unit;
            Minimum=trace.Minimum;
            Maximum=trace.Maximum;
            double integral=0,square=0,absolute=0,positive=0,negative=0,duration=0;
            foreach(var p in trace.Points.Where(p=>p.Index>first))
            {
                double dt=p.Seconds-run.Samples[p.Index-1].Seconds;
                duration+=dt;
                integral+=dt*p.Value;
                square+=dt*p.Value*p.Value;
                absolute+=dt*Math.Abs(p.Value);
                if(p.Value>0) positive+=dt;
                if(p.Value<0) negative+=dt;
            }
            if(duration<=0) throw new ArgumentException("Nonempty accepted-interval metric window required.");
            Duration=duration;
            Mean=integral/duration;
            Rms=Math.Sqrt(square/duration);
            AbsoluteMean=absolute/duration;
            PositiveDuration=positive;
            NegativeDuration=negative;
        }
    }
    public sealed class ElectrostaticWindowMetrics
    {
        public IReadOnlyList<ElectrostaticWindowMetric> Rows { get; }
        public ElectrostaticWindowMetrics(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained nonempty electrostatic metric window required.");
            var quantities=new[] {
                ElectrostaticQuantity.TerminalVolts,ElectrostaticQuantity.Position,ElectrostaticQuantity.Velocity,
                ElectrostaticQuantity.AbsorptionVolts,ElectrostaticQuantity.Kelvin,ElectrostaticQuantity.TerminalCharge,
                ElectrostaticQuantity.TerminalAmps,ElectrostaticQuantity.MotionAmps,ElectrostaticQuantity.ClampedAmps,
                ElectrostaticQuantity.AbsorptionAmps,ElectrostaticQuantity.HeatWatts,ElectrostaticQuantity.LoadWatts
            };
            Rows=Array.AsReadOnly(quantities.Select(q=>new ElectrostaticWindowMetric(run,component,q,first,end)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted-interval time-weighted electrostatic window metrics\n");
            foreach(var p in Rows) text.AppendLine(p.Quantity+" ["+p.Unit+"]: min / max / mean / RMS "+N(p.Minimum)+" / "+N(p.Maximum)+" / "+N(p.Mean)+" / "+N(p.Rms));
            text.AppendLine("Means and RMS use endpoint values times actual accepted interval lengths; no arithmetic sample averaging or linear interpolation is substituted. Endpoint extrema can include initialization for state quantities; current receipts do not. Positive/negative durations classify accepted endpoint signs rather than interpolating zero crossings. These statistics are not phase, harmonic, acoustic, efficiency, bandwidth, settling or sensor noise certification. DC offsets are retained in RMS; motion is not amplitude normalized.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,minimum,maximum,time_mean,time_RMS,absolute_time_mean,positive_endpoint_duration_s,negative_endpoint_duration_s,duration_s\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Quantity,p.Unit,N(p.Minimum),N(p.Maximum),N(p.Mean),N(p.Rms),N(p.AbsoluteMean),N(p.PositiveDuration),N(p.NegativeDuration),N(p.Duration)));
            return text.ToString();
        }
    }
}
