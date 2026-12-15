using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticClockRow
    {
        public string Component { get; }
        public string Program { get; }
        public double EdgeSeconds { get; }
        public double ValueAfter { get; }
        public int? Endpoint { get; }
        public double? DistanceSeconds { get; }
        internal ElectrostaticClockRow(string component,string program,double edge,double value,int? endpoint,double? distance)
        {
            Component=component;
            Program=program;
            EdgeSeconds=edge;
            ValueAfter=value;
            Endpoint=endpoint;
            DistanceSeconds=distance;
        }
    }
    public sealed class ElectrostaticClockReview
    {
        public IReadOnlyList<ElectrostaticClockRow> Edges { get; }
        public int StraddledIntervals { get; }
        public int MissingRetainedEdges => Edges.Count(p=>!p.Endpoint.HasValue);
        public double MaximumAcceptedStep { get; }
        public double SmallestModelCap { get; }
        public ElectrostaticClockReview(PhysicalAssemblyRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted electrostatic circuit trajectory required.");
            var devices=run.Document.Components.Where(p=>p.Analog?.Electrostatic!=null).ToArray();
            if(devices.Length==0) throw new ArgumentException("Independent actual electrostatic required.");
            SmallestModelCap=devices.Min(p=>p.Analog.Electrostatic.V("maximumStep"));
            var rows=new List<ElectrostaticClockRow>();
            double tolerance=Math.Max(1e-15,run.Document.Duration*1e-10);
            void Add(string id,string program,double seconds,double value)
            {
                if(seconds<0||seconds>run.Document.Duration) throw new ArgumentException("Actual source/chamber edge outside retained document.");
                int closest=0;
                double distance=double.PositiveInfinity;
                for(int index=0;index<run.Samples.Count;index++)
                {
                    double d=Math.Abs(run.Samples[index].Seconds-seconds);
                    if(d<distance) {distance=d;closest=index;}
                }
                bool matched=distance<=tolerance;
                rows.Add(new ElectrostaticClockRow(id,program,seconds,value,matched?closest:(int?)null,matched?distance:(double?)null));
            }
            foreach(var part in run.Document.Components)
            {
                if(part.Drive.Timeline!=null)
                    foreach(var edge in part.Drive.Timeline.Edges) Add(part.Id,part.Analog?.Electrostatic!=null?"opposing force N":"electrical",edge.Seconds,edge.ValueAfter);
                if(part.Environment.Timeline!=null)
                    foreach(var edge in part.Environment.Timeline.Edges) Add(part.Id,"ambient",edge.Seconds,edge.ValueAfter);
                void Legacy(string name,Enf.OcsFFT.Core.Lab.Domain.AssemblyDrive drive)
                {
                    if(drive.Timeline!=null||drive.Before==drive.During) return;
                    foreach(double seconds in new[] {drive.On,drive.On+drive.RampSeconds,drive.Off,drive.Off+drive.RampSeconds}.Distinct())
                        if(seconds>=0&&seconds<=run.Document.Duration) Add(part.Id,name,seconds,drive.At(seconds));
                }
                Legacy(part.Analog?.Electrostatic!=null?"force pulse/ramp N":"electrical pulse/ramp",part.Drive);
                Legacy("ambient pulse/ramp",part.Environment);
            }
            int straddled=0;
            double maximum=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                double before=run.Samples[index-1].Seconds,after=run.Samples[index].Seconds;
                maximum=Math.Max(maximum,after-before);
                if(rows.Any(e=>e.EdgeSeconds>before+tolerance&&e.EdgeSeconds<after-tolerance)) straddled++;
            }
            MaximumAcceptedStep=maximum;
            StraddledIntervals=straddled;
            Edges=rows.OrderBy(p=>p.EdgeSeconds).ThenBy(p=>p.Component,StringComparer.Ordinal).ToList().AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic shared-grid source/chamber edge inventory\n");
            text.AppendLine("Largest retained interval "+N(MaximumAcceptedStep)+" s; smallest electrostatic constitutive cap "+N(SmallestModelCap)+" s; edge-straddling intervals "+StraddledIntervals+"; edges lacking retained endpoint "+MissingRetainedEdges);
            foreach(var row in Edges) text.AppendLine(row.Component+" "+row.Program+" at "+N(row.EdgeSeconds)+" s -> "+N(row.ValueAfter)+" | retained endpoint "+(row.Endpoint.HasValue?row.Endpoint.Value.ToString(CultureInfo.InvariantCulture):"NotObserved"));
            text.AppendLine("Source EMF and prescribed ambient edges are inspected from the actual graph. Duplicate times on distinct programs are intentionally retained. This does not assert that an actual analog pin switches exactly at its source EMF edge: finite source resistance and stored fields remain. This device has no hidden digital command memory; displacement, velocity, dielectric absorption and electrode/suspension temperature evolve in the common physical solve. A stopped run can lack future edges without implying a clock bug. Endpoint matching uses a declared numerical time-resolution tolerance, not interpolation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,program,edge_s,value_after,retained_endpoint,distance_s\n");
            foreach(var row in Edges) text.AppendLine(string.Join(",",Q(row.Component),row.Program,N(row.EdgeSeconds),N(row.ValueAfter),row.Endpoint.HasValue?row.Endpoint.Value.ToString(CultureInfo.InvariantCulture):"",row.DistanceSeconds.HasValue?N(row.DistanceSeconds.Value):""));
            return text.ToString();
        }
    }
}
