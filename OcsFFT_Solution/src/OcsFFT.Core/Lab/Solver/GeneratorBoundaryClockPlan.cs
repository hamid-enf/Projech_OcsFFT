using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class GeneratorBoundaryClockSegment
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public double? MinimumIntervalsAtCeiling { get; }
        public IReadOnlyList<int> BoundaryChannelsAtEnd { get; }
        public bool EndsAtFiniteSourceBoundary { get { return BoundaryChannelsAtEnd.Count>0; } }
        internal GeneratorBoundaryClockSegment(double start,double end,double ceiling,List<int> channels)
        {
            StartSeconds=start;
            EndSeconds=end;
            double intervals=Math.Max(1,Math.Ceiling((end-start)/ceiling));
            if(double.IsFinite(intervals)) MinimumIntervalsAtCeiling=intervals;
            BoundaryChannelsAtEnd=channels.AsReadOnly();
        }
    }

    /// <summary>Initial/paused physical clock geometry only. Splits a requested
    /// interval at known finite source boundaries; coincident channels share
    /// one accepted boundary time. It is not a runtime deadline, adaptive step
    /// prediction or assurance that a fixed-capacity record will remain whole.</summary>
    public sealed class GeneratorBoundaryClockPlan
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double MaximumStepSeconds { get; }
        public int InteriorBoundaryTimeCount { get; }
        public int IncludedSourceBoundaryCount { get; }
        public double? MinimumIntervalsAtCeiling { get; }
        public IReadOnlyList<GeneratorBoundaryClockSegment> Segments { get; }
        public string Interpretation { get; }="Known finite source boundaries split the initial maximum-step grid. Counts are floating-point lower-bound work estimates, not an exact count of future accepted steps or a performance claim. Adaptive refinement, ordinary schedules, operator edits, rejections, protection and representable-time constraints can require more work or refuse a run. No interpolation across an unaccepted source boundary is fabricated.";

        public GeneratorBoundaryClockPlan(GeneratorTimeline timeline,double start,double end,double maximumStep,bool outputsOff=false)
        {
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<=start||!double.IsFinite(end-start)
                ||!double.IsFinite(maximumStep)||maximumStep<=0)
                throw new ArgumentException("Source clock plan needs finite increasing physical time and a positive integration ceiling.");
            if(timeline!=null&&start<timeline.EpochSeconds) throw new ArgumentException("Clock interval precedes the source epoch.");
            StartSeconds=start;
            EndSeconds=end;
            MaximumStepSeconds=maximumStep;
            var boundaries=new SortedDictionary<double,List<int>>();
            int count=0;
            if(timeline!=null&&!outputsOff)
                foreach(var boundary in timeline.FiniteBoundaries)
                {
                    if(boundary.PhysicalSeconds<=start||boundary.PhysicalSeconds>end) continue;
                    List<int> channels;
                    if(!boundaries.TryGetValue(boundary.PhysicalSeconds,out channels))
                    { channels=new List<int>(); boundaries.Add(boundary.PhysicalSeconds,channels); }
                    channels.Add(boundary.Channel);
                    count++;
                }
            IncludedSourceBoundaryCount=count;
            int interior=0;
            foreach(double time in boundaries.Keys) if(time<end) interior++;
            InteriorBoundaryTimeCount=interior;
            if(!boundaries.ContainsKey(end)) boundaries.Add(end,new List<int>());
            var segments=new List<GeneratorBoundaryClockSegment>();
            double previous=start;
            double total=0;
            bool representable=true;
            foreach(var point in boundaries)
            {
                var segment=new GeneratorBoundaryClockSegment(previous,point.Key,maximumStep,point.Value);
                segments.Add(segment);
                if(segment.MinimumIntervalsAtCeiling.HasValue) total+=segment.MinimumIntervalsAtCeiling.Value;
                else representable=false;
                previous=point.Key;
            }
            if(representable&&double.IsFinite(total)) MinimumIntervalsAtCeiling=total;
            Segments=segments.AsReadOnly();
        }

        public string Describe()
        {
            return IncludedSourceBoundaryCount+" finite source boundary/boundaries at "+InteriorBoundaryTimeCount
                +" interior time(s); initial clock needs at least "
                +(MinimumIntervalsAtCeiling.HasValue?MinimumIntervalsAtCeiling.Value.ToString("G7",CultureInfo.InvariantCulture):"an unrepresentable number of")
                +" intervals at this ceiling (adaptive/scheduled work can add more)";
        }

        public string SegmentsCsv()
        {
            var csv=new StringBuilder("start_absolute_s,end_absolute_s,maximum_step_s,minimum_intervals_at_ceiling,source_boundary_at_end,source_channels_at_end\n");
            foreach(var segment in Segments)
            {
                csv.Append(N(segment.StartSeconds)).Append(',').Append(N(segment.EndSeconds)).Append(',').Append(N(MaximumStepSeconds)).Append(',')
                    .Append(segment.MinimumIntervalsAtCeiling.HasValue?N(segment.MinimumIntervalsAtCeiling.Value):"").Append(',')
                    .Append(segment.EndsAtFiniteSourceBoundary?"true":"false").Append(',').Append('"');
                for(int i=0;i<segment.BoundaryChannelsAtEnd.Count;i++)
                {
                    if(i>0) csv.Append(';');
                    csv.Append(segment.BoundaryChannelsAtEnd[i].ToString(CultureInfo.InvariantCulture));
                }
                csv.Append("\"\n");
            }
            return csv.ToString();
        }

        private static string N(double value) { return value.ToString("R",CultureInfo.InvariantCulture); }
    }
}
