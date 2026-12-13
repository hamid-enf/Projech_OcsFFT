using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Unweighted extrema/counts of original retained publications.
    /// No continuous-time peak, RMS, mean, envelope or AC crossing estimate.</summary>
    public sealed class BenchElectricalObservedRange
    {
        public bool IsVoltage { get; }
        public string Unit { get { return IsVoltage?"V":"A"; } }
        public int RetainedPublications { get; }
        public int PresentTargets { get; }
        public int KnownValues { get; }
        public int UnknownValues { get; }
        public int AbsentTargets { get; }
        public int ZeroValues { get; }
        public int PositiveValues { get; }
        public int NegativeValues { get; }
        public BenchElectricalTargetSample MinimumSample { get; }
        public BenchElectricalTargetSample MaximumSample { get; }
        public double? Minimum { get; }
        public double? Maximum { get; }
        public double? ObservedSpan { get; }
        public bool CrossesDisplaySegments { get; }
        public bool OrientationChanged { get; }
        public bool ContainsLastAcceptedBeforeFault { get; }
        public BenchElectricalObservedRange(BenchElectricalTargetHistory history,bool voltage)
        {
            if(history==null) throw new ArgumentNullException(nameof(history));
            IsVoltage=voltage;
            RetainedPublications=history.Samples.Count;
            int present=0,known=0,unknown=0,absent=0,zero=0,positive=0,negative=0;
            long? segment=null;
            string orientation=null;
            bool multipleSegments=false,changedOrientation=false,fault=false;
            BenchElectricalTargetSample minimum=null,maximum=null;
            double low=double.PositiveInfinity,high=double.NegativeInfinity;
            foreach(var sample in history.Samples)
            {
                if(segment.HasValue&&segment.Value!=sample.Segment) multipleSegments=true;
                segment=sample.Segment;
                fault|=sample.LastAcceptedBeforeFault;
                if(!sample.Present) { absent++; continue; }
                present++;
                if(orientation!=null&&orientation!=sample.Item.Orientation) changedOrientation=true;
                orientation=sample.Item.Orientation;
                double? value=voltage?sample.Item.VoltageVolts:sample.Item.CurrentAmps;
                if(!value.HasValue) { unknown++; continue; }
                known++;
                if(value.Value==0) zero++;
                else if(value.Value>0) positive++;
                else negative++;
                // Strict comparison deliberately chooses the earliest original
                // publication when several retained samples tie at an extremum.
                if(value.Value<low) { low=value.Value; minimum=sample; }
                if(value.Value>high) { high=value.Value; maximum=sample; }
            }
            PresentTargets=present;
            KnownValues=known;
            UnknownValues=unknown;
            AbsentTargets=absent;
            ZeroValues=zero;
            PositiveValues=positive;
            NegativeValues=negative;
            MinimumSample=minimum;
            MaximumSample=maximum;
            CrossesDisplaySegments=multipleSegments;
            OrientationChanged=changedOrientation;
            ContainsLastAcceptedBeforeFault=fault;
            if(known>0)
            {
                Minimum=low;
                Maximum=high;
                double span=high-low;
                if(double.IsFinite(span)) ObservedSpan=span;
            }
        }
        public string Summary()
        {
            return (IsVoltage?"V":"I")+" retained observations: known "+KnownValues+", present-unknown "+UnknownValues
                +", target absent "+AbsentTargets+"; exact zero "+ZeroValues+", positive "+PositiveValues+", negative "+NegativeValues
                +"; observed min "+N(Minimum)+" / max "+N(Maximum)+" "+Unit
                +(CrossesDisplaySegments?"; includes separate display segments":"")
                +(OrientationChanged?"; WARNING: mixed terminal orientation":"")
                +". Not continuous-time peaks or time-weighted statistics.";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary());
            AppendSample(text,"Earliest tied observed minimum",MinimumSample,Minimum);
            AppendSample(text,"Earliest tied observed maximum",MaximumSample,Maximum);
            text.Append("Observed retained-value span: ").Append(N(ObservedSpan)).Append(' ').AppendLine(Unit);
            if(ContainsLastAcceptedBeforeFault)
                text.AppendLine("At least one observation is explicitly last accepted BEFORE a fault. The failed trial is not included as a successful sample.");
            text.AppendLine("These extrema are over the retained original display publications, possibly across explicit display interruptions. Evicted history, absent targets, unknown quantities and all unobserved solver steps are excluded, not filled or counted as zero. Actual circuit peaks may occur between dots. Span overflow is unavailable rather than infinity.");
            text.AppendLine("No arithmetic/time-weighted mean, RMS, integrated energy, fitted RC/RL constant, frequency, crest factor or manufacturer calibration is inferred from this sparse display subset. Different orientation makes the combined signed range descriptive only; inspect the explicit endpoint orientations before a physical comparison.");
            return text.ToString();
        }
        private void AppendSample(StringBuilder text,string label,BenchElectricalTargetSample sample,double? value)
        {
            text.Append(label).Append(": ");
            if(sample==null) { text.AppendLine("unavailable"); return; }
            text.Append(N(value)).Append(' ').Append(Unit).Append(" at original publication #").Append(sample.Publication)
                .Append(", segment ").Append(sample.Segment).Append(", accepted t=")
                .Append(sample.PhysicalSeconds.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
        }
        public object Metadata()
        {
            return new
            {
                quantity=IsVoltage?"terminal_voltage":"terminal_current",unit=Unit,RetainedPublications,PresentTargets,
                KnownValues,UnknownValues,AbsentTargets,ZeroValues,PositiveValues,NegativeValues,Minimum,Maximum,ObservedSpan,
                minimumPublication=MinimumSample?.Publication,maximumPublication=MaximumSample?.Publication,
                minimumPhysicalSeconds=MinimumSample?.PhysicalSeconds,maximumPhysicalSeconds=MaximumSample?.PhysicalSeconds,
                CrossesDisplaySegments,OrientationChanged,ContainsLastAcceptedBeforeFault,
                scope="retained original display observations only, not continuous-time extrema, RMS or a waveform"
            };
        }
        private static string N(double? value)
        {
            return value?.ToString("G9",CultureInfo.InvariantCulture)??"unavailable";
        }
    }
}
