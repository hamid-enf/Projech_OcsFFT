using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcTracePoint
    {
        public double FrequencyHz { get; internal set; }
        public double? MagnitudeVolts { get; internal set; }
        public double? UnwrappedPhaseRadians { get; internal set; }
        public double? GroupDelaySeconds { get; internal set; }
        public int Segment { get; internal set; }
        public string Qualification { get; internal set; }
    }
    public sealed class AcTraceCrossing
    {
        public double LowerFrequencyHz { get; internal set; }
        public double UpperFrequencyHz { get; internal set; }
        public double EstimatedFrequencyHz { get; internal set; }
        public string Direction { get; internal set; }
    }
    public sealed class AcTraceDiagnostics
    {
        public int Sample { get; internal set; }
        public IReadOnlyList<AcTracePoint> Points { get; internal set; }
        public IReadOnlyList<AcTraceCrossing> HalfPowerCrossings { get; internal set; }
        public AcPoint? ObservedPeak { get; internal set; }
        public double? HalfPowerMagnitude { get; internal set; }
        public double? EstimatedLowerHalfPowerHz { get; internal set; }
        public double? EstimatedUpperHalfPowerHz { get; internal set; }
        public double? EstimatedBandwidthHz { get; internal set; }
        public double? EstimatedQualityFactor { get; internal set; }
        public double PhaseFloorVolts { get; internal set; }
        public string PeakQualification { get; internal set; }
        public static AcTraceDiagnostics Analyze(AcBandRun run,double phaseFloorVolts=1e-12)
        {
            if(run==null||run.Cells==null||run.Cells.Count<2||run.Cells.Count>641||!double.IsFinite(phaseFloorVolts)||phaseFloorVolts<0)
                throw new ArgumentException("Trace diagnostics require 2..641 cells and a finite nonnegative phase floor.");
            var points=new List<AcTracePoint>();
            double previousFrequency=0,previousRaw=0,unwrapped=0;
            bool linked=false;
            int segment=0,peakIndex=-1;
            AcPoint? peak=null;
            for(int i=0;i<run.Cells.Count;i++)
            {
                var cell=run.Cells[i];
                if(!double.IsFinite(cell.FrequencyHz)||cell.FrequencyHz<=previousFrequency)
                    throw new ArgumentException("Trace frequencies must be finite, positive and strictly increasing.");
                previousFrequency=cell.FrequencyHz;
                var point=new AcTracePoint {FrequencyHz=cell.FrequencyHz,Segment=-1};
                points.Add(point);
                if(!cell.Response.HasValue)
                {
                    linked=false;
                    point.Qualification="Refused response: "+cell.Failure;
                    continue;
                }
                var value=cell.Response.Value;
                double magnitude=value.Magnitude;
                if(value.FrequencyHz!=cell.FrequencyHz||!double.IsFinite(magnitude)||!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary))
                    throw new ArgumentException("Trace contains inconsistent/nonfinite response data.");
                point.MagnitudeVolts=magnitude;
                if(!peak.HasValue||magnitude>peak.Value.Magnitude)
                {
                    peak=value;
                    peakIndex=i;
                }
                if(magnitude<=phaseFloorVolts)
                {
                    linked=false;
                    point.Qualification="At/below phase floor: phase and group delay undefined; unwrap segment broken.";
                    continue;
                }
                double raw=Math.Atan2(value.Imaginary,value.Real);
                if(!linked)
                {
                    segment++;
                    unwrapped=raw;
                    point.Qualification="New unwrap segment; absolute multiple of 2 pi is undetermined.";
                }
                else
                {
                    double delta=raw-previousRaw;
                    while(delta>Math.PI)
                        delta-=2*Math.PI;
                    while(delta< -Math.PI)
                        delta+=2*Math.PI;
                    unwrapped+=delta;
                    point.Qualification=Math.Abs(delta)>.75*Math.PI
                        ?"Large adjacent phase step: unwrap may be aliased; refine grid."
                        :"Nearest-turn unwrap; phase changes larger than pi between samples can be missed.";
                }
                point.UnwrappedPhaseRadians=unwrapped;
                point.Segment=segment;
                previousRaw=raw;
                linked=true;
            }
            for(int i=0;i<points.Count;i++)
            {
                var point=points[i];
                if(!point.UnwrappedPhaseRadians.HasValue)
                    continue;
                int left=i>0&&points[i-1].Segment==point.Segment?i-1:i;
                int right=i+1<points.Count&&points[i+1].Segment==point.Segment?i+1:i;
                if(left==right)
                {
                    point.Qualification+=" Isolated phase point: delay undefined.";
                    continue;
                }
                double slope=(points[right].UnwrappedPhaseRadians.Value-points[left].UnwrappedPhaseRadians.Value)/
                    (points[right].FrequencyHz-points[left].FrequencyHz);
                double delay=-slope/(2*Math.PI);
                if(double.IsFinite(delay))
                    point.GroupDelaySeconds=delay;
                point.Qualification+=left==i||right==i?" One-sided secant delay estimate.":" Two-neighbor secant delay estimate (nonuniform Hz grid).";
            }
            var crossings=new List<AcTraceCrossing>();
            double? threshold=peak.HasValue&&peak.Value.Magnitude>0?peak.Value.Magnitude/Math.Sqrt(2):(double?)null;
            if(threshold.HasValue)
            {
                for(int i=1;i<points.Count;i++)
                {
                    var a=points[i-1];
                    var b=points[i];
                    if(!a.MagnitudeVolts.HasValue||!b.MagnitudeVolts.HasValue)
                        continue;
                    double av=a.MagnitudeVolts.Value,bv=b.MagnitudeVolts.Value,t=threshold.Value;
                    if(av==t&&bv==t)
                        continue;
                    if((av<t&&bv>=t)||(av>t&&bv<=t)||av==t)
                    {
                        double fraction=(t-av)/(bv-av);
                        double frequency=av==t?a.FrequencyHz:bv==t?b.FrequencyHz:
                            Math.Exp((1-fraction)*Math.Log(a.FrequencyHz)+fraction*Math.Log(b.FrequencyHz));
                        if(crossings.Count>0&&frequency==crossings[crossings.Count-1].EstimatedFrequencyHz)
                        {
                            var previous=crossings[crossings.Count-1];
                            if(previous.Direction!=(bv>av?"rising":"falling"))
                                previous.Direction="touch (not a crossing)";
                            continue;
                        }
                        crossings.Add(new AcTraceCrossing
                        {
                            LowerFrequencyHz=a.FrequencyHz,UpperFrequencyHz=b.FrequencyHz,EstimatedFrequencyHz=frequency,
                            Direction=bv>av?"rising":"falling"
                        });
                    }
                }
            }
            double? lower=null,upper=null;
            if(peakIndex>=0)
            {
                // Search only adjacent accepted cells connected to this sampled peak.
                int first=peakIndex,last=peakIndex;
                while(first>0&&points[first-1].MagnitudeVolts.HasValue)
                    first--;
                while(last+1<points.Count&&points[last+1].MagnitudeVolts.HasValue)
                    last++;
                foreach(var crossing in crossings)
                {
                    if(crossing.LowerFrequencyHz<points[first].FrequencyHz||crossing.UpperFrequencyHz>points[last].FrequencyHz)
                        continue;
                    if(crossing.EstimatedFrequencyHz<peak.Value.FrequencyHz&&crossing.Direction=="rising")
                        lower=crossing.EstimatedFrequencyHz;
                    if(!upper.HasValue&&crossing.EstimatedFrequencyHz>peak.Value.FrequencyHz&&crossing.Direction=="falling")
                        upper=crossing.EstimatedFrequencyHz;
                }
            }
            double? bandwidth=lower.HasValue&&upper.HasValue?upper.Value-lower.Value:(double?)null;
            double? quality=null;
            if(bandwidth.HasValue&&bandwidth.Value>0&&peak.HasValue)
            {
                double q=peak.Value.FrequencyHz/bandwidth.Value;
                if(double.IsFinite(q))
                    quality=q;
            }
            string qualification=!peak.HasValue?"No accepted peak.":peakIndex==0||peakIndex==points.Count-1?
                "Observed peak is at band edge; resonance not established.":"Observed grid peak only; not an optimized resonance frequency.";
            if(!run.Complete)
                qualification+=" Partial curve: higher peaks or crossings may be hidden by refusals.";
            if(!bandwidth.HasValue)
                qualification+=" Two bracketing half-power crossings in the peak's accepted segment were not found; bandwidth and Q undefined.";
            return new AcTraceDiagnostics
            {
                Sample=run.Index,Points=points.AsReadOnly(),HalfPowerCrossings=crossings.AsReadOnly(),ObservedPeak=peak,
                HalfPowerMagnitude=threshold,EstimatedLowerHalfPowerHz=lower,EstimatedUpperHalfPowerHz=upper,
                EstimatedBandwidthHz=bandwidth,EstimatedQualityFactor=quality,PhaseFloorVolts=phaseFloorVolts,PeakQualification=qualification
            };
        }
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string N(double? value)=>value.HasValue?F(value.Value):"undefined";
        private static string Q(string value)
        {
            value=value??"";
            if(value.TrimStart().Length>0&&"=+-@".IndexOf(value.TrimStart()[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public string ToText()
        {
            var text=new StringBuilder("SAMPLED TRACE DIAGNOSTICS\n");
            text.Append("Sample ").Append(Sample).Append("; phase floor ").Append(F(PhaseFloorVolts)).AppendLine(" V");
            text.AppendLine(PeakQualification);
            text.Append("Observed peak ").Append(ObservedPeak.HasValue?F(ObservedPeak.Value.Magnitude):"undefined").Append(" V at ")
                .Append(ObservedPeak.HasValue?F(ObservedPeak.Value.FrequencyHz):"undefined").AppendLine(" Hz");
            text.Append("Half-power magnitude ").Append(N(HalfPowerMagnitude)).Append(" V; lower/upper estimates ")
                .Append(N(EstimatedLowerHalfPowerHz)).Append(" / ").Append(N(EstimatedUpperHalfPowerHz)).AppendLine(" Hz");
            text.Append("Estimated width ").Append(N(EstimatedBandwidthHz)).Append(" Hz; sampled-peak / estimated-width ratio ").Append(N(EstimatedQualityFactor)).AppendLine();
            text.AppendLine("Half-power means magnitude / sqrt(2) relative to THIS sampled peak; it is not a gain-normalized insertion-loss spec. Crossings use linear magnitude interpolation versus log frequency, not a circuit re-solve.");
            text.AppendLine("Delay = -delta phase / (2 pi delta Hz). Nearest-turn unwrap and secants can alias a coarse grid; no phase or delay connection is made across refused/near-zero points. No causal/passivity or true resonance/Q certificate.");
            foreach(var crossing in HalfPowerCrossings)
                text.Append(crossing.Direction).Append(" crossing estimate ").Append(F(crossing.EstimatedFrequencyHz)).Append(" Hz bracket [")
                    .Append(F(crossing.LowerFrequencyHz)).Append(", ").Append(F(crossing.UpperFrequencyHz)).AppendLine("] Hz");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Sampled trace diagnostics; interpolated crossings and secant delay, NOT exact resonance or continuous-band proof\n");
            csv.Append("# sample=").Append(Sample).Append(",phase_floor_V=").Append(F(PhaseFloorVolts)).AppendLine();
            csv.Append("# qualification=").Append(Q(PeakQualification)).AppendLine();
            csv.Append("# estimated_lower_Hz=").Append(N(EstimatedLowerHalfPowerHz)).Append(",estimated_upper_Hz=").Append(N(EstimatedUpperHalfPowerHz))
                .Append(",estimated_width_Hz=").Append(N(EstimatedBandwidthHz)).Append(",sampled_peak_over_width=").Append(N(EstimatedQualityFactor)).AppendLine();
            csv.AppendLine("frequency_Hz,magnitude_V,unwrap_segment,unwrapped_phase_rad,secant_group_delay_s,qualification");
            foreach(var point in Points)
                csv.Append(F(point.FrequencyHz)).Append(',').Append(N(point.MagnitudeVolts)).Append(',').Append(point.Segment).Append(',')
                    .Append(N(point.UnwrappedPhaseRadians)).Append(',').Append(N(point.GroupDelaySeconds)).Append(',').Append(Q(point.Qualification)).AppendLine();
            csv.AppendLine("crossing_direction,bracket_lower_Hz,bracket_upper_Hz,interpolated_frequency_Hz");
            foreach(var crossing in HalfPowerCrossings)
                csv.Append(crossing.Direction).Append(',').Append(F(crossing.LowerFrequencyHz)).Append(',').Append(F(crossing.UpperFrequencyHz))
                    .Append(',').Append(F(crossing.EstimatedFrequencyHz)).AppendLine();
            return csv.ToString();
        }
    }
}
