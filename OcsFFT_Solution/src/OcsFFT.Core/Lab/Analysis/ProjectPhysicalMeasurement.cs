using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PhysicalTraceRepresentation { EndpointLinear, AcceptedIntervalHold }
    public sealed class ProjectPhysicalTrace
    {
        public string Name { get; }
        public string Unit { get; }
        public PhysicalTraceRepresentation Representation { get; }
        public IReadOnlyList<(double time,double value)> Samples { get; }
        public ProjectPhysicalTrace(string name,string unit,PhysicalTraceRepresentation representation,IEnumerable<(double time,double value)> samples)
        {
            if(string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(unit)||!Enum.IsDefined(representation)) throw new ArgumentException("Named dimensional representation required.");
            var data=samples?.ToArray()??throw new ArgumentNullException(nameof(samples));
            if(data.Length<2||data.Length>40000) throw new ArgumentException("A complete trace needs two to forty-thousand samples.");
            double prior=-1;
            foreach(var sample in data)
            {
                if(!double.IsFinite(sample.time)||!double.IsFinite(sample.value)||sample.time<0||sample.time<=prior) throw new ArgumentException("Finite strictly increasing physical trace samples required.");
                prior=sample.time;
            }
            Name=name;
            Unit=unit;
            Representation=representation;
            Samples=Array.AsReadOnly(data);
        }
        public static ProjectPhysicalTrace Voltage(ProjectPhysicalRun run,NetId plus,NetId minus)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            return new ProjectPhysicalTrace(plus+" minus "+minus,"V",PhysicalTraceRepresentation.EndpointLinear,
                Enumerable.Range(0,run.Samples.Count).Select(i=>(run.Samples[i].Seconds,run.Differential(i,plus,minus))));
        }
        public static ProjectPhysicalTrace Current(ProjectPhysicalRun run,PinId pin)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Complete accepted current intervals required.");
            var data=new List<(double time,double value)> {(run.Samples[0].Seconds,run.PinCurrent(1,pin))};
            for(int i=1;i<run.Samples.Count;i++) data.Add((run.Samples[i].Seconds,run.PinCurrent(i,pin)));
            return new ProjectPhysicalTrace("into "+pin,"A",PhysicalTraceRepresentation.AcceptedIntervalHold,data);
        }
    }
    public sealed class ProjectPhysicalMetric
    {
        public double Start { get; internal set; }
        public double End { get; internal set; }
        public double Integral { get; internal set; }
        public double Mean { get; internal set; }
        public double Rms { get; internal set; }
        public double Minimum { get; internal set; }
        public double Maximum { get; internal set; }
        public int Segments { get; internal set; }
        public double PeakToPeak => Maximum-Minimum;
    }
    public static class ProjectPhysicalMeasurement
    {
        public static ProjectPhysicalMetric Analyze(ProjectPhysicalTrace trace,double? start=null,double? end=null)
        {
            if(trace==null) throw new ArgumentNullException(nameof(trace));
            double a=start??trace.Samples[0].time,b=end??trace.Samples.Last().time;
            if(!double.IsFinite(a)||!double.IsFinite(b)||a<trace.Samples[0].time||b>trace.Samples.Last().time||b<=a) throw new ArgumentException("Positive measurement window inside the retained physical history required.");
            double integral=0,square=0,min=double.PositiveInfinity,max=double.NegativeInfinity;
            int count=0;
            for(int i=1;i<trace.Samples.Count;i++)
            {
                var left=trace.Samples[i-1];
                var right=trace.Samples[i];
                double lo=Math.Max(a,left.time),hi=Math.Min(b,right.time);
                if(hi<=lo) continue;
                double va,vb;
                if(trace.Representation==PhysicalTraceRepresentation.AcceptedIntervalHold) va=vb=right.value;
                else
                {
                    double slope=(right.value-left.value)/(right.time-left.time);
                    va=left.value+slope*(lo-left.time);
                    vb=left.value+slope*(hi-left.time);
                }
                double width=hi-lo;
                integral+=width*(va+vb)*.5;
                square+=width*(va*va+va*vb+vb*vb)/3;
                min=Math.Min(min,Math.Min(va,vb));
                max=Math.Max(max,Math.Max(va,vb));
                count++;
            }
            if(count==0) throw new ArgumentException("Window contains no represented physical interval.");
            return new ProjectPhysicalMetric {Start=a,End=b,Integral=integral,Mean=integral/(b-a),Rms=Math.Sqrt(Math.Max(0,square/(b-a))),Minimum=min,Maximum=max,Segments=count};
        }
        public static IReadOnlyList<(double before,double after,bool rising)> CrossingBrackets(ProjectPhysicalTrace trace,double threshold)
        {
            if(trace==null||!double.IsFinite(threshold)) throw new ArgumentException("Finite trace threshold required.");
            var list=new List<(double before,double after,bool rising)>();
            for(int i=1;i<trace.Samples.Count;i++)
            {
                var left=trace.Samples[i-1];
                var right=trace.Samples[i];
                bool rise=left.value<threshold&&right.value>=threshold;
                bool fall=left.value>threshold&&right.value<=threshold;
                if(rise||fall) list.Add((left.time,right.time,rise));
            }
            return list.AsReadOnly();
        }
        public static string Describe(IEnumerable<(double time,double value)> samples,string name,string unit)
        {
            return Describe(new ProjectPhysicalTrace(name,unit,PhysicalTraceRepresentation.EndpointLinear,samples));
        }
        public static string Describe(ProjectPhysicalTrace trace,double? start=null,double? end=null)
        {
            var metric=Analyze(trace,start,end);
            var text=new StringBuilder(trace.Name+" / "+trace.Unit+"\n");
            text.Append("Representation: ").AppendLine(trace.Representation.ToString());
            text.Append("Window ").Append(N(metric.Start)).Append(" .. ").Append(N(metric.End)).AppendLine(" s");
            text.Append("Time-weighted mean ").Append(N(metric.Mean)).Append(' ').AppendLine(trace.Unit);
            text.Append("Representation RMS ").Append(N(metric.Rms)).Append(' ').AppendLine(trace.Unit);
            text.Append("Minimum ").Append(N(metric.Minimum)).Append("; maximum ").Append(N(metric.Maximum)).Append("; peak-to-peak ").Append(N(metric.PeakToPeak)).Append(' ').AppendLine(trace.Unit);
            text.Append("Integral ").Append(N(metric.Integral)).Append(' ').Append(trace.Unit).AppendLine("·s");
            text.Append("Contributing represented intervals ").AppendLine(metric.Segments.ToString(CultureInfo.InvariantCulture));
            text.AppendLine(trace.Representation==PhysicalTraceRepresentation.EndpointLinear?
                "These are exact statistics of linearly joined accepted endpoint values, not a continuous-time peak or interpolation-error certificate.":
                "Each accepted endpoint current is held over its preceding BE interval. The first row is a representation sentinel, not a claim that initial current was solved.");
            text.AppendLine("The measurement reads the accepted graph; it inserts no virtual probe loading or artificial reference bond. Physical bench probes remain a separately required loading model.");
            return text.ToString();
        }
        public static string Csv(ProjectPhysicalTrace trace)
        {
            if(trace==null) throw new ArgumentNullException(nameof(trace));
            var text=new StringBuilder("# "+trace.Name+"; "+trace.Representation+"; "+trace.Unit+"\n");
            text.AppendLine("time_s,represented_value");
            foreach(var sample in trace.Samples) text.Append(N(sample.time)).Append(',').AppendLine(N(sample.value));
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
