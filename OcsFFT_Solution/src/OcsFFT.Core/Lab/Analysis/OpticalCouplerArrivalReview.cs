using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerArrival
    {
        public int BeforeIndex { get; }
        public int AfterIndex { get; }
        public double BeforeSeconds { get; }
        public double AfterSeconds { get; }
        public double BeforeValue { get; }
        public double AfterValue { get; }
        public bool Rising { get; }
        public double Resolution => AfterSeconds-BeforeSeconds;
        internal OpticalCouplerArrival(OpticalCouplerTracePoint before,OpticalCouplerTracePoint after,bool rising)
        {
            BeforeIndex=before.Index;
            AfterIndex=after.Index;
            BeforeSeconds=before.Seconds;
            AfterSeconds=after.Seconds;
            BeforeValue=before.Value;
            AfterValue=after.Value;
            Rising=rising;
        }
    }
    public sealed class OpticalCouplerArrivalReview
    {
        public OpticalCouplerQuantity Quantity { get; }
        public string Unit { get; }
        public double Threshold { get; }
        public bool StartsAbove { get; }
        public bool StartsExactlyAt { get; }
        public IReadOnlyList<OpticalCouplerArrival> Arrivals { get; }
        public OpticalCouplerArrivalReview(PhysicalAssemblyRun run,string component,OpticalCouplerQuantity quantity,double threshold,int first=0,int? last=null)
        {
            if(!double.IsFinite(threshold)) throw new ArgumentException("Finite signed actual measurement threshold required; it is not a target.");
            var trace=new OpticalCouplerTrace(run,component,quantity,first,last);
            if(trace.Points.Count<2) throw new ArgumentException("Two retained actual quantity points required to bracket an arrival.");
            Quantity=quantity;
            Unit=trace.Unit;
            Threshold=threshold;
            StartsAbove=trace.Points[0].Value>threshold;
            StartsExactlyAt=trace.Points[0].Value==threshold;
            var rows=new List<OpticalCouplerArrival>();
            for(int index=1;index<trace.Points.Count;index++)
            {
                var before=trace.Points[index-1];
                var after=trace.Points[index];
                bool rising=before.Value<threshold&&after.Value>=threshold;
                bool falling=before.Value>threshold&&after.Value<=threshold;
                if(rising||falling) rows.Add(new OpticalCouplerArrival(before,after,rising));
            }
            Arrivals=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained "+Quantity+" signed threshold arrival measurements\n");
            text.AppendLine("User measurement threshold "+N(Threshold)+" "+Unit+"; initial selected point above "+StartsAbove+"; exactly at threshold "+StartsExactlyAt);
            foreach(var row in Arrivals)
                text.AppendLine((row.Rising?"Rising":"Falling")+" | actual arrival bracket ["+N(row.BeforeSeconds)+", "+N(row.AfterSeconds)+"] s | "+N(row.BeforeValue)+" -> "+N(row.AfterValue)+" "+Unit+" | bracket width "+N(row.Resolution)+" s");
            if(Arrivals.Count==0) text.AppendLine("No consecutive retained endpoints bracket a crossing. This is not proof that no between-endpoint crossing occurred.");
            text.AppendLine("Only signed threshold brackets are reported. A precharged optical reservoir or initially biased detector can already lie on the selected side; no fictitious time-zero threshold event is created. No linear interpolation, continuous propagation delay, causal source pairing, settled logic level, manufacturer switching-time guarantee or standard is inferred. Changing the measurement threshold does not alter the actual model/graph.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,threshold,before_endpoint,after_endpoint,before_s,after_s,before_value,after_value,rising,bracket_width_s\n");
            foreach(var row in Arrivals)
                text.AppendLine(string.Join(",",Quantity,Unit,N(Threshold),row.BeforeIndex,row.AfterIndex,N(row.BeforeSeconds),N(row.AfterSeconds),N(row.BeforeValue),N(row.AfterValue),row.Rising?"1":"0",N(row.Resolution)));
            return text.ToString();
        }
    }
}
