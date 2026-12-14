using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkClockRow
    {
        public string Kind { get; }
        public string Component { get; }
        public double Requested { get; }
        public double Before { get; }
        public double After { get; }
        public double NearestDistance => Math.Min(Math.Abs(Requested-Before),Math.Abs(After-Requested));
        public bool RetainedBoundary { get; }
        internal DifferentialLinkClockRow(string kind,string component,double requested,double before,double after,double resolution)
        {
            Kind=kind;
            Component=component;
            Requested=requested;
            Before=before;
            After=after;
            RetainedBoundary=NearestDistance<=resolution;
        }
    }
    public sealed class DifferentialLinkClockReview
    {
        public IReadOnlyList<DifferentialLinkClockRow> Boundaries { get; }
        public int MaximumStepViolations { get; }
        public int ActiveDueStraddles { get; }
        public double MaximumActualStep { get; }
        public double MaximumConstitutiveRatio { get; }
        public DifferentialLinkClockReview(PhysicalAssemblyRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted shared-bus grid required.");
            var links=run.Document.Components.Where(p=>p.Analog?.DifferentialLink!=null).ToArray();
            if(links.Length==0) throw new ArgumentException("Actual differential links required.");
            var rows=new List<DifferentialLinkClockRow>();
            void Boundary(string kind,string component,double seconds)
            {
                if(seconds<run.Samples[0].Seconds||seconds>run.Samples.Last().Seconds) return;
                int lo=0,hi=run.Samples.Count-1;
                while(lo+1<hi)
                {
                    int mid=(lo+hi)/2;
                    if(run.Samples[mid].Seconds<seconds) lo=mid;
                    else hi=mid;
                }
                double resolution=CoupledTimeGrid.Resolution(seconds,run.Document.Duration);
                rows.Add(new DifferentialLinkClockRow(kind,component,seconds,run.Samples[lo].Seconds,run.Samples[hi].Seconds,resolution));
            }
            foreach(var part in run.Document.Components)
            {
                if(part.Drive.Timeline!=null)
                    foreach(var edge in part.Drive.Timeline.Edges) Boundary("drive-edge",part.Id,edge.Seconds);
                if(part.Environment.Timeline!=null)
                    foreach(var edge in part.Environment.Timeline.Edges) Boundary("ambient-edge",part.Id,edge.Seconds);
            }
            int violations=0,straddles=0;
            double maximum=0,ratio=0;
            var dueSeen=new HashSet<string>(StringComparer.Ordinal);
            for(int index=1;index<run.Samples.Count;index++)
            {
                var previous=run.Samples[index-1];
                var point=run.Samples[index];
                double dt=point.Seconds-previous.Seconds;
                maximum=Math.Max(maximum,dt);
                foreach(var part in links)
                {
                    double cap=part.Analog.DifferentialLink.V("maximumStep"),resolution=CoupledTimeGrid.Resolution(point.Seconds,run.Document.Duration);
                    ratio=Math.Max(ratio,dt/cap);
                    if(dt>cap+resolution) violations++;
                    if(!DifferentialLinkHybrid.Bit(previous.NextMemory,part.Id,"pending")) continue;
                    double due=previous.NextMemory.Get(DifferentialLinkHybrid.Key(part.Id,"due"));
                    if(due>previous.Seconds+resolution&&due<point.Seconds-resolution) straddles++;
                    string key=part.Id+":"+due.ToString("R",CultureInfo.InvariantCulture);
                    if(dueSeen.Add(key)) Boundary("observed-pending-due",part.Id,due);
                }
            }
            Boundaries=rows.AsReadOnly();
            MaximumStepViolations=violations;
            ActiveDueStraddles=straddles;
            MaximumActualStep=maximum;
            MaximumConstitutiveRatio=ratio;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual shared differential-bus time-grid receipts\n");
            text.AppendLine("Maximum actual interval "+N(MaximumActualStep)+" s; maximum interval/device-cap ratio "+N(MaximumConstitutiveRatio)+"; cap violations "+MaximumStepViolations+"; active receiver-due straddles "+ActiveDueStraddles);
            foreach(var row in Boundaries)
                text.AppendLine(row.Component+" | "+row.Kind+" | requested "+N(row.Requested)+" s | retained bracket ["+N(row.Before)+", "+N(row.After)+"] s | on retained boundary "+row.RetainedBoundary);
            text.AppendLine("Pending due inventory includes deadlines that were later cancelled by inertial candidate reversal; an absent cancelled deadline is not itself a grid defect. ActiveDueStraddles checks only a deadline pending at the preceding accepted endpoint. Source edges are programs, not instantaneous proof of pin threshold changes. This audit reads a retained run and does not execute or refine it.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("kind,component,requested_s,before_s,after_s,nearest_distance_s,retained_boundary\n");
            foreach(var row in Boundaries)
                text.AppendLine(string.Join(",",Q(row.Kind),Q(row.Component),N(row.Requested),N(row.Before),N(row.After),N(row.NearestDistance),row.RetainedBoundary?"1":"0"));
            return text.ToString();
        }
    }
}
