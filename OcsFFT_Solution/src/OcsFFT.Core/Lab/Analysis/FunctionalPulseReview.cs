using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalCrossingBracket
    {
        public bool Rising { get; }
        public double BeforeSeconds { get; }
        public double AfterSeconds { get; }
        public double BeforeVolts { get; }
        public double AfterVolts { get; }
        public double Threshold { get; }
        public double Width => AfterSeconds-BeforeSeconds;
        internal FunctionalCrossingBracket(bool rising,double before,double after,double old,double now,double threshold)
        {
            Rising=rising;
            BeforeSeconds=before;
            AfterSeconds=after;
            BeforeVolts=old;
            AfterVolts=now;
            Threshold=threshold;
        }
    }
    public sealed class FunctionalPulseSpan
    {
        public bool High { get; }
        public double Start { get; }
        public double End { get; }
        public bool LeftCensored { get; }
        public bool RightCensored { get; }
        public double Seconds => End-Start;
        internal FunctionalPulseSpan(bool high,double start,double end,bool left,bool right)
        {
            High=high;
            Start=start;
            End=end;
            LeftCensored=left;
            RightCensored=right;
        }
    }
    public sealed class FunctionalPulseReview
    {
        public string PositiveNode { get; }
        public string NegativeNode { get; }
        public double LowThreshold { get; }
        public double HighThreshold { get; }
        public IReadOnlyList<FunctionalCrossingBracket> Crossings { get; }
        public IReadOnlyList<FunctionalPulseSpan> Spans { get; }
        public double HighSeconds { get; }
        public double LowSeconds { get; }
        public double GraySeconds { get; }
        public double EndpointHeldDuty => HighSeconds/(HighSeconds+LowSeconds);
        public double? MeanRisingPeriod { get; }
        public double? MinimumRisingPeriod { get; }
        public double? MaximumRisingPeriod { get; }
        public double? EstimatedHertz => MeanRisingPeriod.HasValue?1/MeanRisingPeriod.Value:null;
        public FunctionalPulseReview(PhysicalAssemblyRun run,string positive,string negative,int first,int last,double low,double high,bool initialHigh)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count)
                throw new ArgumentException("Actual retained increasing endpoint window required.");
            if(!run.Document.Nodes.Any(n=>n.Id==positive)||!run.Document.Nodes.Any(n=>n.Id==negative))
                throw new ArgumentException("Existing explicit differential nodes required.");
            if(!double.IsFinite(low)||!double.IsFinite(high)||low>=high)
                throw new ArgumentException("Ordered explicit low/high thresholds required; no rail/family threshold is inferred.");
            PositiveNode=positive;
            NegativeNode=negative;
            LowThreshold=low;
            HighThreshold=high;
            var crossings=new List<FunctionalCrossingBracket>();
            var spans=new List<FunctionalPulseSpan>();
            bool state=initialHigh,left=true;
            double begin=run.Samples[first].Seconds;
            double highTime=0,lowTime=0,gray=0;
            double V(int i) => run.Samples[i].NodeVolts[positive]-run.Samples[i].NodeVolts[negative];
            for(int index=first+1;index<=last;index++)
            {
                double a=run.Samples[index-1].Seconds,b=run.Samples[index].Seconds;
                double old=V(index-1),value=V(index);
                bool next=state?value>low:value>=high;
                if(state) highTime+=b-a;
                else lowTime+=b-a;
                if(value>low&&value<high) gray+=b-a;
                if(next==state) continue;
                crossings.Add(new FunctionalCrossingBracket(next,a,b,old,value,next?high:low));
                spans.Add(new FunctionalPulseSpan(state,begin,b,left,false));
                state=next;
                begin=b;
                left=false;
            }
            spans.Add(new FunctionalPulseSpan(state,begin,run.Samples[last].Seconds,left,true));
            HighSeconds=highTime;
            LowSeconds=lowTime;
            GraySeconds=gray;
            Crossings=crossings.AsReadOnly();
            Spans=spans.AsReadOnly();
            var rises=crossings.Where(p=>p.Rising).Select(p=>p.AfterSeconds).ToArray();
            if(rises.Length>1)
            {
                var periods=Enumerable.Range(1,rises.Length-1).Select(i=>rises[i]-rises[i-1]).ToArray();
                MeanRisingPeriod=periods.Average();
                MinimumRisingPeriod=periods.Min();
                MaximumRisingPeriod=periods.Max();
            }
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual selected differential threshold pulse brackets\n");
            text.AppendLine(PositiveNode+" minus "+NegativeNode+"; low/high = "+N(LowThreshold)+" / "+N(HighThreshold)+" V");
            text.AppendLine("Prior-endpoint-state dwell: high "+N(HighSeconds)+" s, low "+N(LowSeconds)+" s; duty "+N(EndpointHeldDuty));
            text.AppendLine("Right-endpoint gray-band exposure = "+N(GraySeconds)+" s; retained crossings = "+Crossings.Count);
            if(MeanRisingPeriod.HasValue)
                text.AppendLine("Rising endpoint period mean/min/max = "+N(MeanRisingPeriod.Value)+" / "+N(MinimumRisingPeriod.Value)+" / "+N(MaximumRisingPeriod.Value)+" s; reciprocal mean = "+N(EstimatedHertz.Value)+" Hz");
            else text.AppendLine("Rising period unavailable: fewer than two retained rising transitions.");
            foreach(var p in Crossings)
                text.AppendLine((p.Rising?"Rising":"Falling")+" ["+N(p.BeforeSeconds)+", "+N(p.AfterSeconds)+"] s | values "+N(p.BeforeVolts)+" -> "+N(p.AfterVolts)+" V | declared threshold "+N(p.Threshold)+" V");
            foreach(var p in Spans)
                text.AppendLine((p.High?"High":"Low")+" endpoint-held span "+N(p.Start)+" -> "+N(p.End)+" s, duration "+N(p.Seconds)+" s | left/right censored "+p.LeftCensored+" / "+p.RightCensored);
            text.AppendLine("Initial threshold state is explicit user input. State holds between low/high thresholds; both equality conventions are explicit in source. Crossing intervals are brackets, not localized exact events. A state already inconsistent with the first endpoint can change at the first observed successor and does not prove a physical crossing occurred inside that bracket. Endpoint-held duty uses prior state; gray exposure uses accepted endpoint voltage. Startup/censored pulses are not complete pulse-width measurements. No nominal oscillator formula, jitter/noise certification, missed-pulse exclusion or causal propagation delay is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("rising,before_seconds,after_seconds,before_volts,after_volts,threshold_volts,bracket_width_seconds\n");
            foreach(var p in Crossings)
                text.AppendLine(string.Join(",",p.Rising?"true":"false",N(p.BeforeSeconds),N(p.AfterSeconds),N(p.BeforeVolts),N(p.AfterVolts),N(p.Threshold),N(p.Width)));
            return text.ToString();
        }
    }
}
