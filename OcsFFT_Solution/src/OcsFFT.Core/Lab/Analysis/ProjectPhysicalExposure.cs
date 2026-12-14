using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalExposureInterval
    {
        public double Start { get; }
        public double End { get; }
        public double StartValue { get; }
        public double EndValue { get; }
        public double Duration => End-Start;
        public double Integral => Duration*(StartValue+EndValue)*.5;
        internal ProjectPhysicalExposureInterval(double start,double end,double startValue,double endValue)
        {
            if(end<=start) throw new ArgumentException("Positive represented exposure interval required.");
            Start=start;
            End=end;
            StartValue=startValue;
            EndValue=endValue;
        }
    }
    public sealed class ProjectPhysicalExposure
    {
        public string Name { get; }
        public string Unit { get; }
        public PhysicalTraceRepresentation Representation { get; }
        public double Threshold { get; }
        public bool Above { get; }
        public double WindowStart { get; }
        public double WindowEnd { get; }
        public IReadOnlyList<ProjectPhysicalExposureInterval> Intervals { get; }
        public double Duration => Intervals.Sum(i=>i.Duration);
        public double Integral => Intervals.Sum(i=>i.Integral);
        public double DutyFraction => Duration/(WindowEnd-WindowStart);
        private ProjectPhysicalExposure(ProjectPhysicalTrace trace,double threshold,bool above,double start,double end)
        {
            if(trace==null||!double.IsFinite(threshold)||!double.IsFinite(start)||!double.IsFinite(end)||start<trace.Samples[0].time||end>trace.Samples.Last().time||end<=start)
                throw new ArgumentException("Finite threshold and positive window strictly inside an existing represented trace required.");
            Name=trace.Name;
            Unit=trace.Unit;
            Representation=trace.Representation;
            Threshold=threshold;
            Above=above;
            WindowStart=start;
            WindowEnd=end;
            var intervals=new List<ProjectPhysicalExposureInterval>();
            for(int i=1;i<trace.Samples.Count;i++)
            {
                var a=trace.Samples[i-1];
                var b=trace.Samples[i];
                double left=Math.Max(start,a.time),right=Math.Min(end,b.time);
                if(right<=left) continue;
                double Value(double t) => trace.Representation==PhysicalTraceRepresentation.AcceptedIntervalHold?b.value:a.value+(b.value-a.value)*(t-a.time)/(b.time-a.time);
                double va=Value(left),vb=Value(right);
                bool insideA=above?va>threshold:va<threshold;
                bool insideB=above?vb>threshold:vb<threshold;
                if(insideA&&insideB)
                {
                    intervals.Add(new ProjectPhysicalExposureInterval(left,right,va,vb));
                    continue;
                }
                if(!insideA&&!insideB) continue;
                if(vb==va) continue;
                double crossing=left+(threshold-va)*(right-left)/(vb-va);
                crossing=Math.Clamp(crossing,left,right);
                if(insideA&&crossing>left) intervals.Add(new ProjectPhysicalExposureInterval(left,crossing,va,threshold));
                if(insideB&&right>crossing) intervals.Add(new ProjectPhysicalExposureInterval(crossing,right,threshold,vb));
            }
            Intervals=Array.AsReadOnly(intervals.ToArray());
        }
        public static ProjectPhysicalExposure Analyze(ProjectPhysicalTrace trace,double threshold,bool above,double? start=null,double? end=null)
        {
            if(trace==null) throw new ArgumentNullException(nameof(trace));
            return new ProjectPhysicalExposure(trace,threshold,above,start??trace.Samples[0].time,end??trace.Samples.Last().time);
        }
        public string Describe()
        {
            var text=new StringBuilder("Represented threshold exposure; not manufacturer qualification\n");
            text.Append(Name).Append(" : strictly ").Append(Above?"above ":"below ").Append(N(Threshold)).Append(' ').AppendLine(Unit);
            text.Append("Window ").Append(N(WindowStart)).Append("..").Append(N(WindowEnd)).Append(" s; representation ").AppendLine(Representation.ToString());
            text.Append("Represented duration: ").Append(N(Duration)).Append(" s; fraction: ").AppendLine(N(DutyFraction));
            text.Append("Represented signed integral within selected region: ").Append(N(Integral)).Append(' ').Append(Unit).AppendLine("·s");
            text.AppendLine("Crossings are exact only within the declared joined-endpoint or interval-hold representation. They are NOT localized physical switching events, continuous-time threshold times or certified peak/dwell measurements.");
            text.AppendLine("Equality with the threshold is excluded. Isolated endpoint equality has zero duration. Thresholds are explicit user analysis values, not manufacturer ratings or a protection model substituted for actual component dynamics.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Represented threshold region only; not physical event localization\nstart_s,end_s,start_value,end_value,duration_s,signed_integral_unit_seconds\n");
            foreach(var interval in Intervals)
                text.Append(N(interval.Start)).Append(',').Append(N(interval.End)).Append(',').Append(N(interval.StartValue)).Append(',').Append(N(interval.EndValue)).Append(',').Append(N(interval.Duration)).Append(',').Append(N(interval.Integral)).AppendLine();
            return text.ToString();
        }
        public static ProjectPhysicalTrace Window(ProjectPhysicalTrace trace,double start,double end)
        {
            if(trace==null||!double.IsFinite(start)||!double.IsFinite(end)||start<trace.Samples[0].time||end>trace.Samples.Last().time||end<=start)
                throw new ArgumentException("Positive bounded represented trace window required.");
            var points=new List<(double time,double value)>();
            int first=1;
            while(first<trace.Samples.Count-1&&trace.Samples[first].time<start) first++;
            double Value(int index,double seconds)
            {
                var a=trace.Samples[index-1];
                var b=trace.Samples[index];
                return trace.Representation==PhysicalTraceRepresentation.AcceptedIntervalHold?b.value:a.value+(b.value-a.value)*(seconds-a.time)/(b.time-a.time);
            }
            points.Add((start,Value(first,start)));
            for(int i=first;i<trace.Samples.Count;i++)
            {
                double t=Math.Min(end,trace.Samples[i].time);
                if(t>points.Last().time) points.Add((t,Value(i,t)));
                if(t>=end) break;
            }
            return new ProjectPhysicalTrace(trace.Name+" [explicit represented window]",trace.Unit,trace.Representation,points);
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
