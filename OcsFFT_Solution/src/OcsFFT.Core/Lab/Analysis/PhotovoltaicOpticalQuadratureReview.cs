using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicOpticalQuadratureRow
    {
        public double Start { get; }
        public double End { get; }
        public double MidpointIncidentJoules { get; }
        public double PiecewiseIncidentJoules { get; }
        public double QuadratureDifference => MidpointIncidentJoules-PiecewiseIncidentJoules;
        public int InteriorKnots { get; }
        internal PhotovoltaicOpticalQuadratureRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent illuminated junction required.");
            Start=run.Samples[endpoint-1].Seconds;
            End=run.Samples[endpoint].Seconds;
            var drive=part.Drive;
            var knots=new List<double> {Start,End};
            if(drive.Timeline!=null)
                knots.AddRange(drive.Timeline.Edges.Select(e=>e.Seconds).Where(t=>t>Start&&t<End));
            else if(drive.Before!=drive.During)
                knots.AddRange(new[] {drive.On,drive.On+drive.RampSeconds,drive.Off,drive.Off+drive.RampSeconds}.Where(t=>t>Start&&t<End));
            var sorted=knots.Distinct().OrderBy(t=>t).ToArray();
            InteriorKnots=sorted.Length-2;
            double integral=0;
            for(int i=1;i<sorted.Length;i++)
            {
                double a=sorted[i-1],b=sorted[i];
                integral+=(b-a)*drive.At((a+b)*.5);
            }
            PiecewiseIncidentJoules=integral*m.V("activeArea");
            MidpointIncidentJoules=(End-Start)*drive.At((Start+End)*.5)*m.V("activeArea");
        }
    }
    public sealed class PhotovoltaicOpticalQuadratureReview
    {
        public IReadOnlyList<PhotovoltaicOpticalQuadratureRow> Rows { get; }
        public double MidpointTotal => Rows.Sum(p=>p.MidpointIncidentJoules);
        public double PiecewiseTotal => Rows.Sum(p=>p.PiecewiseIncidentJoules);
        public int IntervalsContainingKnots => Rows.Count(p=>p.InteriorKnots>0);
        public PhotovoltaicOpticalQuadratureReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial irradiance quadrature window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new PhotovoltaicOpticalQuadratureRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual incident-light midpoint versus declared piecewise-program integral\n");
            text.AppendLine("Midpoint / piecewise incident work "+N(MidpointTotal)+" / "+N(PiecewiseTotal)+" J");
            text.AppendLine("Difference "+N(MidpointTotal-PiecewiseTotal)+" J; intervals containing interior optical knots "+IntervalsContainingKnots);
            text.AppendLine("Maximum interval quadrature difference "+N(Rows.Max(p=>Math.Abs(p.QuadratureDifference)))+" J");
            text.AppendLine("Declared timelines are piecewise constant; legacy pulse ramps are piecewise affine. Splitting at every interior plateau/ramp knot makes each subinterval midpoint integral algebraically exact apart from floating-point roundoff. A source discontinuity exactly on a retained boundary has measure zero and does not add impulse energy. The actual constitutive receipt still uses its authoritative unsplit accepted-interval midpoint. This review diagnoses source sampling only; it does not improve a run, integrate an unknown optical waveform, prove carrier accuracy or qualify a measured light-source spectrum.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,midpoint_incident_J,piecewise_incident_J,quadrature_difference_J,interior_knots\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.MidpointIncidentJoules),N(p.PiecewiseIncidentJoules),N(p.QuadratureDifference),p.InteriorKnots));
            return text.ToString();
        }
    }
}
