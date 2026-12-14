using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerBoundary
    {
        public string Component { get; }
        public string Kind { get; }
        public double Requested { get; }
        public double Before { get; }
        public double After { get; }
        public bool Retained { get; }
        internal OpticalCouplerBoundary(string component,string kind,double requested,double before,double after,double resolution)
        {
            Component=component;
            Kind=kind;
            Requested=requested;
            Before=before;
            After=after;
            Retained=Math.Min(Math.Abs(before-requested),Math.Abs(after-requested))<=resolution;
        }
    }
    public sealed class OpticalCouplerClockReview
    {
        public IReadOnlyList<OpticalCouplerBoundary> Boundaries { get; }
        public double MaximumStep { get; }
        public double MaximumResidenceRatio { get; }
        public int CapViolations { get; }
        public OpticalCouplerClockReview(PhysicalAssemblyRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted common optical time grid required.");
            var devices=run.Document.Components.Where(p=>p.Analog?.OpticalCoupler!=null).ToArray();
            if(devices.Length==0) throw new ArgumentException("Actual independent optical device required.");
            var rows=new List<OpticalCouplerBoundary>();
            void Boundary(string component,string kind,double seconds)
            {
                if(seconds<run.Samples[0].Seconds||seconds>run.Samples.Last().Seconds) return;
                int low=0,high=run.Samples.Count-1;
                while(low+1<high)
                {
                    int mid=(low+high)/2;
                    if(run.Samples[mid].Seconds<seconds) low=mid;
                    else high=mid;
                }
                rows.Add(new OpticalCouplerBoundary(component,kind,seconds,run.Samples[low].Seconds,run.Samples[high].Seconds,CoupledTimeGrid.Resolution(seconds,run.Document.Duration)));
            }
            foreach(var part in run.Document.Components)
            {
                if(part.Drive.Timeline!=null)
                    foreach(var edge in part.Drive.Timeline.Edges) Boundary(part.Id,"drive-edge",edge.Seconds);
                if(part.Environment.Timeline!=null)
                    foreach(var edge in part.Environment.Timeline.Edges) Boundary(part.Id,"ambient-edge",edge.Seconds);
            }
            double maximum=0,ratio=0;
            int violations=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                double dt=run.Samples[index].Seconds-run.Samples[index-1].Seconds;
                maximum=Math.Max(maximum,dt);
                foreach(var part in devices)
                {
                    var m=part.Analog.OpticalCoupler;
                    ratio=Math.Max(ratio,dt/m.V("opticalSeconds"));
                    if(dt>m.V("maximumStep")+CoupledTimeGrid.Resolution(run.Samples[index].Seconds,run.Document.Duration)) violations++;
                }
            }
            Boundaries=rows.AsReadOnly();
            MaximumStep=maximum;
            MaximumResidenceRatio=ratio;
            CapViolations=violations;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual shared electrical / optical / thermal time-grid receipts\n");
            text.AppendLine("Maximum accepted step "+N(MaximumStep)+" s; maximum dt/residence ratio "+N(MaximumResidenceRatio)+"; declared cap violations "+CapViolations);
            foreach(var row in Boundaries)
                text.AppendLine(row.Component+" | "+row.Kind+" | requested "+N(row.Requested)+" s | accepted bracket ["+N(row.Before)+", "+N(row.After)+"] s | exact-with-resolution boundary "+row.Retained);
            text.AppendLine("The optical reservoir is a continuously integrated energy state, not a hidden digital delay deadline or internal clock. Source edges split the common grid but do not force LED current, optical energy or output voltage instantaneously. A bounded dt/tau ratio is support evidence only, not numerical convergence or a measured propagation time. This report reads the retained run and launches no solver.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,kind,requested_s,before_s,after_s,retained\n");
            foreach(var row in Boundaries)
                text.AppendLine(string.Join(",",Q(row.Component),row.Kind,N(row.Requested),N(row.Before),N(row.After),row.Retained?"1":"0"));
            return text.ToString();
        }
    }
}
