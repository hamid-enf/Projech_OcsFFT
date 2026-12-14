using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageSourceEdgeWitness
    {
        public string Source { get; }
        public string BoundaryKind { get; }
        public double ScheduledSeconds { get; }
        public double DeclaredEmfAtBoundary { get; }
        public bool HasAcceptedBoundary { get; }
        public double? FirstFollowingIntervalStart { get; }
        public double? FirstFollowingIntervalEnd { get; }
        public double? FirstFollowingMidpoint { get; }
        public double? ProgrammedIntervalEmf { get; }
        public double? RecordedIntervalEmf { get; }
        public double? ActualTerminalVolts { get; }
        public double? ActualIntoSourceAmps { get; }
        public double? EmfReconstructionResidual => RecordedIntervalEmf-ProgrammedIntervalEmf;
        internal PowerStageSourceEdgeWitness(PhysicalAssemblyRun run,AssemblyComponent source,string kind,double time,int? following)
        {
            Source=source.Id;
            BoundaryKind=kind;
            ScheduledSeconds=time;
            DeclaredEmfAtBoundary=source.Drive.At(time);
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            HasAcceptedBoundary=run.Samples.Any(s=>Math.Abs(s.Seconds-time)<=tolerance);
            if(!following.HasValue) return;
            int index=following.Value;
            var sample=run.Samples[index];
            double start=run.Samples[index-1].Seconds,end=sample.Seconds;
            FirstFollowingIntervalStart=start;
            FirstFollowingIntervalEnd=end;
            FirstFollowingMidpoint=(start+end)*.5;
            ProgrammedIntervalEmf=source.Drive.At(FirstFollowingMidpoint.Value);
            if(!sample.Observations.TryGetValue(source.Id+".emf",out var emf)||emf.Unit!="V")
                throw new ArgumentException("Actual accepted finite-source EMF observation required; no missing value is replaced by zero.");
            RecordedIntervalEmf=emf.Value;
            ActualTerminalVolts=sample.NodeVolts[source.Node("P")]-sample.NodeVolts[source.Node("N")];
            ActualIntoSourceAmps=sample.TerminalCurrents[source.Id+":P"];
        }
    }
    public sealed class PowerStageSourceTimelineReview
    {
        public IReadOnlyList<PowerStageSourceEdgeWitness> Boundaries { get; }
        public int MissingAcceptedBoundaryCount { get; }
        public int CoveredWithFollowingIntervalCount { get; }
        public double MaximumRecordedEmfResidual { get; }
        public PowerStageSourceTimelineReview(PhysicalAssemblyRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted source-program trajectory required.");
            var midpoints=Enumerable.Range(1,run.Samples.Count-1)
                .Select(index=>(run.Samples[index-1].Seconds+run.Samples[index].Seconds)*.5).ToArray();
            var records=new List<PowerStageSourceEdgeWitness>();
            int? Following(double seconds)
            {
                int low=0,high=midpoints.Length;
                while(low<high)
                {
                    int middle=low+(high-low)/2;
                    if(midpoints[middle]<seconds) low=middle+1;
                    else high=middle;
                }
                return low<midpoints.Length?low+1:null;
            }
            foreach(var part in run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver))
            {
                var events=new List<(double time,string kind)>();
                var drive=part.Drive;
                if(drive.Timeline!=null)
                {
                    foreach(var edge in drive.Timeline.Edges)
                        events.Add((edge.Seconds,"explicit-timeline-boundary"));
                }
                else if(drive.Before!=drive.During)
                {
                    events.Add((drive.On,drive.RampSeconds>0?"pulse-on-ramp-start":"pulse-on"));
                    events.Add((drive.Off,drive.RampSeconds>0?"pulse-off-ramp-start":"pulse-off"));
                    if(drive.RampSeconds>0)
                    {
                        events.Add((drive.On+drive.RampSeconds,"pulse-on-ramp-end"));
                        events.Add((drive.Off+drive.RampSeconds,"pulse-off-ramp-end"));
                    }
                }
                foreach(var boundary in events.Where(e=>e.time>=run.Samples[0].Seconds&&e.time<=run.Samples.Last().Seconds).OrderBy(e=>e.time))
                    records.Add(new PowerStageSourceEdgeWitness(run,part,boundary.kind,boundary.time,Following(boundary.time)));
            }
            Boundaries=Array.AsReadOnly(records.OrderBy(p=>p.ScheduledSeconds).ThenBy(p=>p.Source,StringComparer.Ordinal).ToArray());
            MissingAcceptedBoundaryCount=records.Count(p=>!p.HasAcceptedBoundary);
            CoveredWithFollowingIntervalCount=records.Count(p=>p.FirstFollowingIntervalEnd.HasValue);
            MaximumRecordedEmfResidual=records.Where(p=>p.EmfReconstructionResidual.HasValue)
                .Select(p=>Math.Abs(p.EmfReconstructionResidual.Value)).DefaultIfEmpty(0).Max();
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable";
            var text=new StringBuilder("Actual external source program / accepted clock boundary review\n");
            text.AppendLine("Declared covered boundaries = "+Boundaries.Count+"; without paired accepted boundary = "+MissingAcceptedBoundaryCount+"; with following accepted interval = "+CoveredWithFollowingIntervalCount);
            text.AppendLine("Maximum independently programmed-versus-recorded interval EMF residual = "+N(MaximumRecordedEmfResidual)+" V");
            foreach(var p in Boundaries.Take(100))
            {
                text.AppendLine(p.Source+" / "+p.BoundaryKind+" at "+N(p.ScheduledSeconds)+" s; declared EMF="+N(p.DeclaredEmfAtBoundary)+" V; accepted boundary="+p.HasAcceptedBoundary);
                text.AppendLine("  first following midpoint="+N(p.FirstFollowingMidpoint)+" s; programmed/recorded EMF="+N(p.ProgrammedIntervalEmf)+" / "+N(p.RecordedIntervalEmf)+" V; actual terminal="+N(p.ActualTerminalVolts)+" V");
            }
            text.AppendLine("Boundary EMF is not the actual terminal potential: finite source impedance, wiring and stored fields determine voltage/current. A time-grid boundary does not prove an analog pin crossed a threshold exactly there. Final boundaries may have no following interval; those fields remain unavailable. Equal-value timeline markers are explicit analysis boundaries, not fabricated physical transitions.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("source,boundary_kind,scheduled_s,declared_emf_V,accepted_boundary,following_start_s,following_end_s,following_midpoint_s,programmed_interval_emf_V,recorded_interval_emf_V,actual_terminal_V,actual_into_source_A,emf_residual_V\n");
            foreach(var p in Boundaries)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Source),p.BoundaryKind,N(p.ScheduledSeconds),N(p.DeclaredEmfAtBoundary),p.HasAcceptedBoundary?"true":"false",N(p.FirstFollowingIntervalStart),N(p.FirstFollowingIntervalEnd),N(p.FirstFollowingMidpoint),N(p.ProgrammedIntervalEmf),N(p.RecordedIntervalEmf),N(p.ActualTerminalVolts),N(p.ActualIntoSourceAmps),N(p.EmfReconstructionResidual)));
            return text.ToString();
        }
    }
}
